using System.Diagnostics;
using System.Drawing.Drawing2D;

namespace GameLauncher;

/// <summary>
/// صفحة الإعدادات: قائمة أقسام على اليمين، ومحتوى القسم المختار على اليسار.
/// كل إعداد في صف مرتب: العنوان والشرح يمين، والمفتاح أو الزر يسار، وكلها على نفس الخط.
/// </summary>
public class SettingsPage : Panel
{
    static string lastPage = "general";   // نرجع لنفس القسم بعد تغيير الثيم

    readonly MainForm app;
    readonly Panel nav, content;
    readonly List<NavItem> navItems = new();
    readonly List<Control> blocks = new();
    Label? padLabel;
    readonly System.Windows.Forms.Timer padTimer = new() { Interval = 2000 };
    readonly Font navTitleFont = Theme.F(17, FontStyle.Bold);
    float S => DeviceDpi / 96f;
    int Px(float v) => (int)Math.Round(v * S);

    static readonly (string key, string glyph, string label)[] Pages =
    {
        ("general", "\uE713", "عام"),
        ("look", "\uE790", "المظهر"),
        ("games", "\uE7FC", "الألعاب"),
        ("art", "\uE91B", "الصور"),
        ("pad", "\uE967", "يد التحكم"),
        ("chat", "\uE8BD", "الدردشة"),
        ("data", "\uE74E", "البيانات"),
        ("about", "\uE946", "حول البرنامج"),
    };

    public SettingsPage(MainForm app)
    {
        this.app = app;
        BackColor = Theme.Bg;
        RightToLeft = RightToLeft.Yes;
        DoubleBuffered = true;

        content = new DoubleBufferedPanel { BackColor = Theme.Bg, AutoScroll = true, RightToLeft = RightToLeft.No };
        nav = new DoubleBufferedPanel { BackColor = Theme.Side };
        nav.Paint += (_, e) =>
        {
            TextRenderer.DrawText(e.Graphics, "الإعدادات", navTitleFont, new Rectangle(Px(16), Px(18), nav.Width - Px(32), Px(40)),
                Color.White, TextFormatFlags.Right | TextFormatFlags.VerticalCenter | TextFormatFlags.RightToLeft);
        };
        Controls.Add(content);
        Controls.Add(nav);

        foreach (var (key, glyph, label) in Pages)
        {
            var it = new NavItem(glyph, label) { Tag = key };
            it.Click += (_, _) => Open(key);
            navItems.Add(it);
            nav.Controls.Add(it);
        }

        Resize += (_, _) => Relayout();
        content.Resize += (_, _) => LayoutBlocks();
        padTimer.Tick += (_, _) => { if (Visible) UpdatePad(); };
        padTimer.Start();
        Disposed += (_, _) => padTimer.Dispose();
        Open(lastPage);
    }

    // ================================================================ layout
    void Relayout()
    {
        int navW = Px(250);
        nav.SetBounds(Math.Max(0, Width - navW), 0, navW, Math.Max(0, Height));
        content.SetBounds(0, 0, Math.Max(0, Width - navW), Math.Max(0, Height));
        int y = Px(76);
        foreach (var it in navItems)
        {
            it.SetBounds(Px(10), y, navW - Px(20), Px(46));
            y += Px(50);
        }
        LayoutBlocks();
    }

    int ColW => Math.Min(Px(760), content.ClientSize.Width - Px(48));

    void LayoutBlocks()
    {
        if (blocks.Count == 0) return;
        content.SuspendLayout();
        int w = Math.Max(Px(300), ColW);
        int x = Math.Max(Px(24), (content.ClientSize.Width - w) / 2);
        int y = Px(22) + content.AutoScrollPosition.Y;
        foreach (var b in blocks)
        {
            if (b is Group g) g.Fit(w);
            else if (b is Label l)
            {
                // عناوين بعرض العمود كامل عشان تنحاز لليمين
                l.AutoSize = false;
                l.Size = new Size(w, l.GetPreferredSize(new Size(w, 0)).Height);
            }
            else if (b is FlowLayoutPanel f) { f.MaximumSize = new Size(w, 0); f.Width = w; }
            b.Location = new Point(x, y);
            y += b.Height + b.Margin.Bottom;
        }
        content.AutoScrollMinSize = new Size(0, y - content.AutoScrollPosition.Y + Px(30));
        content.ResumeLayout();
    }

    void Open(string key)
    {
        lastPage = key;
        foreach (var it in navItems) it.Selected = (string)it.Tag! == key;
        content.SuspendLayout();
        foreach (var b in blocks) { content.Controls.Remove(b); b.Dispose(); }
        blocks.Clear();
        padLabel = null;
        content.AutoScrollPosition = new Point(0, 0);
        Build(key);
        foreach (var b in blocks) content.Controls.Add(b);
        content.ResumeLayout();
        Relayout();
        if (key == "pad") UpdatePad();
    }

    // ================================================================ pages
    void Build(string key)
    {
        var lib = app.Lib;
        switch (key)
        {
            case "general":
            {
                Header("عام", "طريقة تشغيل البرنامج وشكل النافذة.");
                var g = NewGroup("بدء التشغيل");
                if (AutoStart.RunningFromTemp())
                    g.Note("⚠ البرنامج شغّال من داخل الملف المضغوط. فك الضغط وانقل PSWin.exe لمكان ثابت عشان يشتغل مع الويندوز.", Theme.Gold);
                ToggleRow(g, "التشغيل مع بدء الويندوز", "يفتح PS Win تلقائياً لما تشغّل جهازك.", Opt.AutoStart, on => AutoStart.Apply(on));
                ToggleRow(g, "الفتح مصغّراً عند بدء الويندوز", "يشتغل بالخلفية بدون ما يطلع لك على الشاشة.", Opt.StartMin);
                ChoiceRow(g, "الشاشة عند الفتح", "أي صفحة تطلع لك أول ما يفتح البرنامج.",
                    new[] { ("home", "الرئيسية"), ("library", "المكتبة") }, lib.Settings.GetValueOrDefault(Opt.StartTab) ?? "home",
                    v => { lib.Settings[Opt.StartTab] = v; lib.Save(); });
                g = NewGroup("النافذة");
                ToggleRow(g, "ملء الشاشة", "عرض البرنامج على كامل الشاشة مثل البلايستيشن (F11).", Opt.Fullscreen, on => app.SetFullscreen(on));
                ToggleRow(g, "إخفاء البرنامج بجانب الساعة عند الإغلاق", "زر الإغلاق يخفيه بجانب الساعة بدل ما يقفله. للخروج: زر أيمن على أيقونته ← خروج.", Opt.Tray, _ => app.UpdateTray());
                break;
            }
            case "look":
            {
                Header("المظهر", "اختر ألوان البرنامج وحركات الواجهة.");
                var g = NewGroup("الثيم");
                var grid = new FlowLayoutPanel { AutoSize = true, BackColor = Theme.Card, RightToLeft = RightToLeft.Yes, Margin = new Padding(0), WrapContents = true };
                foreach (var p in Theme.Presets)
                {
                    var sw = new ThemeSwatch(p) { Selected = p.Key == Theme.Current };
                    sw.Click += (_, _) => app.ApplyTheme(p.Key);
                    grid.Controls.Add(sw);
                }
                g.Add(grid);
                g = NewGroup("الحركات");
                ToggleRow(g, "حركات الواجهة", "تلاشي الخلفية، وانزلاق معلومات اللعبة، والانتقال بين الصفحات.", Opt.Anim, on => app.SetAnimations(on));
                g = NewGroup("الأصوات");
                ToggleRow(g, "أصوات التنقّل", "صوت خفيف لما تتنقّل بين الألعاب وتختار وترجع.", Opt.Sounds, on => { Sound.Enabled = on; if (on) Sound.Select(); });
                ToggleRow(g, "موسيقى خلفية", "تشتغل والبرنامج مفتوح، وتوقف لحالها لما تشغّل لعبة.", Opt.Music, on =>
                {
                    if (on && !File.Exists(lib.Settings.GetValueOrDefault(Opt.MusicFile) ?? "")) PickMusic();
                    else app.ApplyMusic();
                });
                var mf = lib.Settings.GetValueOrDefault(Opt.MusicFile);
                ButtonRow(g, "ملف الموسيقى", string.IsNullOrEmpty(mf) ? "اختر ملف mp3 أو wav من جهازك." : Path.GetFileName(mf), "اختيار ملف…", PickMusic);
                break;
            }
            case "games":
            {
                Header("الألعاب", "تشغيل الألعاب، والبحث عنها، وحساب ساعات اللعب.");
                var g = NewGroup("عند تشغيل لعبة");
                ToggleRow(g, "تصغير البرنامج عند تشغيل لعبة", "يختفي البرنامج عشان ما ياخذ من أداء اللعبة.", Opt.MinOnPlay);
                ToggleRow(g, "إرجاع البرنامج بعد إغلاق اللعبة", "يرجع لك PS Win تلقائياً لما تطلع من اللعبة.", Opt.RestoreAfter);
                g = NewGroup("ساعات اللعب");
                ToggleRow(g, "حساب ساعات اللعب", "يراقب الألعاب الشغّالة ويحسب وقتها (حتى لو شغّلتها من برّا البرنامج).", Opt.TrackTime);
                ToggleRow(g, "استيراد ساعات Steam", "ياخذ ساعاتك الحقيقية المسجّلة في Steam.", Opt.SteamHours, on => { if (on) app.SyncSteamHours(); });
                g = NewGroup("البحث عن الألعاب");
                ToggleRow(g, "البحث عن ألعاب جديدة عند الفتح", "يضيف الألعاب اللي ثبّتها جديد من كل اللانشرات تلقائياً.", Opt.AutoScan);
                ToggleRow(g, "إخفاء الألعاب اللي انحذفت من الجهاز", "تختفي من المكتبة لحالها، وساعاتها تبقى محفوظة لو ثبّتها مرة ثانية.", Opt.HideMissing, _ => app.RefreshItems());
                ButtonRow(g, "البحث عن ألعابي الآن", "Steam و Epic و Xbox و EA و Ubisoft و GOG و Battle.net و Riot و Rockstar و Amazon.", "⟳  بحث", app.ImportAll);
                ButtonRow(g, "فحص مجلد ألعاب", "اختر مجلد فيه ألعاب (مثل D:\\Games) وأضيف اللي فيه.", "اختيار مجلد…", app.ScanFolder);
                ButtonRow(g, "إظهار الألعاب المحذوفة", "الألعاب اللي حذفتها ما ترجع بالبحث التلقائي. هذا يسمح لها ترجع.", "إعادة تعيين",
                    () => { lib.Settings.Remove(Opt.Ignored); lib.Save(); Ui.Info("تم. راح تظهر في البحث القادم.", app); });
                break;
            }
            case "art":
            {
                Header("الصور", "أغلفة الألعاب وخلفياتها وشعاراتها.");
                var g = NewGroup("");
                ToggleRow(g, "تحميل صور الألعاب تلقائياً", "من Steam، وألعاب Xbox من ملفاتها على جهازك.", Opt.AutoArt, on => { if (on) app.StartArt(); });
                ButtonRow(g, "إعادة تحميل صور كل الألعاب", "يحمّل الصور من جديد (يستبدل الصور اللي اخترتها بنفسك).", "⟳  إعادة التحميل", app.RefetchAllArt);
                g.Note("لعبة صورتها غلط؟ زر أيمن عليها ← «اختيار صورة غلاف»، أو عدّل اسمها ليطابق اسمها في Steam.", Theme.Muted);

                g = NewGroup("SteamGridDB (صور ألعاب Epic و Riot وغيرها)");
                var box = Theme.Box(ltr: true);
                box.Width = Px(300);
                box.Font = Theme.F(10);
                box.PlaceholderText = "الصق المفتاح هنا";
                box.UseSystemPasswordChar = true;
                box.Text = lib.Settings.GetValueOrDefault(Opt.SgdbKey) ?? "";
                g.Add(new Row("مفتاح SteamGridDB", "مجاني: سجّل في الموقع وانسخ المفتاح من صفحة API.", box));
                ButtonRow(g, "حفظ المفتاح وتجربته", "يحمّل صور الألعاب اللي ما لقينا لها صور قبل.", "حفظ", async () =>
                {
                    var key = box.Text.Trim();
                    lib.Settings[Opt.SgdbKey] = key;
                    lib.Save();
                    Art.SgdbKey = key;
                    if (key == "") { Ui.Info("تم مسح المفتاح.", app); return; }
                    if (!await Art.TestSgdbKey()) { Ui.Error("المفتاح ما اشتغل. تأكد إنك نسخته كامل.", app); return; }
                    foreach (var gm in lib.Games.Where(gm => !File.Exists(gm.Cover) || !File.Exists(gm.Hero))) gm.ArtTried = false;
                    Ui.Info("المفتاح شغّال ✔ راح أحمّل الصور الناقصة الحين.", app);
                    app.StartArt();
                });
                ButtonRow(g, "الحصول على مفتاح", "يفتح صفحة المفتاح في موقع SteamGridDB.", "فتح الموقع", () =>
                {
                    try { Process.Start(new ProcessStartInfo("https://www.steamgriddb.com/profile/preferences/api") { UseShellExecute = true }); } catch { }
                });
                break;
            }
            case "pad":
            {
                Header("يد التحكم", "Xbox، و PS5 DualSense، و PS4 DualShock (سلك أو بلوتوث).");
                var g = NewGroup("");
                ToggleRow(g, "تفعيل يد التحكم", "التنقّل والتشغيل من اليد.", Opt.Pad);
                ToggleRow(g, "زر PS / Xbox يفتح البرنامج", "اضغط الزر من أي مكان (حتى داخل لعبة) ويطلع لك PS Win.", Opt.GuideButton);
                padLabel = g.Note("", Theme.Muted);
                g = NewGroup("الأزرار");
                foreach (var (btn, act) in new[] { ("✕", "تشغيل"), ("○", "رجوع"), ("□", "الرئيسية ⇄ المكتبة"), ("△", "مفضّلة"), ("L1 / R1", "تبديل الفلاتر"), ("Options", "خيارات اللعبة"), ("PS / Xbox", "فتح البرنامج من أي مكان") })
                    g.Add(new Row(act, "", new Label { Text = btn, AutoSize = true, ForeColor = Color.White, Font = Theme.F(11, FontStyle.Bold), BackColor = Theme.Card }));
                break;
            }
            case "chat":
            {
                Header("الدردشة", "Discord داخل البرنامج.");
                var g = NewGroup("");
                ButtonRow(g, "تسجيل الخروج من Discord", "يمسح تسجيل الدخول المحفوظ داخل البرنامج.", "تسجيل الخروج", app.DiscordLogout);
                break;
            }
            case "data":
            {
                Header("البيانات", "مكتبتك وساعاتك محفوظة على جهازك.");
                var g = NewGroup("النسخ الاحتياطي");
                ButtonRow(g, "حفظ نسخة احتياطية", "احفظ مكتبتك (الألعاب والساعات والتصنيفات) في ملف.", "حفظ…", Backup);
                ButtonRow(g, "استرجاع نسخة احتياطية", "رجّع مكتبتك من ملف حفظته قبل.", "استرجاع…", Restore);
                g.Note("البرنامج كمان ياخذ نسخة احتياطية تلقائية كل مرة يفتح.", Theme.Muted);
                g = NewGroup("الملفات");
                ButtonRow(g, "فتح مجلد البيانات", Library.AppDir, "فتح", () => OpenPath(Library.AppDir));
                g = NewGroup("منطقة الخطر");
                ButtonRow(g, "مسح المكتبة", "يحذف كل الألعاب من البرنامج (ملفات الألعاب ما تنحذف).", "مسح…", () =>
                {
                    if (!Ui.YesNo("متأكد تبي تمسح كل الألعاب من المكتبة؟", app)) return;
                    lib.Games.Clear();
                    lib.Save();
                    app.RefreshItems();
                }, danger: true);
                break;
            }
            case "about":
            {
                Header("حول البرنامج", "");
                var g = NewGroup("");
                g.Add(new Row("PS Win", "لانشر ألعاب لويندوز بواجهة شبيهة بالبلايستيشن.",
                    new Label { Text = "الإصدار " + Application.ProductVersion.Split('+')[0], AutoSize = true, ForeColor = Theme.Hi, Font = Theme.F(11, FontStyle.Bold), BackColor = Theme.Card }));
                g = NewGroup("التحديثات");
                ToggleRow(g, "التحقق من التحديثات تلقائياً", "مرة باليوم: إذا نزل إصدار جديد يسألك تحدّث.", Opt.AutoUpdate);
                ButtonRow(g, "التحقق من التحديثات الآن", "يدوّر على آخر إصدار في صفحة Releases.", "تحقق", () => _ = Updater.Check(app, manual: true));
                g = NewGroup("المساعدة");
                ButtonRow(g, "سجل الأخطاء", "إذا صارت مشكلة، أرسل هذا الملف عشان نعرف السبب.", "فتح السجل", () =>
                {
                    if (File.Exists(Log.File)) OpenPath(Log.File);
                    else Ui.Info("ما فيه أخطاء مسجّلة ✔", app);
                });
                break;
            }
        }
    }

    // ================================================================ builders
    void Header(string title, string sub)
    {
        blocks.Add(new Label
        {
            Text = title, Font = Theme.F(22, FontStyle.Bold), ForeColor = Color.White, AutoSize = true,
            RightToLeft = RightToLeft.Yes, TextAlign = ContentAlignment.TopRight, Margin = new Padding(0, 0, 0, Px(2)),
        });
        if (sub != "")
            blocks.Add(new Label
            {
                Text = sub, Font = Theme.F(10), ForeColor = Theme.Muted, AutoSize = true,
                RightToLeft = RightToLeft.Yes, TextAlign = ContentAlignment.TopRight, Margin = new Padding(0, 0, 0, Px(14)),
            });
    }

    Group NewGroup(string title)
    {
        if (title != "")
            blocks.Add(new Label
            {
                Text = title, Font = Theme.F(11, FontStyle.Bold), ForeColor = Theme.Muted, AutoSize = true,
                RightToLeft = RightToLeft.Yes, TextAlign = ContentAlignment.BottomRight, Margin = new Padding(0, 0, 0, Px(6)),
            });
        var g = new Group { Margin = new Padding(0, 0, 0, Px(20)) };
        blocks.Add(g);
        return g;
    }

    void ToggleRow(Group g, string title, string desc, string key, Action<bool>? onChange = null)
    {
        var t = new Toggle { On = app.Lib.On(key) };
        t.Changed += on => { app.Lib.SetOn(key, on); onChange?.Invoke(on); };
        g.Add(new Row(title, desc, t));
    }

    void ButtonRow(Group g, string title, string desc, string text, Action act, bool danger = false)
    {
        var b = Theme.Btn(text, danger: danger);
        b.BackColor = Theme.CardHover;
        b.Click += (_, _) => act();
        g.Add(new Row(title, desc, b));
    }

    void ChoiceRow(Group g, string title, string desc, (string key, string label)[] items, string current, Action<string> onChange)
    {
        var seg = new FlowLayoutPanel { AutoSize = true, BackColor = Theme.Card, Margin = new Padding(0), WrapContents = false, RightToLeft = RightToLeft.Yes };
        var btns = new List<Button>();
        void Mark(string k)
        {
            foreach (var b in btns)
            {
                bool on = (string)b.Tag! == k;
                b.BackColor = on ? Theme.Hi : Theme.CardHover;
                b.ForeColor = on ? Theme.HiText : Theme.Text;
                b.FlatAppearance.MouseOverBackColor = on ? Theme.Hi : Theme.CardSel;
            }
        }
        foreach (var (k, label) in items)
        {
            var b = Theme.Btn(label);
            b.Tag = k;
            b.Margin = new Padding(Px(2), 0, Px(2), 0);
            b.Click += (_, _) => { Mark(k); onChange(k); };
            btns.Add(b);
            seg.Controls.Add(b);
        }
        Mark(current);
        g.Add(new Row(title, desc, seg));
    }

    void PickMusic()
    {
        using var d = new OpenFileDialog { Title = "اختر ملف موسيقى", Filter = "موسيقى|*.mp3;*.wav;*.wma;*.m4a|كل الملفات|*.*" };
        if (d.ShowDialog(app) != DialogResult.OK) return;
        app.Lib.Settings[Opt.MusicFile] = d.FileName;
        app.Lib.SetOn(Opt.Music, true);
        if (!app.ApplyMusic()) Ui.Error("تعذّر تشغيل الملف. جرّب ملف mp3 ثاني.", app);
        BeginInvoke(() => Open("look"));   // نحدّث اسم الملف والمفتاح (بعد ما يخلص حدث الزر)
    }

    void UpdatePad()
    {
        if (padLabel == null) return;
        var n = app.PadName;
        var bat = app.PadBattery;
        padLabel.Text = n != "" ? $"🎮  متصلة الآن: {n}" + (bat != "" ? $"   •   🔋 البطارية: {bat}" : "") : "🎮  لا توجد يد تحكم متصلة";
        padLabel.ForeColor = n != "" ? Theme.Green : Theme.Muted;
    }

    void OpenPath(string p)
    {
        try { Process.Start(new ProcessStartInfo("explorer.exe", $"\"{p}\"") { UseShellExecute = true }); }
        catch (Exception e) { Ui.Error("تعذّر الفتح:\n" + e.Message, app); }
    }

    // ================================================================ backup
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

    // ================================================================ pieces
    class DoubleBufferedPanel : Panel
    {
        public DoubleBufferedPanel() { DoubleBuffered = true; }
    }

    /// <summary>بطاقة فيها صفوف إعدادات، بينها خطوط فاصلة.</summary>
    class Group : Panel
    {
        float S => DeviceDpi / 96f;
        readonly List<Control> items = new();

        public Group()
        {
            BackColor = Theme.Card;
            DoubleBuffered = true;
            RightToLeft = RightToLeft.Yes;
        }

        public void Add(Control c) { items.Add(c); Controls.Add(c); }

        public Label Note(string text, Color color)
        {
            var l = new Label { Text = text, AutoSize = true, ForeColor = color, Font = Theme.F(9.5f), BackColor = Theme.Card, RightToLeft = RightToLeft.Yes, TextAlign = ContentAlignment.TopRight };
            Add(l);
            return l;
        }

        public void Fit(int w)
        {
            Width = w;
            int pad = (int)(20 * S), y = (int)(6 * S), inner = w - pad * 2;
            foreach (var c in items)
            {
                if (c is Row r) { r.Fit(inner); r.Location = new Point(pad, y); y += r.Height; }
                else if (c is FlowLayoutPanel f)
                {
                    f.MaximumSize = new Size(inner, 0);
                    f.Width = inner;
                    f.Location = new Point(pad, y + (int)(10 * S));
                    y += f.GetPreferredSize(new Size(inner, 0)).Height + (int)(20 * S);
                }
                else
                {
                    c.MaximumSize = new Size(inner, 0);
                    var sz = c.GetPreferredSize(new Size(inner, 0));
                    c.SetBounds(pad + inner - Math.Min(inner, sz.Width), y + (int)(10 * S), Math.Min(inner, sz.Width), sz.Height);
                    y += sz.Height + (int)(20 * S);
                }
            }
            Height = y + (int)(6 * S);
            Invalidate();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            int pad = (int)(20 * S);
            using var pen = new Pen(Color.FromArgb(28, 255, 255, 255));
            for (int i = 1; i < items.Count; i++)
                e.Graphics.DrawLine(pen, pad, items[i].Top - 1, Width - pad, items[i].Top - 1);
        }
    }

    /// <summary>صف إعداد: العنوان والشرح يمين، والمفتاح/الزر يسار، في نص الصف عمودياً.</summary>
    class Row : Panel
    {
        float S => DeviceDpi / 96f;
        readonly Label title, desc;
        readonly Control? ctrl;

        public Row(string t, string d, Control? c)
        {
            BackColor = Theme.Card;
            RightToLeft = RightToLeft.Yes;
            title = new Label { Text = t, AutoSize = true, ForeColor = Theme.Text, Font = Theme.F(11), BackColor = Theme.Card, RightToLeft = RightToLeft.Yes };
            desc = new Label { Text = d, AutoSize = true, ForeColor = Theme.Muted, Font = Theme.F(9), BackColor = Theme.Card, RightToLeft = RightToLeft.Yes, Visible = d != "" };
            Controls.Add(title);
            Controls.Add(desc);
            ctrl = c;
            if (c != null) { c.Margin = new Padding(0); Controls.Add(c); }
        }

        public void Fit(int w)
        {
            Width = w;
            int gap = (int)(20 * S), vpad = (int)(14 * S);
            var cs = ctrl == null ? Size.Empty : ctrl.GetPreferredSize(Size.Empty);
            if (ctrl is Toggle) cs = ctrl.Size;
            int textW = Math.Max((int)(120 * S), w - cs.Width - (ctrl == null ? 0 : gap));
            title.MaximumSize = desc.MaximumSize = new Size(textW, 0);
            var ts = title.GetPreferredSize(new Size(textW, 0));
            var ds = desc.Visible ? desc.GetPreferredSize(new Size(textW, 0)) : Size.Empty;
            int textH = ts.Height + (desc.Visible ? ds.Height + (int)(3 * S) : 0);
            int h = Math.Max(textH, cs.Height) + vpad * 2;
            Height = h;
            int ty = (h - textH) / 2;
            title.SetBounds(w - ts.Width, ty, ts.Width, ts.Height);
            if (desc.Visible) desc.SetBounds(w - ds.Width, ty + ts.Height + (int)(3 * S), ds.Width, ds.Height);
            ctrl?.SetBounds(0, (h - cs.Height) / 2, cs.Width, cs.Height);
        }
    }

    /// <summary>زر قسم في القائمة الجانبية.</summary>
    class NavItem : Control
    {
        readonly string glyph, label;
        bool selected, hover;
        static readonly Font IconFont = new("Segoe MDL2 Assets", 13);
        readonly Font font = Theme.F(11.5f);
        readonly Font fontOn = Theme.F(11.5f, FontStyle.Bold);
        float S => DeviceDpi / 96f;

        public bool Selected { get => selected; set { selected = value; Invalidate(); } }

        public NavItem(string glyph, string label)
        {
            this.glyph = glyph;
            this.label = label;
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            Cursor = Cursors.Hand;
        }

        protected override void OnMouseEnter(EventArgs e) { base.OnMouseEnter(e); hover = true; Invalidate(); }
        protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); hover = false; Invalidate(); }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.Clear(Parent?.BackColor ?? Theme.Side);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            var r = new Rectangle(0, 0, Width - 1, Height - 1);
            if (selected || hover)
                using (var p = Theme.Round(r, 8 * S))
                using (var b = new SolidBrush(selected ? Theme.CardSel : Theme.Card))
                    g.FillPath(b, p);
            if (selected)
                using (var p = Theme.Round(new RectangleF(Width - 4 * S, Height * 0.25f, 4 * S, Height * 0.5f), 2 * S))
                using (var b = new SolidBrush(Theme.Hi))
                    g.FillPath(b, p);
            int ic = (int)(40 * S);
            var color = selected ? Color.White : Theme.Text;
            TextRenderer.DrawText(g, glyph, IconFont, new Rectangle(Width - ic - (int)(6 * S), 0, ic, Height), selected ? Theme.Hi : Theme.Muted,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
            TextRenderer.DrawText(g, label, selected ? fontOn : font, new Rectangle(0, 0, Width - ic - (int)(10 * S), Height), color,
                TextFormatFlags.Right | TextFormatFlags.VerticalCenter | TextFormatFlags.RightToLeft);
        }
    }

    /// <summary>معاينة ثيم: خلفيته وبطاقة ولون التحديد واسمه.</summary>
    class ThemeSwatch : Control
    {
        readonly Theme.Preset p;
        bool selected, hover;
        readonly Font font = Theme.F(9.5f);
        float S => DeviceDpi / 96f;

        public bool Selected { get => selected; set { selected = value; Invalidate(); } }

        public ThemeSwatch(Theme.Preset p)
        {
            this.p = p;
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            Cursor = Cursors.Hand;
            Size = new Size((int)(156 * S), (int)(124 * S));
            Margin = new Padding((int)(5 * S));
        }

        protected override void OnMouseEnter(EventArgs e) { base.OnMouseEnter(e); hover = true; Invalidate(); }
        protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); hover = false; Invalidate(); }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.Clear(Parent?.BackColor ?? Theme.Card);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            Color C(string h) => ColorTranslator.FromHtml(h);
            float m = 4 * S;
            var box = new RectangleF(m, m, Width - m * 2, Height - 30 * S);
            using (var path = Theme.Round(box, 10 * S))
            using (var b = new SolidBrush(C(p.Bg)))
                g.FillPath(b, path);
            // بلاطات صغيرة: وحدة محددة بلون التحديد
            float tw = box.Width / 5, th = tw * 1.4f, ty = box.Y + 12 * S;
            for (int i = 0; i < 3; i++)
            {
                var tr = new RectangleF(box.Right - 12 * S - (i + 1) * tw - i * 6 * S, ty, tw, th);
                using var tp = Theme.Round(tr, 4 * S);
                using var tb = new SolidBrush(i == 0 ? C(p.CardSel) : C(p.Card));
                g.FillPath(tb, tp);
                if (i == 0)
                    using (var pen = new Pen(C(p.Hi), 2 * S)) g.DrawPath(pen, tp);
            }
            // زر تشغيل صغير بلون التحديد
            var pr = new RectangleF(box.Right - 12 * S - tw * 1.6f, ty + th + 9 * S, tw * 1.6f, 11 * S);
            using (var pp = Theme.Round(pr, 5.5f * S))
            {
                if (p.Key == "auto")   // التلقائي: ألوان متغيّرة
                {
                    using var lg = new LinearGradientBrush(pr, Color.Red, Color.Blue, 0f)
                    {
                        InterpolationColors = new ColorBlend { Colors = new[] { C("#f43f5e"), C("#f59e0b"), C("#22c55e"), C("#3b82f6"), C("#a855f7") }, Positions = new[] { 0f, .25f, .5f, .75f, 1f } },
                    };
                    g.FillPath(lg, pp);
                }
                else using (var pb = new SolidBrush(C(p.Hi))) g.FillPath(pb, pp);
            }
            using (var ab = new SolidBrush(C(p.Accent)))
                g.FillEllipse(ab, box.X + 12 * S, ty, 12 * S, 12 * S);

            if (selected || hover)
                using (var path = Theme.Round(new RectangleF(m - 1, m - 1, box.Width + 2, box.Height + 2), 11 * S))
                using (var pen = new Pen(selected ? Theme.Hi : Color.FromArgb(120, 255, 255, 255), (selected ? 3 : 2) * S))
                    g.DrawPath(pen, path);
            var label = (selected ? "✓ " : "") + p.Name;
            TextRenderer.DrawText(g, label, font, new Rectangle(0, (int)(box.Bottom + 4 * S), Width, (int)(22 * S)),
                selected ? Color.White : Theme.Text, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.RightToLeft);
        }
    }
}
