using System.Diagnostics;
using System.Drawing.Drawing2D;
using Microsoft.Win32;

namespace GameLauncher;

/// <summary>مفاتيح الإعدادات وقيمها الافتراضية.</summary>
public static class Opt
{
    public const string AutoStart = "autostart", StartMin = "start_min", Fullscreen = "fullscreen", StartTab = "start_tab",
        Tray = "tray", MinOnPlay = "min_on_play", RestoreAfter = "restore_after", AutoScan = "auto_scan",
        TrackTime = "track_time", SteamHours = "steam_hours", AutoArt = "auto_art", Pad = "pad", Ignored = "ignored",
        Theme = "theme", Anim = "anim";

    static readonly Dictionary<string, bool> Defaults = new()
    {
        [AutoStart] = true, [StartMin] = false, [Fullscreen] = true, [Tray] = false, [MinOnPlay] = true,
        [RestoreAfter] = true, [AutoScan] = true, [TrackTime] = true, [SteamHours] = true, [AutoArt] = true, [Pad] = true, [Anim] = true,
    };

    public static bool On(this Library lib, string key) =>
        lib.Settings.TryGetValue(key, out var v) ? v == "1" : Defaults.GetValueOrDefault(key);

    public static void SetOn(this Library lib, string key, bool on)
    {
        lib.Settings[key] = on ? "1" : "0";
        lib.Save();
    }

    public static HashSet<string> IgnoredSet(this Library lib) =>
        new((lib.Settings.GetValueOrDefault(Ignored) ?? "").Split('\n', StringSplitOptions.RemoveEmptyEntries), StringComparer.OrdinalIgnoreCase);

    public static void Ignore(this Library lib, Game g)
    {
        var set = lib.IgnoredSet();
        set.Add(Key(g));
        lib.Settings[Ignored] = string.Join("\n", set);
    }

    public static string Key(Game g) => (g.Target + "|" + g.Args).Trim().ToLowerInvariant();
}

/// <summary>التشغيل مع بدء ويندوز.</summary>
public static class AutoStart
{
    const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    const string Name = "PS Win";

    public static void Apply(bool on)
    {
        try
        {
            using var k = Registry.CurrentUser.CreateSubKey(RunKey);
            if (on) k.SetValue(Name, $"\"{Environment.ProcessPath}\" --startup");
            else k.DeleteValue(Name, false);
        }
        catch { }
    }

    /// <summary>البرنامج يشتغل من داخل ملف مضغوط أو مجلد مؤقت؟ (التشغيل التلقائي ما راح يلقاه بعدين)</summary>
    public static bool RunningFromTemp()
    {
        var p = (Environment.ProcessPath ?? "").ToLowerInvariant();
        var temp = Path.GetTempPath().ToLowerInvariant();
        return p.StartsWith(temp) || p.Contains(".zip\\");
    }
}

/// <summary>مفتاح تشغيل/إيقاف بشكل حديث.</summary>
public class Toggle : Control
{
    bool on;
    public event Action<bool>? Changed;
    float S => DeviceDpi / 96f;

    public bool On
    {
        get => on;
        set { on = value; Invalidate(); }
    }

    public Toggle()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer |
                 ControlStyles.ResizeRedraw | ControlStyles.Selectable, true);
        Cursor = Cursors.Hand;
        Size = new Size((int)(48 * S), (int)(26 * S));
        Margin = new Padding((int)(8 * S));
        Anchor = AnchorStyles.Left;
    }

    void Flip() { On = !On; Changed?.Invoke(On); }
    protected override void OnClick(EventArgs e) { base.OnClick(e); Focus(); Flip(); }
    protected override void OnKeyDown(KeyEventArgs e) { base.OnKeyDown(e); if (e.KeyCode is Keys.Space or Keys.Enter) Flip(); }
    protected override void OnGotFocus(EventArgs e) { base.OnGotFocus(e); Invalidate(); }
    protected override void OnLostFocus(EventArgs e) { base.OnLostFocus(e); Invalidate(); }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.Clear(Parent?.BackColor ?? Theme.Card);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        var r = new RectangleF(1, 1, Width - 3, Height - 3);
        using (var p = Theme.Round(r, r.Height / 2))
        using (var b = new SolidBrush(on ? Theme.Accent : Color.FromArgb(70, 76, 90)))
            g.FillPath(b, p);
        if (Focused)
            using (var p = Theme.Round(r, r.Height / 2))
            using (var pen = new Pen(Color.White, 1.5f))
                g.DrawPath(pen, p);
        float d = r.Height - 6 * S;
        float x = on ? r.Right - d - 3 * S : r.X + 3 * S;
        using var kb = new SolidBrush(Color.White);
        g.FillEllipse(kb, x, r.Y + 3 * S, d, d);
    }
}

/// <summary>صفحة الإعدادات.</summary>
public class SettingsPage : Panel
{
    readonly MainForm app;
    readonly FlowLayoutPanel col;
    readonly Label padLabel;
    float S => DeviceDpi / 96f;
    int W => (int)(760 * S);

    public SettingsPage(MainForm app)
    {
        this.app = app;
        BackColor = Theme.Bg;
        AutoScroll = true;
        RightToLeft = RightToLeft.Yes;

        col = new FlowLayoutPanel
        {
            FlowDirection = FlowDirection.TopDown, WrapContents = false, AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink, BackColor = Theme.Bg, Padding = new Padding(0, 0, 0, (int)(30 * S)),
        };
        Controls.Add(col);
        var lib = app.Lib;

        Title("الإعدادات", 20);

        // ---------------------------------------------------------------- المظهر
        Section("المظهر");
        var c = Card();
        ComboRow(c, "الثيم", "ألوان البرنامج: الخلفية، والتحديد، والأزرار.",
            Theme.Presets.Select(p => (p.Key, p.Name)).ToArray(), Theme.Current, v => app.ApplyTheme(v));
        ToggleRow(c, "حركات الواجهة", "تلاشي الخلفية وانزلاق المعلومات عند التنقّل بين الألعاب.", Opt.Anim, on => app.SetAnimations(on));

        // ---------------------------------------------------------------- عام
        Section("عام");
        c = Card();
        if (AutoStart.RunningFromTemp())
            Note(c, "⚠ البرنامج شغّال من داخل الملف المضغوط. فك الضغط وانقل PSWin.exe لمكان ثابت (مثل المستندات) عشان يشتغل مع الويندوز.");
        ToggleRow(c, "التشغيل مع بدء الويندوز", "يفتح PS Win تلقائياً لما تشغّل جهازك.", Opt.AutoStart, on => AutoStart.Apply(on));
        ToggleRow(c, "الفتح مصغّراً عند بدء الويندوز", "يشتغل بالخلفية بدون ما يطلع لك على الشاشة.", Opt.StartMin);
        ToggleRow(c, "إخفاء البرنامج بجانب الساعة عند الإغلاق", "زر الإغلاق يخفيه بجانب الساعة بدل ما يقفله. للخروج: زر أيمن على أيقونته ← خروج.", Opt.Tray, _ => app.UpdateTray());
        ToggleRow(c, "ملء الشاشة", "عرض البرنامج على كامل الشاشة مثل البلايستيشن (F11).", Opt.Fullscreen, on => app.SetFullscreen(on));
        ComboRow(c, "الشاشة عند الفتح", "أي صفحة تطلع لك أول ما يفتح البرنامج.",
            new[] { ("home", "الرئيسية"), ("library", "المكتبة") }, lib.Settings.GetValueOrDefault(Opt.StartTab) ?? "home",
            v => { lib.Settings[Opt.StartTab] = v; lib.Save(); });

        // ---------------------------------------------------------------- الألعاب
        Section("الألعاب");
        c = Card();
        ToggleRow(c, "تصغير البرنامج عند تشغيل لعبة", "يختفي البرنامج عشان ما ياخذ من أداء اللعبة.", Opt.MinOnPlay);
        ToggleRow(c, "إرجاع البرنامج بعد إغلاق اللعبة", "يرجع لك PS Win تلقائياً لما تطلع من اللعبة.", Opt.RestoreAfter);
        ToggleRow(c, "البحث عن ألعاب جديدة عند الفتح", "يضيف الألعاب اللي ثبّتها جديد من كل اللانشرات تلقائياً.", Opt.AutoScan);
        ToggleRow(c, "حساب ساعات اللعب", "يراقب الألعاب الشغّالة ويحسب وقتها (حتى لو شغّلتها من برّا البرنامج).", Opt.TrackTime);
        ToggleRow(c, "استيراد ساعات Steam", "ياخذ ساعاتك الحقيقية المسجّلة في Steam.", Opt.SteamHours, on => { if (on) app.SyncSteamHours(); });
        ButtonRow(c, "البحث عن ألعابي الآن", "يدوّر في Steam و Epic و Xbox و EA و Ubisoft و GOG و Battle.net و Riot و Rockstar و Amazon.",
            "⟳ بحث", app.ImportAll);
        ButtonRow(c, "إظهار الألعاب المحذوفة", "الألعاب اللي حذفتها من المكتبة ما ترجع بالبحث التلقائي. هذا يسمح لها ترجع.",
            "إعادة تعيين", () => { lib.Settings.Remove(Opt.Ignored); lib.Save(); Ui.Info("تم. راح تظهر في البحث القادم.", app); });

        // ---------------------------------------------------------------- الصور
        Section("الصور");
        c = Card();
        ToggleRow(c, "تحميل صور الألعاب تلقائياً", "الغلاف والخلفية والشعار من Steam.", Opt.AutoArt, on => { if (on) app.StartArt(); });
        ButtonRow(c, "إعادة تحميل صور كل الألعاب", "يحمّل الصور من جديد (يستبدل الصور اللي اخترتها بنفسك).",
            "⟳ إعادة التحميل", app.RefetchAllArt);

        // ---------------------------------------------------------------- يد التحكم
        Section("يد التحكم");
        c = Card();
        ToggleRow(c, "تفعيل يد التحكم", "Xbox، و PS5 DualSense، و PS4 DualShock (سلك أو بلوتوث).", Opt.Pad);
        padLabel = Note(c, "");
        Note(c, "✕ تشغيل   •   ○ رجوع   •   □ الرئيسية/المكتبة   •   △ مفضّلة   •   L1 / R1 الفلاتر   •   Options خيارات اللعبة");

        // ---------------------------------------------------------------- الدردشة
        Section("الدردشة");
        c = Card();
        ButtonRow(c, "تسجيل الخروج من Discord", "يمسح تسجيل الدخول المحفوظ داخل البرنامج.", "تسجيل الخروج", app.DiscordLogout);

        // ---------------------------------------------------------------- البيانات
        Section("البيانات");
        c = Card();
        ButtonRow(c, "نسخة احتياطية", "احفظ مكتبتك (الألعاب والساعات والتصنيفات) في ملف.", "حفظ…", Backup);
        ButtonRow(c, "استرجاع نسخة احتياطية", "رجّع مكتبتك من ملف حفظته قبل.", "استرجاع…", Restore);
        ButtonRow(c, "فتح مجلد البيانات", Library.AppDir, "فتح", () =>
        {
            try { Process.Start(new ProcessStartInfo("explorer.exe", $"\"{Library.AppDir}\"") { UseShellExecute = true }); } catch { }
        });
        ButtonRow(c, "مسح المكتبة", "يحذف كل الألعاب من البرنامج (ملفات الألعاب ما تنحذف).", "مسح…", () =>
        {
            if (!Ui.YesNo("متأكد تبي تمسح كل الألعاب من المكتبة؟", app)) return;
            lib.Games.Clear();
            lib.Save();
            app.RefreshItems();
        }, danger: true);

        Section("حول");
        c = Card();
        Note(c, $"PS Win  •  الإصدار {Application.ProductVersion.Split('+')[0]}");

        Resize += (_, _) => Center();
        VisibleChanged += (_, _) => { if (Visible) UpdatePad(); };
        var t = new System.Windows.Forms.Timer { Interval = 2000 };
        t.Tick += (_, _) => { if (Visible) UpdatePad(); };
        t.Start();
        Center();
    }

    void UpdatePad()
    {
        var n = app.PadName;
        padLabel.Text = n != "" ? $"🎮 متصلة الآن: {n}" : "🎮 لا توجد يد تحكم متصلة";
        padLabel.ForeColor = n != "" ? Theme.Green : Theme.Muted;
    }

    void Center()
    {
        int x = Math.Max((int)(10 * S), (ClientSize.Width - W) / 2);
        col.Location = new Point(x + AutoScrollPosition.X, (int)(10 * S) + AutoScrollPosition.Y);
    }

    // ---------------------------------------------------------------- builders
    void Title(string text, float size)
    {
        col.Controls.Add(new Label
        {
            Text = text, Font = Theme.F(size, FontStyle.Bold), ForeColor = Color.White, AutoSize = false,
            Width = W, Height = (int)(size * 2.6f * S), TextAlign = ContentAlignment.MiddleRight,
        });
    }

    void Section(string text)
    {
        col.Controls.Add(new Label
        {
            Text = text, Font = Theme.F(12, FontStyle.Bold), ForeColor = Theme.Muted, AutoSize = false,
            Width = W, Height = (int)(40 * S), TextAlign = ContentAlignment.BottomRight, Margin = new Padding(0, (int)(8 * S), 0, (int)(4 * S)),
        });
    }

    TableLayoutPanel Card()
    {
        var t = new TableLayoutPanel
        {
            ColumnCount = 2, BackColor = Theme.Card, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink,
            Padding = new Padding((int)(16 * S), (int)(8 * S), (int)(16 * S), (int)(8 * S)),
            MinimumSize = new Size(W, 0), MaximumSize = new Size(W, 0), RightToLeft = RightToLeft.Yes, Margin = new Padding(0),
        };
        t.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        t.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        col.Controls.Add(t);
        return t;
    }

    Control TextBlock(string title, string desc)
    {
        var f = new FlowLayoutPanel
        {
            FlowDirection = FlowDirection.TopDown, AutoSize = true, WrapContents = false, BackColor = Theme.Card,
            Margin = new Padding(0, (int)(8 * S), 0, (int)(8 * S)), Anchor = AnchorStyles.Right, RightToLeft = RightToLeft.Yes,
        };
        int maxW = W - (int)(230 * S);
        f.Controls.Add(new Label { Text = title, AutoSize = true, ForeColor = Theme.Text, Font = Theme.F(11), MaximumSize = new Size(maxW, 0), Margin = new Padding(0) });
        if (desc != "")
            f.Controls.Add(new Label { Text = desc, AutoSize = true, ForeColor = Theme.Muted, Font = Theme.F(9), MaximumSize = new Size(maxW, 0), Margin = new Padding(0, (int)(2 * S), 0, 0) });
        return f;
    }

    void AddRow(TableLayoutPanel card, Control text, Control? ctrl)
    {
        int r = card.RowCount++;
        card.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        card.Controls.Add(text, 0, r);
        if (ctrl != null) card.Controls.Add(ctrl, 1, r);
        else card.SetColumnSpan(text, 2);
    }

    void ToggleRow(TableLayoutPanel card, string title, string desc, string key, Action<bool>? onChange = null)
    {
        var t = new Toggle { On = app.Lib.On(key) };
        t.Changed += on => { app.Lib.SetOn(key, on); onChange?.Invoke(on); };
        AddRow(card, TextBlock(title, desc), t);
    }

    void ComboRow(TableLayoutPanel card, string title, string desc, (string key, string label)[] items, string current, Action<string> onChange)
    {
        var cb = new ComboBox
        {
            DropDownStyle = ComboBoxStyle.DropDownList, BackColor = Theme.Side, ForeColor = Theme.Text, FlatStyle = FlatStyle.Flat,
            Width = (int)(190 * S), Anchor = AnchorStyles.Left, RightToLeft = RightToLeft.Yes, Margin = new Padding((int)(8 * S)),
        };
        foreach (var it in items) cb.Items.Add(it.label);
        cb.SelectedIndex = Math.Max(0, Array.FindIndex(items, i => i.key == current));
        cb.SelectedIndexChanged += (_, _) => onChange(items[cb.SelectedIndex].key);
        AddRow(card, TextBlock(title, desc), cb);
    }

    void ButtonRow(TableLayoutPanel card, string title, string desc, string btnText, Action act, bool danger = false)
    {
        var b = Theme.Btn(btnText, danger: danger);
        b.BackColor = Theme.CardHover;
        b.Anchor = AnchorStyles.Left;
        b.Click += (_, _) => act();
        AddRow(card, TextBlock(title, desc), b);
    }

    Label Note(TableLayoutPanel card, string text)
    {
        var l = new Label
        {
            Text = text, AutoSize = true, ForeColor = Theme.Muted, Font = Theme.F(9.5f), MaximumSize = new Size(W - (int)(40 * S), 0),
            Margin = new Padding(0, (int)(8 * S), 0, (int)(8 * S)), Anchor = AnchorStyles.Right, RightToLeft = RightToLeft.Yes,
        };
        AddRow(card, l, null);
        return l;
    }

    // ---------------------------------------------------------------- backup
    void Backup()
    {
        using var d = new SaveFileDialog
        {
            Title = "حفظ نسخة احتياطية", Filter = "PS Win backup|*.json",
            FileName = $"PSWin-backup-{DateTime.Now:yyyy-MM-dd}.json",
        };
        if (d.ShowDialog(app) != DialogResult.OK) return;
        app.Lib.Save();
        try { File.Copy(Library.DataFile, d.FileName, true); }
        catch (Exception e) { Ui.Error("تعذّر حفظ النسخة الاحتياطية:\n" + e.Message, app); return; }
        Ui.Info("تم حفظ النسخة الاحتياطية ✔", app);
    }

    void Restore()
    {
        using var d = new OpenFileDialog { Title = "استرجاع نسخة احتياطية", Filter = "PS Win backup|*.json|كل الملفات|*.*" };
        if (d.ShowDialog(app) != DialogResult.OK) return;
        try
        {
            var json = File.ReadAllText(d.FileName);
            var data = System.Text.Json.JsonSerializer.Deserialize<LibraryData>(json);
            if (data?.Games == null) throw new Exception("الملف غير صالح");
            if (!Ui.YesNo($"راح تستبدل مكتبتك الحالية بـ {data.Games.Count} لعبة من النسخة الاحتياطية. متأكد؟", app)) return;
            File.Copy(d.FileName, Library.DataFile, true);
            app.Lib.Load();
            app.RefreshItems();
            Ui.Info("تم الاسترجاع ✔", app);
        }
        catch (Exception e) { Ui.Error("تعذّر الاسترجاع:\n" + e.Message, app); }
    }
}
