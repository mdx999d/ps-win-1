using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;

namespace GameLauncher;

public enum ViewMode { Home, Library, Chat, Settings }

/// <summary>
/// الواجهة الرئيسية بأسلوب البلايستيشن: خلفية كبيرة للعبة المحددة، صف أيقونات،
/// شعار اللعبة وزر تشغيل كبير. ووضع "المكتبة" لعرض كل الألعاب في شبكة.
/// </summary>
public class HomeView : Control
{
    readonly MainForm app;
    public ViewMode Mode = ViewMode.Home;
    public List<Game> Items = new();
    public int Sel;
    public string Status = "";
    public List<(string key, string label)> Chips = new();
    public string ActiveChip = "all";

    // --- animation state
    readonly System.Windows.Forms.Timer anim = new() { Interval = 15 };
    float scrollX, libScrollY, libTargetY, fade;
    float[] tileT = Array.Empty<float>();
    string? lastBgKey, lastBgSrc;
    // حركات التنقّل: تلاشي الخلفية، انزلاق معلومات اللعبة، وانتقال الرئيسية ⇄ المكتبة (من 0 إلى 1)
    float bgT = 1, infoT = 1, modeT = 1;
    Bitmap? prevBg;
    long lastFrame;
    int modeOff;
    public bool Animations = true;

    static float Ease(float t) => 1 - (1 - t) * (1 - t) * (1 - t);
    void Kick(ref float t) { t = Animations ? 0 : 1; lastFrame = 0; StartAnim(); }

    // --- hit regions
    record Hit(Rectangle R, string Id, Action? Click, Action? Double = null, Action<Point>? Right = null, string? Tip = null);
    readonly List<Hit> hits = new();
    string? hoverId;

    float S => DeviceDpi / 96f;
    int P(float v) => (int)Math.Round(v * S);

    // --- fonts
    readonly Font fTab = Theme.F(15, FontStyle.Bold);
    readonly Font fTabOff = Theme.F(15);
    readonly Font fChip = Theme.F(10);
    readonly Font fTitle = Theme.F(30, FontStyle.Bold);
    readonly Font fMeta = Theme.F(10.5f);
    readonly Font fPlay = Theme.F(13, FontStyle.Bold);
    readonly Font fName = Theme.F(10, FontStyle.Bold);
    readonly Font fSmall = Theme.F(8.5f);
    readonly Font fClock = Theme.F(13);
    readonly Font fBig = Theme.F(28, FontStyle.Bold);
    readonly Font fIcon = new("Segoe MDL2 Assets", 14);
    readonly Font fIconBig = new("Segoe MDL2 Assets", 17);

    const string IcoSearch = "", IcoAdd = "", IcoSync = "", IcoFolder = "",
        IcoMore = "", IcoPlay = "", IcoStar = "", IcoStarFill = "", IcoPad = "";

    public HomeView(MainForm app)
    {
        this.app = app;
        SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint |
                 ControlStyles.ResizeRedraw | ControlStyles.Selectable, true);
        BackColor = Theme.Bg;
        anim.Tick += (_, _) => Animate();
        var clock = new System.Windows.Forms.Timer { Interval = 15000 };
        clock.Tick += (_, _) => Invalidate(new Rectangle(0, 0, Width, P(64)));
        clock.Start();
    }

    public Game? Current => Sel >= 0 && Sel < Items.Count ? Items[Sel] : null;

    public void SetItems(List<Game> items, string? keepId)
    {
        Items = items;
        int idx = keepId == null ? -1 : items.FindIndex(g => g.Id == keepId);
        Sel = idx >= 0 ? idx : (items.Count > 0 ? Math.Clamp(Sel, 0, items.Count - 1) : -1);
        if (Sel < 0 && items.Count > 0) Sel = 0;
        tileT = new float[items.Count];
        if (Sel >= 0) tileT[Sel] = 1;
        scrollX = TargetScrollX();
        ClampLibScroll(true);
        Invalidate();
    }

    public void SetSel(int i, bool ensureVisible = true)
    {
        if (Items.Count == 0) return;
        i = Math.Clamp(i, 0, Items.Count - 1);
        if (i == Sel) return;
        Sel = i;
        Kick(ref infoT);
        if (ensureVisible && Mode == ViewMode.Library) EnsureVisibleLib();
        StartAnim();
        Invalidate();
    }

    public void SetMode(ViewMode m)
    {
        if (m != Mode && m is ViewMode.Home or ViewMode.Library) { Kick(ref modeT); Kick(ref infoT); }
        Mode = m;
        if (m == ViewMode.Library) EnsureVisibleLib();
        Invalidate();
        Focus();
    }

    void StartAnim() { if (!anim.Enabled) anim.Start(); }

    void Animate()
    {
        bool moving = false;
        float Lerp(float a, float b, float k) => Math.Abs(b - a) < 0.5f ? b : a + (b - a) * k;

        long now = Environment.TickCount64;
        float dt = lastFrame == 0 ? 16 : Math.Min(60, now - lastFrame);
        lastFrame = now;
        bool Step(ref float t, float ms)
        {
            if (t >= 1) return false;
            t = Animations ? Math.Min(1, t + dt / ms) : 1;
            return t < 1;
        }
        moving |= Step(ref bgT, 380);
        moving |= Step(ref infoT, 300);
        moving |= Step(ref modeT, 320);
        if (bgT >= 1 && prevBg != null) { prevBg.Dispose(); prevBg = null; }

        var tx = TargetScrollX();
        float k = Animations ? 0.22f : 1f;
        if (Math.Abs(scrollX - tx) > 0.5f) { scrollX = Lerp(scrollX, tx, k); moving = true; } else scrollX = tx;

        for (int i = 0; i < tileT.Length; i++)
        {
            float t = i == Sel ? 1 : 0;
            if (Math.Abs(tileT[i] - t) > 0.01f) { tileT[i] += (t - tileT[i]) * (Animations ? 0.25f : 1f); moving = true; }
            else tileT[i] = t;
        }
        if (Math.Abs(libScrollY - libTargetY) > 0.5f) { libScrollY = Lerp(libScrollY, libTargetY, Animations ? 0.25f : 1f); moving = true; }
        else libScrollY = libTargetY;
        if (fade > 0.01f) { fade *= 0.82f; moving = true; } else fade = 0;

        Invalidate();
        if (!moving) { anim.Stop(); lastFrame = 0; }
    }

    // ================================================================ layout metrics
    float K => Math.Clamp(Height / (860f * S), 0.7f, 1.25f);   // يتأقلم مع حجم النافذة
    int Small => (int)(P(92) * K);
    int Big => (int)(P(124) * K);
    int TileGap => P(14);
    int MarginR => P(56);
    int TilesTop => P(132);

    float TargetScrollX() => Math.Max(0, Sel) * (Small + TileGap);

    // library grid
    int LW => P(158);
    int LH => P(237);
    int LGap => P(18);
    int GridTop => P(128);
    int LCols => Math.Max(1, (Width - LGap * 2 + LGap) / (LW + LGap));
    int LRowH => LH + P(64) + LGap;

    Rectangle LibCardRect(int i)
    {
        int cols = LCols, row = i / cols, col = i % cols;
        int total = cols * LW + (cols - 1) * LGap;
        int left = (Width - total) / 2;
        int x = left + (cols - 1 - col) * (LW + LGap);
        int y = GridTop + LGap + row * LRowH - (int)libScrollY + modeOff;
        return new Rectangle(x, y, LW, LH);
    }

    float LibMaxScroll()
    {
        int rows = (Items.Count + LCols - 1) / LCols;
        return Math.Max(0, rows * LRowH + LGap * 2 - (Height - GridTop));
    }

    void ClampLibScroll(bool snap = false)
    {
        libTargetY = Math.Clamp(libTargetY, 0, LibMaxScroll());
        if (snap) libScrollY = libTargetY;
        StartAnim();
    }

    void EnsureVisibleLib()
    {
        if (Sel < 0) return;
        int row = Sel / LCols;
        int top = row * LRowH, bottom = top + LRowH + LGap;
        int viewH = Height - GridTop;
        if (top < libTargetY) libTargetY = top;
        else if (bottom > libTargetY + viewH) libTargetY = bottom - viewH;
        ClampLibScroll();
    }

    protected override void OnResize(EventArgs e)
    {
        base.OnResize(e);
        ClampLibScroll(true);
        lastBgKey = null;
    }

    // ================================================================ input
    protected override bool IsInputKey(Keys k) =>
        k is Keys.Left or Keys.Right or Keys.Up or Keys.Down or Keys.Tab or Keys.Enter or Keys.Space || base.IsInputKey(k);

    public void Nav(int dx, int dy)
    {
        if (Items.Count == 0 || Mode is ViewMode.Chat or ViewMode.Settings) return;
        if (Mode == ViewMode.Home)
        {
            if (dy > 0 && dx == 0) return;
            SetSel(Sel + (dx != 0 ? dx : 0));
        }
        else
        {
            SetSel(Sel + dx + dy * LCols);
        }
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        switch (e.KeyCode)
        {
            case Keys.Left: Nav(+1, 0); break;   // الترتيب من اليمين لليسار
            case Keys.Right: Nav(-1, 0); break;
            case Keys.Up: Nav(0, -1); break;
            case Keys.Down: Nav(0, +1); break;
            case Keys.Home: SetSel(0); break;
            case Keys.End: SetSel(Items.Count - 1); break;
            case Keys.Enter: case Keys.Space: if (Current != null) app.Play(Current); break;
            case Keys.Tab: app.SwitchMode(); break;
            case Keys.Escape: if (Mode == ViewMode.Library) app.SetMode(ViewMode.Home); break;
            case Keys.Apps:
                if (Current != null) app.ShowGameMenu(Current, PointToScreen(new Point(Width / 2, Height / 2)));
                break;
            default: return;
        }
        e.Handled = true;
    }

    protected override void OnMouseWheel(MouseEventArgs e)
    {
        base.OnMouseWheel(e);
        if (Mode is ViewMode.Chat or ViewMode.Settings) return;
        if (Mode == ViewMode.Home)
        {
            if (e.Y < TilesTop + Big * 3 / 2 + P(60)) Nav(e.Delta > 0 ? -1 : 1, 0);
        }
        else
        {
            libTargetY -= e.Delta / 120f * P(120);
            ClampLibScroll();
        }
    }

    Hit? HitAt(Point p)
    {
        for (int i = hits.Count - 1; i >= 0; i--)
            if (hits[i].R.Contains(p)) return hits[i];
        return null;
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        var h = HitAt(e.Location);
        var id = h?.Id;
        Cursor = h != null ? Cursors.Hand : Cursors.Default;
        if (id != hoverId) { hoverId = id; Invalidate(); }
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        base.OnMouseLeave(e);
        if (hoverId != null) { hoverId = null; Invalidate(); }
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        Focus();
        var h = HitAt(e.Location);
        if (h == null) return;
        if (e.Button == MouseButtons.Left) h.Click?.Invoke();
        else if (e.Button == MouseButtons.Right) { h.Click?.Invoke(); h.Right?.Invoke(PointToScreen(e.Location)); }
    }

    protected override void OnMouseDoubleClick(MouseEventArgs e)
    {
        base.OnMouseDoubleClick(e);
        if (e.Button == MouseButtons.Left) HitAt(e.Location)?.Double?.Invoke();
    }

    // ================================================================ background
    Bitmap? bgBmp;

    Bitmap? Background(Game? g)
    {
        string key;
        string? src = null;
        bool blur = false;
        if (g != null && File.Exists(g.Hero)) { src = g.Hero; }
        else if (g != null && File.Exists(g.Cover)) { src = g.Cover; blur = true; }
        key = $"{src}|{Width}|{Height}|{blur}";
        if (key == lastBgKey && bgBmp != null) return bgBmp;
        if (lastBgKey != null && src != lastBgSrc && bgBmp != null && Animations)
        {
            // تلاشي ناعم من خلفية اللعبة السابقة للجديدة
            prevBg?.Dispose();
            prevBg = bgBmp;
            bgT = 0;
            lastFrame = 0;
        }
        else
        {
            if (lastBgKey != null && src != lastBgSrc && Animations) fade = 0.6f;
            bgBmp?.Dispose();
        }
        lastBgKey = key;
        lastBgSrc = src;
        bgBmp = null;
        if (src == null || Width < 10 || Height < 10) { StartAnim(); return null; }
        try
        {
            using var ms = new MemoryStream(File.ReadAllBytes(src));
            using var img = Image.FromStream(ms);
            var bmp = new Bitmap(Width, Height, PixelFormat.Format32bppPArgb);
            using var g2 = Graphics.FromImage(bmp);
            g2.InterpolationMode = InterpolationMode.HighQualityBicubic;
            g2.PixelOffsetMode = PixelOffsetMode.HighQuality;
            if (blur)
            {
                int sw = Math.Max(8, Width / 28), sh = Math.Max(8, Height / 28);
                using var small = new Bitmap(sw, sh);
                using (var gs = Graphics.FromImage(small))
                {
                    gs.InterpolationMode = InterpolationMode.HighQualityBilinear;
                    DrawFill(gs, img, new Rectangle(0, 0, sw, sh), 0.3f);
                }
                g2.InterpolationMode = InterpolationMode.HighQualityBilinear;
                g2.DrawImage(small, new Rectangle(-P(20), -P(20), Width + P(40), Height + P(40)));
            }
            else DrawFill(g2, img, new Rectangle(0, 0, Width, Height), 0.25f);
            bgBmp = bmp;
        }
        catch { bgBmp = null; }
        StartAnim();
        return bgBmp;
    }

    /// <summary>رسم صورة بشفافية (للتلاشي).</summary>
    static void DrawAlpha(Graphics g, Image img, Rectangle r, float alpha)
    {
        if (alpha <= 0.01f) return;
        using var ia = new ImageAttributes();
        ia.SetColorMatrix(new ColorMatrix { Matrix33 = Math.Clamp(alpha, 0, 1) });
        var im = g.InterpolationMode;
        if (r.Width == img.Width && r.Height == img.Height) g.InterpolationMode = InterpolationMode.NearestNeighbor;   // أسرع بدون فرق بالشكل
        g.DrawImage(img, r, 0, 0, img.Width, img.Height, GraphicsUnit.Pixel, ia);
        g.InterpolationMode = im;
    }

    /// <summary>رسم صورة تملأ المستطيل مع القص (focusY = موضع القص العمودي).</summary>
    static void DrawFill(Graphics g, Image img, Rectangle r, float focusY)
    {
        float k = Math.Max((float)r.Width / img.Width, (float)r.Height / img.Height);
        float sw = r.Width / k, sh = r.Height / k;
        var srcR = new RectangleF((img.Width - sw) / 2, (img.Height - sh) * focusY, sw, sh);
        g.DrawImage(img, r, srcR, GraphicsUnit.Pixel);
    }

    // ================================================================ painting
    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        hits.Clear();
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
        g.InterpolationMode = InterpolationMode.HighQualityBicubic;
        g.PixelOffsetMode = PixelOffsetMode.HighQuality;

        // ---- الخلفية
        var cur = Current;
        var bg = Background(cur);
        modeOff = (int)((1 - Ease(modeT)) * P(40));
        float eb = Ease(bgT);
        bool blending = prevBg != null && eb < 0.999f;
        if (blending) g.DrawImageUnscaled(prevBg!, 0, 0);
        else if (bg == null)
        {
            var c = cur != null ? Theme.Placeholders[cur.Name.Sum(ch => ch) % Theme.Placeholders.Length] : Theme.AccentDark;
            using var lg = new LinearGradientBrush(ClientRectangle, ControlPaint.Dark(c, 0.55f), Theme.Bg, 70f);
            g.FillRectangle(lg, ClientRectangle);
        }
        if (bg != null)
        {
            if (blending) DrawAlpha(g, bg, new Rectangle(0, 0, bg.Width, bg.Height), eb);
            else g.DrawImageUnscaled(bg, 0, 0);
        }

        // طبقات التعتيم
        using (var dim = new SolidBrush(Color.FromArgb(Mode == ViewMode.Home ? 55 : Mode == ViewMode.Library ? 185 : 225, 8, 10, 14)))
            g.FillRectangle(dim, ClientRectangle);
        if (Mode == ViewMode.Home)
        {
            var top = new Rectangle(0, 0, Width, P(230));
            using (var lg = new LinearGradientBrush(top, Color.FromArgb(215, 10, 12, 16), Color.FromArgb(0, 10, 12, 16), 90f))
                g.FillRectangle(lg, top);
            var bot = new Rectangle(0, Height * 2 / 5, Width, Height - Height * 2 / 5 + 1);
            using (var lg = new LinearGradientBrush(bot, Color.FromArgb(0, Theme.Bg), Color.FromArgb(245, Theme.Bg), 90f))
                g.FillRectangle(lg, bot);
            var side = new Rectangle(Width / 3, 0, Width - Width / 3 + 1, Height);
            using (var lg = new LinearGradientBrush(side, Color.FromArgb(0, 0, 0, 0), Color.FromArgb(150, 0, 0, 0), 0f))
                g.FillRectangle(lg, side);
        }
        if (fade > 0)
            using (var fb = new SolidBrush(Color.FromArgb((int)(fade * 255), Theme.Bg)))
                g.FillRectangle(fb, ClientRectangle);

        DrawTopBar(g);
        if (Mode is ViewMode.Chat or ViewMode.Settings) return;
        DrawChips(g);

        if (Items.Count == 0) { DrawEmpty(g); return; }
        if (Mode == ViewMode.Home) DrawHome(g);
        else DrawLibrary(g);
    }

    static readonly TextFormatFlags Rtl = TextFormatFlags.RightToLeft | TextFormatFlags.Right | TextFormatFlags.NoPrefix;

    void DrawTopBar(Graphics g)
    {
        int y = P(14), h = P(40);
        int x = Width - MarginR;
        foreach (var (mode, label) in new[] { (ViewMode.Home, "الرئيسية"), (ViewMode.Library, "المكتبة"), (ViewMode.Chat, "الدردشة"), (ViewMode.Settings, "الإعدادات") })
        {
            bool on = Mode == mode;
            var f = on ? fTab : fTabOff;
            var sz = TextRenderer.MeasureText(g, label, f);
            var r = new Rectangle(x - sz.Width, y, sz.Width, h);
            var id = "tab" + mode;
            TextRenderer.DrawText(g, label, f, r, on ? Color.White : (hoverId == id ? Theme.Text : Theme.Muted),
                TextFormatFlags.VerticalCenter | Rtl);
            if (on)
                using (var b = new SolidBrush(Theme.Hi))
                    g.FillRectangle(b, r.X + P(4), r.Bottom, r.Width - P(8), P(3));
            var m = mode;
            hits.Add(new Hit(r, id, () => app.SetMode(m)));
            x -= sz.Width + P(30);
        }

        // الأيقونات على اليسار
        int ix = P(28);
        var clock = DateTime.Now.ToString("HH:mm");
        var csz = TextRenderer.MeasureText(g, clock, fClock);
        TextRenderer.DrawText(g, clock, fClock, new Rectangle(ix, y, csz.Width, h), Color.White, TextFormatFlags.VerticalCenter);
        ix += csz.Width + P(18);

        foreach (var (id, glyph, tip, act) in new (string, string, string, Action)[]
                 {
                     ("search", IcoSearch, "بحث (Ctrl+F)", app.ShowSearch),
                     ("add", IcoAdd, "إضافة لعبة (Ctrl+N)", app.AddGame),
                     ("import", IcoSync, "البحث عن ألعابي في كل اللانشرات", app.ImportAll),
                     ("scan", IcoFolder, "فحص مجلد ألعاب", app.ScanFolder),
                     ("full", app.Fullscreen ? "\uE73F" : "\uE740", app.Fullscreen ? "الخروج من ملء الشاشة (F11)" : "ملء الشاشة (F11)", () => app.SetFullscreen(!app.Fullscreen)),
                 })
        {
            var r = new Rectangle(ix, y, h, h);
            bool hov = hoverId == id;
            if (hov) using (var b = new SolidBrush(Color.FromArgb(60, 255, 255, 255))) g.FillEllipse(b, r);
            TextRenderer.DrawText(g, glyph, fIcon, r, Color.White, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
            hits.Add(new Hit(r, id, act, Tip: tip));
            if (hov) DrawTip(g, tip, new Point(r.X, r.Bottom + P(6)));
            ix += h + P(6);
        }

        var status = Status;
        if (status == "")
        {
            var parts = new List<string>();
            var total = app.Lib.Games.Sum(gm => gm.Playtime);
            if (total > 0) parts.Add("إجمالي اللعب: " + Util.FmtHours(total));
            if (app.PadName != "") parts.Add("🎮 " + app.PadName + " متصلة");
            status = string.Join("   •   ", parts);
        }
        if (status != "" && !app.SearchVisible)
        {
            var sr = new Rectangle(ix + P(10), y, Math.Max(0, x - ix - P(20)), h);
            TextRenderer.DrawText(g, status, fSmall, sr, Color.FromArgb(200, 220, 224, 232), TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.Left);
        }
    }

    void DrawTip(Graphics g, string tip, Point at)
    {
        var sz = TextRenderer.MeasureText(g, tip, fSmall);
        var r = new Rectangle(at.X, at.Y, sz.Width + P(16), sz.Height + P(8));
        using (var p = Theme.Round(r, P(6)))
        using (var b = new SolidBrush(Color.FromArgb(235, 30, 33, 40)))
            g.FillPath(b, p);
        TextRenderer.DrawText(g, tip, fSmall, r, Color.White, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.RightToLeft);
    }

    void DrawChips(Graphics g)
    {
        int y = P(72), h = P(32);
        int x = Width - MarginR;
        foreach (var (key, label) in Chips)
        {
            var sz = TextRenderer.MeasureText(g, label, fChip);
            int w = sz.Width + P(24);
            if (x - w < P(40)) break;
            var r = new Rectangle(x - w, y, w, h);
            bool on = ActiveChip == key, hov = hoverId == "chip" + key;
            using (var p = Theme.Round(r, h / 2f))
            {
                using var b = new SolidBrush(on ? Theme.Hi : Color.FromArgb(hov ? 80 : 45, 255, 255, 255));
                g.FillPath(b, p);
            }
            TextRenderer.DrawText(g, label, fChip, r, on ? Theme.HiText : Color.White,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
            var k = key;
            hits.Add(new Hit(r, "chip" + key, () => app.SetChip(k)));
            x -= w + P(8);
        }

        if (Mode == ViewMode.Library)
        {
            // أزرار الترتيب على اليسار
            int sx = P(28);
            var lbl = "ترتيب:";
            var lsz = TextRenderer.MeasureText(g, lbl, fChip);
            foreach (var (key, label) in MainForm.Sorts.Reverse())
            {
                var sz = TextRenderer.MeasureText(g, label, fChip);
                int w = sz.Width + P(20);
                var r = new Rectangle(sx, y, w, h);
                bool on = app.Lib.Sort == key, hov = hoverId == "sort" + key;
                if (on || hov)
                    using (var p = Theme.Round(r, h / 2f))
                    using (var b = new SolidBrush(on ? Color.FromArgb(90, 255, 255, 255) : Color.FromArgb(40, 255, 255, 255)))
                        g.FillPath(b, p);
                TextRenderer.DrawText(g, label, fChip, r, on ? Color.White : Theme.Muted,
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
                var k = key;
                hits.Add(new Hit(r, "sort" + key, () => app.SetSort(k)));
                sx += w + P(4);
            }
            TextRenderer.DrawText(g, lbl, fChip, new Rectangle(sx, y, lsz.Width + P(6), h), Theme.Muted, TextFormatFlags.VerticalCenter);
        }
    }

    void DrawEmpty(Graphics g)
    {
        var lib = app.Lib.Games.Count == 0;
        var msg = lib ? "مكتبتك فارغة" : "لا توجد ألعاب هنا";
        var r = new Rectangle(0, Height / 2 - P(90), Width, P(50));
        TextRenderer.DrawText(g, msg, fBig, r, Color.White, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
        if (!lib) return;
        var sub = "اضغط الزر وراح أدوّر على ألعابك في Steam و Epic و Xbox و EA و Ubisoft و GOG وغيرها";
        TextRenderer.DrawText(g, sub, fMeta, new Rectangle(0, r.Bottom + P(6), Width, P(30)), Theme.Muted,
            TextFormatFlags.HorizontalCenter | TextFormatFlags.RightToLeft);
        var label = "ابحث عن ألعابي";
        var bw = P(240);
        var br = new Rectangle((Width - bw) / 2, r.Bottom + P(56), bw, P(54));
        DrawPill(g, br, IcoSync + "  ", label, Theme.Hi, Theme.HiText, hoverId == "emptyImport");
        hits.Add(new Hit(br, "emptyImport", app.ImportAll));
    }

    void DrawPill(Graphics g, Rectangle r, string glyph, string label, Color bg, Color fg, bool hov)
    {
        using (var p = Theme.Round(r, r.Height / 2f))
        using (var b = new SolidBrush(hov ? ControlPaint.Light(bg, 0.3f) : bg))
            g.FillPath(b, p);
        if (hov && bg == Theme.Hi)
            using (var p = Theme.Round(Rectangle.Inflate(r, P(3), P(3)), (r.Height + P(6)) / 2f))
            using (var pen = new Pen(Color.FromArgb(120, 255, 255, 255), P(2)))
                g.DrawPath(pen, p);
        var tsz = TextRenderer.MeasureText(g, label, fPlay);
        var isz = TextRenderer.MeasureText(g, glyph.Trim(), fIcon);
        int total = tsz.Width + isz.Width + P(6);
        int sx = r.X + (r.Width - total) / 2;
        // RTL: الأيقونة على اليمين
        TextRenderer.DrawText(g, glyph.Trim(), fIcon, new Rectangle(sx + tsz.Width + P(6), r.Y, isz.Width, r.Height), fg,
            TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
        TextRenderer.DrawText(g, label, fPlay, new Rectangle(sx, r.Y, tsz.Width, r.Height), fg,
            TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
    }

    void DrawCircleBtn(Graphics g, Rectangle r, string glyph, Color fg, bool hov)
    {
        using (var b = new SolidBrush(Color.FromArgb(hov ? 110 : 60, 255, 255, 255)))
            g.FillEllipse(b, r);
        TextRenderer.DrawText(g, glyph, fIconBig, r, fg, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
    }

    // ---------------------------------------------------------------- Home (PS style)
    void DrawHome(Graphics g)
    {
        int top = TilesTop + modeOff;
        float x = Width - MarginR + scrollX;   // الحافة اليمنى للبلاطة الأولى
        for (int i = 0; i < Items.Count; i++)
        {
            float t = i < tileT.Length ? tileT[i] : 0;
            int size = (int)(Small + (Big - Small) * t);
            int right = (int)x;
            x -= size + TileGap;
            if (right < -Big || right - size > Width + Big) continue;
            var r = new Rectangle(right - size, top, size, size * 3 / 2);
            DrawTile(g, Items[i], r, i == Sel, t);
            int idx = i;
            hits.Add(new Hit(r, "tile" + i, () => SetSel(idx), () => app.Play(Items[idx]),
                p => app.ShowGameMenu(Items[idx], p)));
        }

        var game = Current;
        if (game == null) return;

        // اسم اللعبة تحت البلاطة المحددة
        float ei = Ease(infoT);
        int infoTop = top + Big * 3 / 2 + P(16) + (int)((1 - ei) * P(30));   // معلومات اللعبة تنزلق لمكانها
        int maxTitleW = Math.Min(P(640), Width - MarginR - P(60));
        var tr = new Rectangle(Width - MarginR - maxTitleW, infoTop, maxTitleW, 0);

        int y;
        var logo = Images.Cover(game.Logo, 0, 0, keepAspect: true);
        int availH = Height - infoTop - P(175);
        if (logo != null && availH > P(50))
        {
            float k = Math.Min(Math.Min((float)P(420) / logo.Width, (float)Math.Min(P(150), availH) / logo.Height), 1.5f * S);
            int lw = (int)(logo.Width * k), lh = (int)(logo.Height * k);
            var lr = new Rectangle(Width - MarginR - lw, infoTop + P(10), lw, lh);
            if (ei < 0.999f) DrawAlpha(g, logo, lr, ei); else g.DrawImage(logo, lr);
            y = lr.Bottom + P(18);
        }
        else
        {
            var flags = TextFormatFlags.WordBreak | Rtl | TextFormatFlags.EndEllipsis;
            var sz = TextRenderer.MeasureText(g, game.Name, fTitle, new Size(maxTitleW, P(140)), flags);
            var r = new Rectangle(Width - MarginR - maxTitleW, infoTop + P(10), maxTitleW, Math.Min(sz.Height, P(140)));
            TextRenderer.DrawText(g, game.Name, fTitle, new Rectangle(r.X + P(2), r.Y + P(2), r.Width, r.Height), Color.FromArgb(160, 0, 0, 0), flags);
            TextRenderer.DrawText(g, game.Name, fTitle, r, Color.White, flags);
            y = r.Bottom + P(14);
        }

        // معلومات
        var parts = new List<string>();
        var src = Detect.SourceName(game.Source);
        if (src != "") parts.Add(src);
        parts.Add("⏱ " + (game.Playtime > 0 ? Util.FmtPlaytime(game.Playtime) : "لم تُلعب بعد"));
        if (game.LastPlayed > 0) parts.Add("آخر تشغيل: " + Util.FmtDate(game.LastPlayed));
        TextRenderer.DrawText(g, string.Join("   •   ", parts), fMeta,
            new Rectangle(P(40), y, Width - MarginR - P(40), P(26)), Color.FromArgb(220, 230, 232, 240), Rtl);
        y += P(42);

        // الأزرار
        bool running = app.IsRunning(game.Id);
        var pr = new Rectangle(Width - MarginR - P(200), y, P(200), P(54));
        if (running) DrawPill(g, pr, IcoPlay, "تعمل الآن", Theme.Green, Color.White, hoverId == "play");
        else DrawPill(g, pr, IcoPlay, "تشغيل", Theme.Hi, Theme.HiText, hoverId == "play");
        hits.Add(new Hit(pr, "play", () => app.Play(game)));

        var mr = new Rectangle(pr.X - P(16) - P(54), y, P(54), P(54));
        DrawCircleBtn(g, mr, IcoMore, Color.White, hoverId == "more");
        hits.Add(new Hit(mr, "more", () => app.ShowGameMenu(game, PointToScreen(new Point(mr.X, mr.Bottom))), Tip: "خيارات"));
        var fr = new Rectangle(mr.X - P(12) - P(54), y, P(54), P(54));
        DrawCircleBtn(g, fr, game.Favorite ? IcoStarFill : IcoStar, game.Favorite ? Theme.Gold : Color.White, hoverId == "fav");
        hits.Add(new Hit(fr, "fav", () => app.ToggleFav(game), Tip: "مفضّلة"));
        if (hoverId == "more") DrawTip(g, "خيارات", new Point(mr.X, mr.Bottom + P(6)));
        if (hoverId == "fav") DrawTip(g, game.Favorite ? "إزالة من المفضّلة" : "إضافة للمفضّلة", new Point(fr.X, fr.Bottom + P(6)));

        // تلميح التحكم
        var hint = "✕ / Enter تشغيل    ◀ ▶ تنقّل    □ / Tab المكتبة    △ مفضّلة    L1 R1 الفلاتر    Options خيارات";
        TextRenderer.DrawText(g, hint, fSmall, new Rectangle(P(28), Height - P(34), Width - P(56), P(22)),
            Color.FromArgb(150, 200, 205, 215), Rtl);
    }

    void DrawTile(Graphics g, Game game, Rectangle r, bool sel, float t)
    {
        float rad = P(10);
        using var path = Theme.Round(r, rad);
        var st = g.Save();
        g.SetClip(path);
        var img = Images.Tile(game.Cover, Big, Big * 3 / 2);
        if (img != null) g.DrawImage(img, r);
        else DrawPlaceholder(g, game, r, r.Width / 2);
        if (!sel)
            using (var b = new SolidBrush(Color.FromArgb(40, 0, 0, 0))) g.FillRectangle(b, r);
        if (app.IsRunning(game.Id))
        {
            var bar = new Rectangle(r.X, r.Bottom - P(5), r.Width, P(5));
            using var gb = new SolidBrush(Theme.Green);
            g.FillRectangle(gb, bar);
        }
        g.Restore(st);

        if (t > 0.05f)
        {
            using var pen = new Pen(Color.FromArgb((int)(255 * t), Theme.Hi), P(3));
            using var op = Theme.Round(Rectangle.Inflate(r, P(4), P(4)), rad + P(4));
            g.DrawPath(pen, op);
        }
        if (game.Favorite)
            TextRenderer.DrawText(g, "★", fName, new Rectangle(r.X + P(4), r.Y + P(2), P(22), P(22)), Theme.Gold,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
    }

    void DrawPlaceholder(Graphics g, Game game, Rectangle r, int iconSize)
    {
        var col = Theme.Placeholders[game.Name.Sum(c => c) % Theme.Placeholders.Length];
        using (var lg = new LinearGradientBrush(r, ControlPaint.Light(col, 0.1f), ControlPaint.Dark(col, 0.25f), 60f))
            g.FillRectangle(lg, r);
        var iconPath = Util.IsExe(game.Target) ? game.Target : game.IconPath;
        int isz = Math.Min(iconSize, P(96));
        var icon = Images.FileIcon(iconPath, Math.Min(256, Math.Max(48, P(96))));
        var flags = TextFormatFlags.HorizontalCenter | TextFormatFlags.WordBreak | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix;
        if (icon != null)
        {
            int iy = r.Y + (r.Height - isz) / 2 - P(10);
            g.DrawImage(icon, new Rectangle(r.X + (r.Width - isz) / 2, iy, isz, isz));
            if (r.Width > P(100))
                TextRenderer.DrawText(g, game.Name, fSmall, new Rectangle(r.X + P(6), iy + isz + P(8), r.Width - P(12), P(36)), Color.White, flags);
        }
        else
        {
            // بدل أيقونة ويندوز العامة: اسم اللعبة بخط كبير
            using var f = Theme.F(Math.Clamp(r.Width / S / 7.5f, 9, 22), FontStyle.Bold);
            var tr = new Rectangle(r.X + P(8), r.Y, r.Width - P(16), r.Height);
            var sz = TextRenderer.MeasureText(g, game.Name, f, new Size(tr.Width, r.Height), flags);
            tr = new Rectangle(tr.X, r.Y + (r.Height - Math.Min(sz.Height, r.Height)) / 2, tr.Width, Math.Min(sz.Height, r.Height));
            TextRenderer.DrawText(g, game.Name, f, new Rectangle(tr.X + 1, tr.Y + 2, tr.Width, tr.Height), Color.FromArgb(90, 0, 0, 0), flags);
            TextRenderer.DrawText(g, game.Name, f, tr, Color.White, flags);
        }
    }

    // ---------------------------------------------------------------- Library grid
    void DrawLibrary(Graphics g)
    {
        var area = new Rectangle(0, GridTop, Width, Height - GridTop);
        var st = g.Save();
        g.SetClip(area);
        for (int i = 0; i < Items.Count; i++)
        {
            var r = LibCardRect(i);
            var full = new Rectangle(r.X, r.Y, r.Width, r.Height + P(62));
            if (full.Bottom < GridTop || full.Top > Height) continue;
            var game = Items[i];
            bool sel = i == Sel, hov = hoverId == "lib" + i;

            if (hov && !sel)
            {
                using var hp = Theme.Round(Rectangle.Inflate(r, P(3), P(3)), P(12));
                using var hb = new Pen(Color.FromArgb(110, 255, 255, 255), P(2));
                g.DrawPath(hb, hp);
            }
            using (var path = Theme.Round(r, P(9)))
            {
                var s2 = g.Save();
                g.SetClip(path, CombineMode.Intersect);
                var img = Images.Tile(game.Cover, LW, LH);
                if (img != null) g.DrawImage(img, r);
                else
                {
                    DrawPlaceholder(g, game, r, P(80));
                    var src = Detect.SourceName(game.Source);
                    if (src != "")
                        TextRenderer.DrawText(g, src, fSmall, new Rectangle(r.X, r.Bottom - P(26), r.Width, P(20)),
                            Color.FromArgb(220, 255, 255, 255), TextFormatFlags.HorizontalCenter);
                }
                if (app.IsRunning(game.Id))
                {
                    var bar = new Rectangle(r.X, r.Bottom - P(24), r.Width, P(24));
                    using var gb = new SolidBrush(Color.FromArgb(235, Theme.Green));
                    g.FillRectangle(gb, bar);
                    TextRenderer.DrawText(g, "تعمل الآن", fSmall, bar, Color.White, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
                }
                g.Restore(s2);
            }
            if (sel)
            {
                using var op = Theme.Round(Rectangle.Inflate(r, P(4), P(4)), P(13));
                using var pen = new Pen(Theme.Hi, P(3));
                g.DrawPath(pen, op);
            }
            if (game.Favorite)
            {
                var sr = new Rectangle(r.Right - P(30), r.Y + P(5), P(25), P(25));
                using (var sb = new SolidBrush(Color.FromArgb(160, 0, 0, 0))) g.FillEllipse(sb, sr);
                TextRenderer.DrawText(g, "★", fName, sr, Theme.Gold, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
            }
            var nr = new Rectangle(r.X - P(4), r.Bottom + P(8), r.Width + P(8), P(22));
            TextRenderer.DrawText(g, game.Name, fName, nr, sel ? Color.White : Theme.Text,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine);
            var hrs = game.Playtime > 0 ? "⏱ " + Util.FmtHours(game.Playtime) : "لم تُلعب بعد";
            TextRenderer.DrawText(g, hrs, fSmall, new Rectangle(nr.X, nr.Bottom + P(2), nr.Width, P(20)), Theme.Muted,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine);

            int idx = i;
            var hr = Rectangle.Intersect(full, area);
            hits.Add(new Hit(hr, "lib" + i, () => SetSel(idx, false), () => app.Play(Items[idx]),
                p => app.ShowGameMenu(Items[idx], p)));
        }
        g.Restore(st);

        // شريط التمرير
        var max = LibMaxScroll();
        if (max > 0)
        {
            int trackH = area.Height - P(20);
            int thumbH = Math.Max(P(40), (int)(trackH * area.Height / (area.Height + max)));
            int thumbY = area.Y + P(10) + (int)((trackH - thumbH) * (libScrollY / max));
            using var tb = new SolidBrush(Color.FromArgb(90, 255, 255, 255));
            using var tp = Theme.Round(new Rectangle(P(8), thumbY, P(5), thumbH), P(2));
            g.FillPath(tb, tp);
        }
    }
}
