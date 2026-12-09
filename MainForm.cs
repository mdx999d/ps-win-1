using System.ComponentModel;
using System.Diagnostics;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;

namespace GameLauncher;

public class MainForm : Form
{
    public readonly Library Lib = new();
    readonly HomeView view;
    readonly TextBox search;
    readonly Gamepad pad = new();
    readonly PlayTracker tracker;
    Panel? chatPanel;
    WebView2? web;
    SettingsPage? settingsPage;
    readonly NotifyIcon tray;
    bool reallyExit, fullscreen, startHidden, minimizedForGame;
    FormWindowState preFullState = FormWindowState.Normal;
    string query = "";
    bool artBusy, importBusy;

    public static readonly (string key, string label)[] Sorts =
    {
        ("name", "الاسم"), ("last_played", "آخر تشغيل"), ("playtime", "الأكثر لعباً"), ("added", "الأحدث"),
    };

    public MainForm()
    {
        Theme.Apply(Lib.Settings.GetValueOrDefault(Opt.Theme));
        Theme.StyleForm(this);
        Text = Program.Title;
        float s = DeviceDpi / 96f;
        Size = new Size((int)(1320 * s), (int)(800 * s));
        MinimumSize = new Size((int)(900 * s), (int)(620 * s));
        StartPosition = FormStartPosition.CenterScreen;
        KeyPreview = true;

        view = new HomeView(this) { Dock = DockStyle.Fill, Animations = Lib.On(Opt.Anim) };
        tracker = new PlayTracker(this);
        tracker.Changed += () => { RefreshItems(); };
        search = new TextBox
        {
            Visible = false, BackColor = Theme.Card, ForeColor = Color.White, BorderStyle = BorderStyle.FixedSingle,
            Font = Theme.F(12), RightToLeft = RightToLeft.Yes, PlaceholderText = "ابحث عن لعبة…",
        };
        search.TextChanged += (_, _) => { query = search.Text.Trim(); RefreshItems(); };
        search.KeyDown += (_, e) =>
        {
            if (e.KeyCode == Keys.Escape) { HideSearch(); e.SuppressKeyPress = true; }
            else if (e.KeyCode is Keys.Enter or Keys.Down) { view.Focus(); e.SuppressKeyPress = true; }
        };
        Controls.Add(search);
        Controls.Add(view);
        search.BringToFront();

        pad.Pressed += OnPad;
        pad.GuidePressed += () =>
        {
            // زر PS / Xbox: يطلّع البرنامج قدّامك من أي مكان (حتى وأنت داخل لعبة)
            if (!Lib.On(Opt.Pad) || !Lib.On(Opt.GuideButton)) return;
            if (Form.ActiveForm == this && Visible && WindowState != FormWindowState.Minimized) { SetMode(ViewMode.Home); return; }
            Sound.Select();
            ShowFromBackground();
        };
        Sound.Enabled = Lib.On(Opt.Sounds);
        Art.SgdbKey = Lib.Settings.GetValueOrDefault(Opt.SgdbKey) ?? "";
        tracker.Stopped += _ =>
        {
            if (minimizedForGame && Lib.On(Opt.RestoreAfter) && tracker.ActiveCount == 0) ShowFromBackground();
        };

        // أيقونة بجانب الساعة
        var trayMenu = Theme.Menu();
        trayMenu.Items.Add("فتح PS Win", null, (_, _) => ShowFromBackground()).ForeColor = Theme.Text;
        trayMenu.Items.Add("الإعدادات", null, (_, _) => { ShowFromBackground(); SetMode(ViewMode.Settings); }).ForeColor = Theme.Text;
        trayMenu.Items.Add(new ToolStripSeparator());
        trayMenu.Items.Add("خروج", null, (_, _) => { reallyExit = true; Close(); }).ForeColor = Theme.Text;
        tray = new NotifyIcon { Icon = Program.AppIcon ?? SystemIcons.Application, Text = "PS Win", ContextMenuStrip = trayMenu };
        tray.DoubleClick += (_, _) => ShowFromBackground();
        tray.MouseClick += (_, e) => { if (e.Button == MouseButtons.Left) ShowFromBackground(); };

        // التشغيل مع بدء الويندوز
        if (Lib.On(Opt.AutoStart) && !AutoStart.RunningFromTemp()) AutoStart.Apply(true);
        if (Program.FromStartup && Lib.On(Opt.StartMin))
        {
            if (Lib.On(Opt.Tray)) { startHidden = true; Opacity = 0; ShowInTaskbar = false; }
            else WindowState = FormWindowState.Minimized;
        }

        Load += (_, _) =>
        {
            if (Lib.On(Opt.Fullscreen) && WindowState != FormWindowState.Minimized && !startHidden) SetFullscreen(true, save: false);
            if (Lib.Settings.GetValueOrDefault(Opt.StartTab) == "library") view.Mode = ViewMode.Library;
        };
        Shown += (_, _) =>
        {
            if (startHidden) { Hide(); Opacity = 1; ShowInTaskbar = true; UpdateTray(); }
            RefreshItems();
            view.Focus();
            if (Lib.Games.Count == 0) ImportAll();
            else
            {
                SyncSteamHours();
                if (Lib.On(Opt.AutoScan)) AutoScan(); else StartArt();
            }
            UpdateTray();
            ApplyMusic();
            Updater.AutoCheck(this);
        };
        Resize += (_, _) => { PlaceSearch(); PlaceChat(); PlaceSettings(); };
        FormClosing += (_, e) =>
        {
            if (!reallyExit && e.CloseReason == CloseReason.UserClosing && Lib.On(Opt.Tray))
            {
                e.Cancel = true;
                Hide();
                UpdateTray();
                return;
            }
            Lib.Save();
            tracker.Stop();
            pad.Dispose();
            Sound.StopMusic();
            tray.Visible = false;
            tray.Dispose();
            Log.Info("إغلاق");
        };
        Program.ShowRequested += () => OnUi(ShowFromBackground);
        Program.QuitRequested += () => OnUi(() => { reallyExit = true; Close(); });
    }

    // ================================================================ data → view
    public void RefreshItems(string? keepId = null)
    {
        keepId ??= view.Current?.Id;
        IEnumerable<Game> q = Lib.Games;
        if (Lib.On(Opt.HideMissing)) q = q.Where(g => !g.Missing);   // ألعاب انحذفت من الجهاز
        var chip = view.ActiveChip;
        if (chip == "fav") q = q.Where(g => g.Favorite);
        else if (chip == "recent") q = q.Where(g => g.LastPlayed > 0);
        else if (chip.StartsWith("src:")) q = q.Where(g => g.Source == chip[4..]);
        else if (chip.StartsWith("cat:")) q = q.Where(g => g.Category == chip[4..]);
        if (query != "")
            q = q.Where(g => g.Name.Contains(query, StringComparison.CurrentCultureIgnoreCase) ||
                             g.Category.Contains(query, StringComparison.CurrentCultureIgnoreCase));

        List<Game> list;
        if (view.Mode == ViewMode.Home || chip == "recent")
            list = q.OrderByDescending(g => g.LastPlayed).ThenByDescending(g => g.Added).ToList();
        else
            list = (Lib.Sort switch
            {
                "last_played" => q.OrderByDescending(g => g.LastPlayed),
                "playtime" => q.OrderByDescending(g => g.Playtime),
                "added" => q.OrderByDescending(g => g.Added),
                _ => q.OrderBy(g => g.Name, StringComparer.CurrentCultureIgnoreCase),
            }).ToList();

        view.Chips = BuildChips();
        if (!view.Chips.Any(c => c.key == view.ActiveChip)) view.ActiveChip = "all";
        view.SetItems(list, keepId);
    }

    List<(string, string)> BuildChips()
    {
        var chips = new List<(string, string)> { ("all", "الكل") };
        if (Lib.Games.Any(g => g.Favorite)) chips.Add(("fav", "★ المفضّلة"));
        if (Lib.Games.Any(g => g.LastPlayed > 0)) chips.Add(("recent", "لُعبت مؤخراً"));
        var srcNames = new HashSet<string>(Detect.SourceNames.Values.Where(v => v != ""), StringComparer.OrdinalIgnoreCase);
        foreach (var src in Lib.Games.Select(g => g.Source).Distinct())
        {
            var n = Detect.SourceName(src);
            if (n != "") chips.Add(("src:" + src, n));
        }
        foreach (var c in Lib.Categories().Where(c => !srcNames.Contains(c) && c != "Steam" && c != "Epic"))
            chips.Add(("cat:" + c, c));
        return chips;
    }

    public void SetChip(string key) { view.ActiveChip = key; RefreshItems(); }
    public void SetSort(string key) { Lib.Sort = key; Lib.Save(); RefreshItems(); }
    public void SetMode(ViewMode m)
    {
        var prev = view.Mode;
        if (m != prev) Sound.Nav();
        view.Mode = m;
        if (m == ViewMode.Chat) { HideSearch(); ShowChat(); }
        else if (chatPanel != null) chatPanel.Visible = false;
        if (m == ViewMode.Settings) { HideSearch(); ShowSettings(); }
        else if (settingsPage != null) settingsPage.Visible = false;
        if (m == ViewMode.Stats) HideSearch();
        RefreshItems();
        view.SetMode(m, prev);
    }
    public void SwitchMode() => SetMode(view.Mode == ViewMode.Home ? ViewMode.Library : ViewMode.Home);
    public bool Fullscreen => fullscreen;
    public bool IsRunning(string id) => tracker.IsRunning(id);
    public string PadName => pad.Connected;
    public string PadBattery => pad.Battery;

    // ---- حجم اللعبة على القرص (يُحسب بالخلفية مرة بالأسبوع)
    readonly HashSet<string> sizeBusy = new();
    public bool SizePending(Game g) => sizeBusy.Contains(g.Id);
    public void RequestSize(Game g)
    {
        if (sizeBusy.Contains(g.Id) || (g.SizeBytes > 0 && Util.Now - g.SizeAt < 7 * 86400) || (g.SizeAt > 0 && Util.Now - g.SizeAt < 86400)) return;
        var dir = PlayTracker.GameDir(g);
        if (dir == null) { g.SizeAt = Util.Now; return; }
        sizeBusy.Add(g.Id);
        Task.Run(() =>
        {
            long total = 0;
            try
            {
                var opt = new EnumerationOptions { RecurseSubdirectories = true, IgnoreInaccessible = true, AttributesToSkip = FileAttributes.ReparsePoint };
                foreach (var f in new DirectoryInfo(dir).EnumerateFiles("*", opt)) total += f.Length;
            }
            catch { }
            OnUi(() => { sizeBusy.Remove(g.Id); g.SizeBytes = total; g.SizeAt = Util.Now; view.Invalidate(); });
        });
    }

    /// <summary>من صفحة الإحصائيات: يفتح اللعبة في الرئيسية.</summary>
    public void SelectGame(string id)
    {
        view.ActiveChip = "all";
        SetMode(ViewMode.Home);
        RefreshItems(id);
    }
    public bool SearchVisible => search.Visible;

    void SetStatus(string s) { view.Status = s; view.Invalidate(); }

    // ================================================================ keyboard / gamepad
    protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
    {
        switch (keyData)
        {
            case Keys.Control | Keys.F when view.Mode != ViewMode.Chat: ShowSearch(); return true;
            case Keys.Control | Keys.N: AddGame(); return true;
            case Keys.F5 when view.Mode != ViewMode.Chat: RefreshItems(); return true;
            case Keys.Delete when view.Focused: if (view.Current != null) Delete(view.Current); return true;
            case Keys.F when !search.Focused && view.Focused: if (view.Current != null) ToggleFav(view.Current); return true;
            case Keys.F2 when view.Focused: if (view.Current != null) Edit(view.Current); return true;
            case Keys.F11: SetFullscreen(!fullscreen); return true;
            case Keys.Escape when fullscreen && view.Focused && view.Mode == ViewMode.Home: SetFullscreen(false); return true;
        }
        return base.ProcessCmdKey(ref msg, keyData);
    }

    void OnPad(ushort b)
    {
        if (!Lib.On(Opt.Pad)) return;
        if (view.Mode is ViewMode.Chat or ViewMode.Settings or ViewMode.Stats)
        {
            if (b is Gamepad.B or Gamepad.X) { Sound.Back(); SetMode(ViewMode.Home); }
            return;
        }
        if (search.Focused) view.Focus();
        switch (b)
        {
            case Gamepad.Left: view.Nav(+1, 0); break;
            case Gamepad.Right: view.Nav(-1, 0); break;
            case Gamepad.Up: view.Nav(0, -1); break;
            case Gamepad.Down: view.Nav(0, +1); break;
            case Gamepad.A: if (view.Current != null) Play(view.Current); break;
            case Gamepad.B: if (view.Mode == ViewMode.Library) { Sound.Back(); SetMode(ViewMode.Home); } break;
            case Gamepad.X: SwitchMode(); break;
            case Gamepad.Y: if (view.Current != null) ToggleFav(view.Current); break;
            case Gamepad.LB: case Gamepad.RB:
                var i = view.Chips.FindIndex(c => c.key == view.ActiveChip);
                i = Math.Clamp(i + (b == Gamepad.RB ? 1 : -1), 0, view.Chips.Count - 1);
                SetChip(view.Chips[i].key);
                break;
            case Gamepad.Start:
                if (view.Current != null) ShowGameMenu(view.Current, view.PointToScreen(new Point(view.Width / 2, view.Height / 2)));
                break;
        }
    }

    // ================================================================ search
    void PlaceSearch()
    {
        float s = DeviceDpi / 96f;
        int w = (int)(300 * s);
        search.SetBounds((int)(300 * s), (int)(18 * s), w, (int)(32 * s));
    }

    public void ShowSearch()
    {
        PlaceSearch();
        search.Visible = true;
        search.BringToFront();
        search.Focus();
        search.SelectAll();
    }

    void HideSearch()
    {
        search.Text = "";
        search.Visible = false;
        view.Focus();
    }

    // ================================================================ launching
    public void Play(Game g)
    {
        Sound.Select();
        if (IsRunning(g.Id)) { Ui.Info($"«{g.Name}» تعمل الآن.", this); return; }
        var target = g.Target.Trim().Trim('"');
        g.LastPlayed = Util.Now;
        g.Launches++;
        Lib.Save();

        if (!Util.IsExe(target))
        {
            // روابط اللانشرات (steam:// و uplay:// ...) و shell:AppsFolder والاختصارات
            try
            {
                Process.Start(new ProcessStartInfo(target) { UseShellExecute = true, Arguments = g.Args ?? "" });
                SetStatus($"▶ جارٍ تشغيل {g.Name}…");
                tracker.Kick();
                MinimizeForGame();
            }
            catch (Exception e) { Ui.Error($"تعذّر تشغيل «{g.Name}»:\n{e.Message}", this); }
            RefreshItems(g.Id);
            return;
        }

        if (!File.Exists(target))
        {
            Ui.Error($"الملف غير موجود:\n{target}\n\nعدّل مسار اللعبة من «خيارات ← تعديل».", this);
            return;
        }
        var wd = Directory.Exists(g.WorkDir) ? g.WorkDir : Path.GetDirectoryName(target) ?? "";
        var psi = new ProcessStartInfo(target) { UseShellExecute = false, WorkingDirectory = wd, Arguments = g.Args ?? "" };
        try { Process.Start(psi)?.Dispose(); }
        catch (Win32Exception ex) when (ex.NativeErrorCode == 740) // تحتاج صلاحيات المسؤول
        {
            try { psi.UseShellExecute = true; psi.Verb = "runas"; Process.Start(psi)?.Dispose(); }
            catch (Exception e2) { Ui.Error($"تعذّر التشغيل:\n{e2.Message}", this); return; }
        }
        catch (Exception e) { Ui.Error($"تعذّر تشغيل «{g.Name}»:\n{e.Message}", this); return; }

        SetStatus($"▶ جارٍ تشغيل {g.Name}…");
        tracker.Kick();
        RefreshItems(g.Id);
        MinimizeForGame();
    }

    void MinimizeForGame()
    {
        if (!Lib.On(Opt.MinOnPlay)) return;
        var t = new System.Windows.Forms.Timer { Interval = 1500 };
        t.Tick += (_, _) =>
        {
            t.Dispose();
            minimizedForGame = true;
            Sound.PauseMusic();
            if (Lib.On(Opt.Tray)) { Hide(); UpdateTray(); }
            else WindowState = FormWindowState.Minimized;
        };
        t.Start();
    }

    // ================================================================ game menu
    public void ShowGameMenu(Game g, Point screen)
    {
        var m = Theme.Menu();
        m.Items.Add("▶   تشغيل", null, (_, _) => Play(g));
        m.Items.Add(g.Favorite ? "☆   إزالة من المفضّلة" : "★   إضافة للمفضّلة", null, (_, _) => ToggleFav(g));
        m.Items.Add("✎   تعديل…", null, (_, _) => Edit(g));
        m.Items.Add("🖼   اختيار صورة غلاف…", null, (_, _) => ChangeCover(g));
        m.Items.Add("⟳   تحميل الصور من الإنترنت", null, (_, _) => RefetchArt(g));
        var cat = new ToolStripMenuItem("🏷   نقل إلى تصنيف") { ForeColor = Theme.Text };
        foreach (var c in Lib.Categories())
        {
            var cc = c;
            var it = new ToolStripMenuItem(c, null, (_, _) => SetCategory(g, cc)) { ForeColor = Theme.Text, Checked = g.Category == c };
            cat.DropDownItems.Add(it);
        }
        cat.DropDownItems.Add(new ToolStripSeparator());
        cat.DropDownItems.Add(new ToolStripMenuItem("＋ تصنيف جديد…", null, (_, _) =>
        {
            var n = InputBox.Ask(this, "تصنيف جديد", "اسم التصنيف (مثال: أكشن، سباق، أونلاين):");
            if (n != null) SetCategory(g, n);
        }) { ForeColor = Theme.Text });
        cat.DropDownItems.Add(new ToolStripMenuItem("بدون تصنيف", null, (_, _) => SetCategory(g, "")) { ForeColor = Theme.Text });
        cat.DropDown.BackColor = Theme.Card;
        if (cat.DropDown is ToolStripDropDownMenu dm) { dm.ShowImageMargin = false; dm.ShowCheckMargin = true; dm.Renderer = m.Renderer; dm.RightToLeft = RightToLeft.Yes; }
        m.Items.Add(cat);
        m.Items.Add("📂   فتح مجلد اللعبة", null, (_, _) => OpenFolder(g));
        m.Items.Add(new ToolStripSeparator());
        var del = m.Items.Add("🗑   حذف من المكتبة", null, (_, _) => Delete(g));
        del.ForeColor = Theme.Danger;
        foreach (ToolStripItem it in m.Items) if (it != del) it.ForeColor = Theme.Text;
        m.Closed += (_, _) => BeginInvoke(() => m.Dispose());
        m.Show(screen);
    }

    public void ToggleFav(Game g) { g.Favorite = !g.Favorite; Lib.Save(); RefreshItems(g.Id); }

    void SetCategory(Game g, string c) { g.Category = c; Lib.Save(); RefreshItems(g.Id); }

    void Edit(Game g)
    {
        var copy = g.Clone();
        using var d = new GameDialog(copy, Lib.Categories(), "تعديل اللعبة");
        if (d.ShowDialog(this) != DialogResult.OK) return;
        if (Lib.Has(copy)) { Ui.Info("توجد لعبة أخرى بنفس المسار.", this); return; }
        var coverChanged = copy.Cover != g.Cover;
        g.Name = copy.Name; g.Target = copy.Target; g.Args = copy.Args; g.WorkDir = copy.WorkDir;
        g.Category = copy.Category; g.Cover = copy.Cover; g.Favorite = copy.Favorite;
        if (coverChanged) Images.Forget(g.Cover);
        Lib.Save();
        RefreshItems(g.Id);
    }

    void Delete(Game g)
    {
        if (!Ui.YesNo($"حذف «{g.Name}» من المكتبة؟\n(لن تُحذف ملفات اللعبة من جهازك)", this)) return;
        Lib.Ignore(g);
        Lib.Remove(g.Id);
        Lib.Save();
        RefreshItems();
    }

    void ChangeCover(Game g)
    {
        using var d = new OpenFileDialog { Title = "اختر صورة الغلاف", Filter = "صور|*.png;*.jpg;*.jpeg;*.bmp;*.gif|كل الملفات|*.*" };
        if (d.ShowDialog(this) != DialogResult.OK) return;
        g.Cover = d.FileName;
        Images.Forget(g.Cover);
        Lib.Save();
        RefreshItems(g.Id);
    }

    async void RefetchArt(Game g)
    {
        SetStatus($"جارٍ تحميل صور {g.Name}…");
        bool ok;
        try { ok = await Art.Fetch(g, force: true); } catch { ok = false; }
        foreach (var p in new[] { g.Cover, g.Hero, g.Logo }) Images.Forget(p);
        Lib.Save();
        RefreshItems(g.Id);
        SetStatus(ok ? "تم تحديث الصور ✔" : $"ما لقيت صور لـ «{g.Name}». جرّب تعديل الاسم ليطابق اسمها في Steam، أو اختر صورة يدوياً.");
    }

    void OpenFolder(Game g)
    {
        var dir = g.WorkDir;
        if (string.IsNullOrEmpty(dir) || !Directory.Exists(dir))
            dir = Util.IsExe(g.Target) ? Path.GetDirectoryName(g.Target.Trim('"')) ?? "" : "";
        if (dir != "" && Directory.Exists(dir))
        {
            try { Process.Start(new ProcessStartInfo("explorer.exe", $"\"{dir}\"") { UseShellExecute = true }); }
            catch (Exception e) { Ui.Error("تعذّر فتح المجلد:\n" + e.Message, this); }
        }
        else Ui.Info("لا يوجد مجلد معروف لهذه اللعبة.\nأضف «مجلد العمل» من خيار التعديل.", this);
    }

    // ================================================================ adding games
    public void AddGame()
    {
        var g = new Game();
        if (view.ActiveChip.StartsWith("cat:")) g.Category = view.ActiveChip[4..];
        using var d = new GameDialog(g, Lib.Categories(), "إضافة لعبة");
        if (d.ShowDialog(this) != DialogResult.OK) return;
        if (!Lib.Add(g)) { Ui.Info("هذه اللعبة موجودة مسبقاً في المكتبة.", this); return; }
        Lib.Save();
        RefreshItems(g.Id);
        StartArt();
    }

    public async void ScanFolder()
    {
        using var d = new FolderBrowserDialog { Description = @"اختر مجلد الألعاب (مثل D:\Games)", UseDescriptionForTitle = true };
        if (d.ShowDialog(this) != DialogResult.OK) return;
        SetStatus("جارٍ فحص المجلد…");
        UseWaitCursor = true;
        List<Game> found;
        try { found = await Task.Run(() => Detect.ScanFolder(d.SelectedPath)); }
        catch (Exception e) { Log.Error("فحص المجلد", e); found = new(); }
        finally { UseWaitCursor = false; }
        if (IsDisposed) return;
        AddFound(found, "نتائج فحص المجلد");
    }

    public async void ImportAll()
    {
        if (importBusy) return;
        importBusy = true;
        UseWaitCursor = true;
        SetStatus("جارٍ البحث عن ألعابك في كل اللانشرات…");
        List<Game> found;
        try
        {
            found = await Task.Run(() => Detect.All(n => OnUi(() => SetStatus($"جارٍ البحث في {n}…"))));
        }
        catch (Exception e) { Log.Error("البحث عن الألعاب", e); found = new(); }
        finally { UseWaitCursor = false; importBusy = false; }
        if (IsDisposed) return;
        AddFound(found, "الألعاب المثبتة على جهازك");
        SyncSteamHours();
    }

    // ================================================================ Steam hours
    public async void SyncSteamHours()
    {
        if (!Lib.On(Opt.SteamHours)) return;
        Dictionary<string, (long minutes, long last)> times;
        try { times = await Task.Run(PlayTracker.SteamPlaytimes); }
        catch (Exception e) { Log.Error("ساعات Steam", e); return; }
        if (times.Count == 0 || IsDisposed) return;
        bool changed = false;
        foreach (var g in Lib.Games)
        {
            var id = g.SteamAppId;
            var m = System.Text.RegularExpressions.Regex.Match(g.Target, @"steam://rungameid/(\d+)");
            if (m.Success) id = m.Groups[1].Value;
            if (id == "" || g.Source != "steam" && !m.Success) continue;
            if (!times.TryGetValue(id, out var t)) continue;
            if (t.minutes * 60 > g.Playtime) { g.Playtime = t.minutes * 60; changed = true; }
            if (t.last > g.LastPlayed) { g.LastPlayed = t.last; changed = true; }
        }
        if (changed) { Lib.Save(); RefreshItems(); }
    }

    // ================================================================ window / tray / fullscreen
    public void ShowFromBackground()
    {
        if (IsDisposed) return;
        if (Lib.On(Opt.Music)) Sound.ResumeMusic();
        minimizedForGame = false;
        if (!Visible) Show();
        if (WindowState == FormWindowState.Minimized)
            WindowState = fullscreen ? FormWindowState.Maximized : preFullState == FormWindowState.Maximized ? FormWindowState.Maximized : FormWindowState.Normal;
        TopMost = true;
        Activate();
        TopMost = false;
        view.Focus();
        UpdateTray();
    }

    public void UpdateTray() => tray.Visible = Lib.On(Opt.Tray) || !Visible;

    public void SetFullscreen(bool on, bool save = true)
    {
        if (on == fullscreen) return;
        fullscreen = on;
        if (on)
        {
            preFullState = WindowState == FormWindowState.Minimized ? FormWindowState.Normal : WindowState;
            WindowState = FormWindowState.Normal;   // لازم قبل تغيير الإطار
            FormBorderStyle = FormBorderStyle.None;
            WindowState = FormWindowState.Maximized;
        }
        else
        {
            FormBorderStyle = FormBorderStyle.Sizable;
            WindowState = preFullState;
        }
        if (save) Lib.SetOn(Opt.Fullscreen, on);
        view.Invalidate();
    }

    // ================================================================ theme / animations
    public void ApplyTheme(string key)
    {
        Lib.Settings[Opt.Theme] = key;
        Lib.Save();
        Theme.Apply(key);
        BackColor = Theme.Bg;
        view.BackColor = Theme.Bg;
        search.BackColor = Theme.Card;
        if (chatPanel != null) Recolor(chatPanel);
        view.Invalidate();
        // نعيد بناء صفحة الإعدادات بالألوان الجديدة (بعد ما يخلص حدث القائمة اللي غيّر الثيم)
        OnUi(() =>
        {
            if (settingsPage == null) return;
            bool vis = settingsPage.Visible;
            Controls.Remove(settingsPage);
            settingsPage.Dispose();
            settingsPage = null;
            if (vis) ShowSettings();
        });
    }

    static void Recolor(Control c)
    {
        c.BackColor = Theme.Bg;
        foreach (Control k in c.Controls)
        {
            if (k is WebView2) continue;
            if (k is Button b) { b.BackColor = Theme.Card; b.FlatAppearance.MouseOverBackColor = Theme.CardHover; b.FlatAppearance.MouseDownBackColor = Theme.CardSel; }
            else Recolor(k);
        }
    }

    public void SetAnimations(bool on) { view.Animations = on; view.Invalidate(); }

    public void ExitForUpdate() { reallyExit = true; Close(); }

    /// <summary>تشغيل/إيقاف الموسيقى حسب الإعدادات. يرجع false إذا ما فيه ملف صالح.</summary>
    public bool ApplyMusic()
    {
        if (!Lib.On(Opt.Music)) { Sound.StopMusic(); return true; }
        var f = Lib.Settings.GetValueOrDefault(Opt.MusicFile);
        if (Sound.MusicOn && Sound.MusicFile == f) return true;
        return Sound.StartMusic(f);
    }

    /// <summary>الثيم التلقائي غيّر ألوانه حسب اللعبة: نحدّث اللي يستخدمها.</summary>
    public void ThemeColorsChanged()
    {
        view.Invalidate();
        settingsPage?.Invalidate(true);
    }

    // ================================================================ settings page
    void PlaceSettings()
    {
        if (settingsPage == null) return;
        float s = DeviceDpi / 96f;
        int top = (int)(66 * s);
        settingsPage.SetBounds(0, top, ClientSize.Width, ClientSize.Height - top);
    }

    void ShowSettings()
    {
        try
        {
            if (settingsPage == null)
            {
                settingsPage = new SettingsPage(this);
                Controls.Add(settingsPage);
            }
            PlaceSettings();
            settingsPage.Visible = true;
            settingsPage.BringToFront();
            settingsPage.Focus();
        }
        catch (Exception e)
        {
            Log.Error("ShowSettings", e);
            if (settingsPage != null) { Controls.Remove(settingsPage); settingsPage.Dispose(); settingsPage = null; }
            Ui.Error("تعذّر فتح الإعدادات:\n" + e.Message, this);
        }
    }

    public async void RefetchAllArt()
    {
        if (!Ui.YesNo("راح أحمّل صور كل الألعاب من جديد. ممكن ياخذ شوي وقت. نكمل؟", this)) return;
        if (artBusy) { Ui.Info("تحميل الصور شغّال حالياً، انتظر يخلص.", this); return; }
        artBusy = true;
        try
        {
            var list = Lib.Games.ToList();
            int i = 0;
            foreach (var g in list)
            {
                SetStatus($"جارٍ تحميل الصور… ({++i}/{list.Count})");
                try { await Art.Fetch(g, force: true); } catch { }
                foreach (var p in new[] { g.Cover, g.Hero, g.Logo }) Images.Forget(p);
                view.Invalidate();
                await Task.Delay(200);
            }
            Lib.Save();
            SetStatus("تم تحديث الصور ✔");
            RefreshItems();
        }
        finally { artBusy = false; }
    }

    public async void DiscordLogout()
    {
        if (!Ui.YesNo("تسجيل الخروج من Discord داخل البرنامج؟", this)) return;
        try
        {
            if (web?.CoreWebView2 != null)
            {
                await web.CoreWebView2.Profile.ClearBrowsingDataAsync();
                web.CoreWebView2.Navigate("https://discord.com/login");
            }
            else
            {
                var dir = Path.Combine(Library.AppDir, "webview");
                if (Directory.Exists(dir)) Directory.Delete(dir, true);
            }
            Ui.Info("تم تسجيل الخروج ✔", this);
        }
        catch (Exception e) { Ui.Error("تعذّر تسجيل الخروج:\n" + e.Message, this); }
    }

    /// <summary>بحث صامت عن ألعاب جديدة عند الفتح.</summary>
    async void AutoScan()
    {
        try
        {
            var found = await Task.Run(() => Detect.All());
            var ignored = Lib.IgnoredSet();
            int added = 0;
            foreach (var g in found)
                if (!ignored.Contains(Opt.Key(g)) && Lib.Add(g)) added++;
            int missingChanged = await MarkMissing(found);
            if (added > 0 || missingChanged > 0)
            {
                Lib.Save();
                RefreshItems();
                if (added > 0) SetStatus($"✔ أُضيفت {added} لعبة جديدة تلقائياً");
            }
        }
        catch (Exception e) { Log.Error("البحث التلقائي", e); }
        if (!IsDisposed) StartArt();
    }

    /// <summary>
    /// يعلّم الألعاب اللي انحذفت من الجهاز (تختفي من المكتبة وتبقى ساعاتها لو رجعت).
    /// ما نعتبرها محذوفة إلا إذا مجلدها اختفى فعلاً، أو لانشرها ما عاد يعرفها وهو يعرف ألعاب ثانية.
    /// </summary>
    async Task<int> MarkMissing(List<Game> found)
    {
        var keys = new HashSet<string>(found.Select(Opt.Key));
        var sources = new HashSet<string>(found.Select(f => f.Source));
        var list = Lib.Games.Select(g => (g, key: Opt.Key(g), dir: PlayTracker.GameDir(g), exe: Util.IsExe(g.Target) ? g.Target.Trim('"') : null)).ToList();
        var states = await Task.Run(() => list.Select(x =>
        {
            bool? gone = null;   // null = ما نقدر نحكم
            string? check = x.exe ?? x.dir;
            if (check != null)
            {
                var root = Path.GetPathRoot(check);
                if (!string.IsNullOrEmpty(root) && Directory.Exists(root))   // القرص موجود (مو هارد خارجي مفصول)
                    gone = x.exe != null ? !File.Exists(x.exe) : !Directory.Exists(x.dir);
            }
            else if (x.g.Source is not ("manual" or "scan") && sources.Contains(x.g.Source))
                gone = !keys.Contains(x.key);
            if (keys.Contains(x.key)) gone = false;
            return (x.g, gone);
        }).ToList());
        int changed = 0;
        foreach (var (g, gone) in states)
            if (gone != null && g.Missing != gone.Value) { g.Missing = gone.Value; changed++; }
        return changed;
    }

    // ================================================================ Discord chat
    void PlaceChat()
    {
        if (chatPanel == null) return;
        float s = DeviceDpi / 96f;
        int m = (int)(16 * s), top = (int)(66 * s);
        chatPanel.SetBounds(m, top, ClientSize.Width - m * 2, ClientSize.Height - top - m);
    }

    async void ShowChat()
    {
        if (chatPanel != null) { PlaceChat(); chatPanel.Visible = true; chatPanel.BringToFront(); return; }

        chatPanel = new Panel { BackColor = Theme.Bg };
        var bar = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true, BackColor = Theme.Bg, Padding = new Padding(0, 0, 0, 6) };
        var back = Theme.Btn("→ رجوع");
        var home = Theme.Btn("Discord");
        var reload = Theme.Btn("⟳ تحديث");
        var app = Theme.Btn("فتح تطبيق Discord");
        var exitBtn = Theme.Btn("✕ إغلاق الدردشة");
        bar.Controls.AddRange(new Control[] { home, back, reload, app, exitBtn });
        web = new WebView2 { Dock = DockStyle.Fill, DefaultBackgroundColor = Theme.Bg };
        chatPanel.Controls.Add(web);
        chatPanel.Controls.Add(bar);
        Controls.Add(chatPanel);
        chatPanel.BringToFront();
        PlaceChat();

        back.Click += (_, _) => { if (web.CoreWebView2?.CanGoBack == true) web.CoreWebView2.GoBack(); };
        home.Click += (_, _) => { if (web.CoreWebView2 != null) web.CoreWebView2.Navigate("https://discord.com/channels/@me"); };
        reload.Click += (_, _) => web.CoreWebView2?.Reload();
        app.Click += (_, _) => { try { Process.Start(new ProcessStartInfo("discord://") { UseShellExecute = true }); } catch { Ui.Info("تطبيق Discord غير مثبت على جهازك.", this); } };
        exitBtn.Click += (_, _) => SetMode(ViewMode.Home);

        try
        {
            var env = await CoreWebView2Environment.CreateAsync(null, Path.Combine(Library.AppDir, "webview"));
            await web.EnsureCoreWebView2Async(env);
            web.CoreWebView2.NewWindowRequested += (_, e) =>
            {
                // الروابط الخارجية تفتح في المتصفح
                e.Handled = true;
                try { Process.Start(new ProcessStartInfo(e.Uri) { UseShellExecute = true }); } catch { }
            };
            web.CoreWebView2.Navigate("https://discord.com/app");
        }
        catch (Exception ex)
        {
            chatPanel.Visible = false;
            chatPanel.Dispose();
            chatPanel = null;
            web = null;
            if (ex is WebView2RuntimeNotFoundException &&
                Ui.YesNo("الدردشة تحتاج مكوّن Microsoft Edge WebView2 (مجاني وصغير).\nتبي تفتح صفحة التحميل؟", this))
                try { Process.Start(new ProcessStartInfo("https://go.microsoft.com/fwlink/p/?LinkId=2124703") { UseShellExecute = true }); } catch { }
            else if (ex is not WebView2RuntimeNotFoundException)
            {
                Log.Error("الدردشة", ex);
                Ui.Error("تعذّر فتح الدردشة:\n" + ex.Message, this);
            }
            SetMode(ViewMode.Home);
        }
    }

    void AddFound(List<Game> found, string title)
    {
        found = found.Where(g => !Lib.Has(g)).ToList();
        if (found.Count == 0)
        {
            SetStatus("");
            Ui.Info("ما لقيت ألعاب جديدة.\n\nتقدر تضيف لعبة يدوياً بزر ＋ أو تفحص مجلد ألعابك بزر 📁.", this);
            return;
        }
        using var d = new PickDialog(found, Lib.Categories(), title);
        if (d.ShowDialog(this) != DialogResult.OK) { SetStatus(""); return; }
        int added = d.Result.Count(Lib.Add);
        Lib.Save();
        RefreshItems();
        SetStatus($"تمت إضافة {added} لعبة ✔");
        StartArt();
    }

    // ================================================================ artwork worker
    public async void StartArt()
    {
        if (artBusy || !Lib.On(Opt.AutoArt)) return;
        artBusy = true;
        try
        {
            while (true)
            {
                var todo = Lib.Games.Where(Art.NeedsArt).ToList();
                if (todo.Count == 0) break;
                int i = 0;
                foreach (var g in todo)
                {
                    i++;
                    SetStatus($"جارٍ تحميل صور الألعاب… ({i}/{todo.Count})");
                    bool changed;
                    try { changed = await Art.Fetch(g); } catch { changed = false; g.ArtTried = true; }
                    if (changed)
                    {
                        if (i % 10 == 0) Lib.Save();   // الحفظ كل 10 ألعاب بدل كل لعبة (أخف على الجهاز)
                        view.Invalidate();
                    }
                    await Task.Delay(250);
                }
                Lib.Save();
            }
            SetStatus("");
            RefreshItems();
        }
        catch (Exception e) { Log.Error("تحميل الصور", e); }
        finally { artBusy = false; }
    }

    /// <summary>تنفيذ على واجهة البرنامج من أي خيط، وبأمان لو النافذة انقفلت.</summary>
    void OnUi(Action a)
    {
        try { if (IsHandleCreated && !IsDisposed) BeginInvoke(a); } catch { }
    }
}
