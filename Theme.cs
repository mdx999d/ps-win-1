using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;

namespace GameLauncher;

public static class Theme
{
    // الألوان تتغيّر حسب الثيم المختار (Theme.Apply)
    public static Color Bg, Side, Card, CardHover, CardSel, Accent, AccentDark;
    /// <summary>لون التحديد: إطار اللعبة المحددة، الخط تحت التبويبة، الفلتر المختار، زر التشغيل.</summary>
    public static Color Hi, HiText;
    public static readonly Color Text = ColorTranslator.FromHtml("#e8eaf0");
    public static readonly Color Muted = ColorTranslator.FromHtml("#8a90a0");
    public static readonly Color Danger = ColorTranslator.FromHtml("#e05555");
    public static readonly Color Gold = ColorTranslator.FromHtml("#f5c542");
    public static readonly Color Green = ColorTranslator.FromHtml("#2fb36a");

    public record Preset(string Key, string Name, string Bg, string Side, string Card, string CardHover, string CardSel,
        string Accent, string AccentDark, string Hi, string HiText);

    public static readonly Preset[] Presets =
    {
        new("auto", "تلقائي (من ألوان اللعبة)", "#121418", "#1a1d23", "#22262e", "#2c313b", "#353d4d", "#4f8cff", "#3a6fd8", "#ffffff", "#000000"),
        new("ps", "بلايستيشن (الأصلي)", "#15171c", "#1c1f26", "#242832", "#2e3340", "#33415e", "#4f8cff", "#3a6fd8", "#ffffff", "#000000"),
        new("oled", "أسود OLED", "#000000", "#0a0a0a", "#151515", "#222222", "#2c2c2c", "#3ea6ff", "#2b86d6", "#ffffff", "#000000"),
        new("blue", "أزرق ليلي", "#0b1424", "#101c31", "#16253f", "#1e3152", "#264066", "#38bdf8", "#0ea5e9", "#38bdf8", "#04121f"),
        new("purple", "بنفسجي نيون", "#120c1e", "#1a1229", "#241a38", "#2f2348", "#3d2d5e", "#a855f7", "#8b3fd9", "#d8b4fe", "#1a0b2e"),
        new("red", "أحمر", "#170d0f", "#201214", "#2c181b", "#3a2024", "#4a272c", "#e5484d", "#c23a3f", "#ff6b6f", "#ffffff"),
        new("green", "أخضر زمردي", "#0c1512", "#111d19", "#182922", "#20352d", "#29443a", "#22c55e", "#16a34a", "#4ade80", "#052e16"),
        new("gold", "ذهبي رملي", "#15120c", "#1d1911", "#29231a", "#352d21", "#43392a", "#e0b84f", "#c49b33", "#f5c542", "#2a2000"),
    };

    public static string Current { get; private set; } = "ps";

    public static void Apply(string? key)
    {
        var p = Presets.FirstOrDefault(x => x.Key == key) ?? Presets[0];
        Current = p.Key;
        Color C(string h) => ColorTranslator.FromHtml(h);
        Bg = C(p.Bg); Side = C(p.Side); Card = C(p.Card); CardHover = C(p.CardHover); CardSel = C(p.CardSel);
        Accent = C(p.Accent); AccentDark = C(p.AccentDark); Hi = C(p.Hi); HiText = C(p.HiText);
    }

    static Theme() => Apply("ps");

    /// <summary>الثيم التلقائي: لون التحديد والأزرار ياخذ أبرز لون في صورة اللعبة المحددة.</summary>
    public static bool SetDynamic(Color c)
    {
        if (Current != "auto" || c.IsEmpty) return false;
        // نخلي اللون زاهي وفاتح كفاية عشان يبان فوق الخلفية الداكنة
        float h = c.GetHue(), sat = Math.Clamp(c.GetSaturation() * 1.2f, 0.45f, 0.9f), l = Math.Clamp(c.GetBrightness(), 0.58f, 0.72f);
        var hi = FromHsl(h, sat, l);
        if (hi == Hi) return false;
        Hi = hi;
        Accent = FromHsl(h, sat, 0.55f);
        AccentDark = FromHsl(h, sat, 0.45f);
        HiText = (hi.R * 0.299 + hi.G * 0.587 + hi.B * 0.114) > 150 ? Color.FromArgb(14, 14, 18) : Color.White;
        return true;
    }

    static Color FromHsl(float h, float s, float l)
    {
        float c = (1 - Math.Abs(2 * l - 1)) * s, x = c * (1 - Math.Abs(h / 60 % 2 - 1)), m = l - c / 2;
        (float r, float g, float b) = h switch { < 60 => (c, x, 0f), < 120 => (x, c, 0f), < 180 => (0f, c, x), < 240 => (0f, x, c), < 300 => (x, 0f, c), _ => (c, 0f, x) };
        return Color.FromArgb((int)((r + m) * 255), (int)((g + m) * 255), (int)((b + m) * 255));
    }

    /// <summary>أبرز لون في الصورة (الألوان الزاهية لها وزن أكبر).</summary>
    public static Color Vibrant(Image img)
    {
        using var small = new Bitmap(24, 24);
        using (var g = Graphics.FromImage(small)) { g.InterpolationMode = InterpolationMode.Bilinear; g.DrawImage(img, 0, 0, 24, 24); }
        double r = 0, gg = 0, b = 0, wsum = 0;
        for (int y = 0; y < 24; y++)
            for (int x = 0; x < 24; x++)
            {
                var p = small.GetPixel(x, y);
                double sat = p.GetSaturation(), v = Math.Max(p.R, Math.Max(p.G, p.B)) / 255.0;
                double w = sat * sat * v + 0.001;
                r += p.R * w; gg += p.G * w; b += p.B * w; wsum += w;
            }
        return Color.FromArgb((int)(r / wsum), (int)(gg / wsum), (int)(b / wsum));
    }

    public static readonly Color[] Placeholders =
        new[] { "#5b6ee1", "#e15b8f", "#2fb39a", "#e1a95b", "#8e5be1", "#5bb5e1", "#d1584a", "#6aa84f", "#c27ba0", "#3d85c6" }
        .Select(ColorTranslator.FromHtml).ToArray();

    public const string FontName = "Segoe UI";
    public static Font F(float size, FontStyle st = FontStyle.Regular) => new(FontName, size, st);

    [DllImport("dwmapi.dll")]
    static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int value, int size);

    /// <summary>شريط عنوان داكن في ويندوز 10/11.</summary>
    public static void DarkTitleBar(Form f)
    {
        f.HandleCreated += (_, _) =>
        {
            try
            {
                int on = 1;
                if (DwmSetWindowAttribute(f.Handle, 20, ref on, 4) != 0)
                    DwmSetWindowAttribute(f.Handle, 19, ref on, 4);
            }
            catch { }
        };
    }

    public static void StyleForm(Form f)
    {
        f.BackColor = Bg;
        f.ForeColor = Text;
        f.Font = F(10);
        f.RightToLeft = RightToLeft.Yes;
        f.AutoScaleMode = AutoScaleMode.Font;
        DarkTitleBar(f);
        try { f.Icon = Program.AppIcon; } catch { }
    }

    public static Button Btn(string text, bool accent = false, bool danger = false)
    {
        var b = new Button
        {
            Text = text,
            FlatStyle = FlatStyle.Flat,
            BackColor = accent ? Accent : Card,
            ForeColor = danger ? Danger : (accent ? Color.White : Text),
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            Padding = new Padding(10, 4, 10, 4),
            Margin = new Padding(4),
            Cursor = Cursors.Hand,
            UseVisualStyleBackColor = false,
        };
        b.FlatAppearance.BorderSize = 0;
        b.FlatAppearance.MouseOverBackColor = accent ? AccentDark : CardHover;
        b.FlatAppearance.MouseDownBackColor = accent ? AccentDark : CardSel;
        return b;
    }

    public static TextBox Box(bool ltr = false) => new()
    {
        BackColor = Card, ForeColor = Text, BorderStyle = BorderStyle.FixedSingle,
        RightToLeft = ltr ? RightToLeft.No : RightToLeft.Yes,
    };

    public static GraphicsPath Round(RectangleF r, float rad)
    {
        var p = new GraphicsPath();
        float d = rad * 2;
        p.AddArc(r.X, r.Y, d, d, 180, 90);
        p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
        p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
        p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
        p.CloseFigure();
        return p;
    }

    public static ContextMenuStrip Menu()
    {
        var m = new ContextMenuStrip
        {
            Renderer = new ToolStripProfessionalRenderer(new DarkColors()),
            BackColor = Card, ForeColor = Text, Font = F(10), RightToLeft = RightToLeft.Yes,
            ShowImageMargin = false,
        };
        return m;
    }

    class DarkColors : ProfessionalColorTable
    {
        public override Color ToolStripDropDownBackground => Card;
        public override Color MenuItemSelected => Accent;
        public override Color MenuItemSelectedGradientBegin => Accent;
        public override Color MenuItemSelectedGradientEnd => Accent;
        public override Color MenuItemBorder => Accent;
        public override Color MenuBorder => CardHover;
        public override Color SeparatorDark => CardHover;
        public override Color SeparatorLight => CardHover;
        public override Color ImageMarginGradientBegin => Card;
        public override Color ImageMarginGradientMiddle => Card;
        public override Color ImageMarginGradientEnd => Card;
    }
}

public static class Ui
{
    const MessageBoxOptions Rtl = MessageBoxOptions.RtlReading | MessageBoxOptions.RightAlign;

    public static void Info(string text, IWin32Window? owner = null) =>
        MessageBox.Show(owner, text, Program.Title, MessageBoxButtons.OK, MessageBoxIcon.Information, MessageBoxDefaultButton.Button1, Rtl);

    public static void Error(string text, IWin32Window? owner = null) =>
        MessageBox.Show(owner, text, Program.Title, MessageBoxButtons.OK, MessageBoxIcon.Error, MessageBoxDefaultButton.Button1, Rtl);

    public static bool YesNo(string text, IWin32Window? owner = null) =>
        MessageBox.Show(owner, text, Program.Title, MessageBoxButtons.YesNo, MessageBoxIcon.Question, MessageBoxDefaultButton.Button1, Rtl) == DialogResult.Yes;
}

/// <summary>تحميل الأغلفة وأيقونات الملفات مع التخزين المؤقت.</summary>
public static class Images
{
    static readonly BitmapCache Covers = new(256L * 1024 * 1024);   // حد أعلى للذاكرة بدل ما تكبر بلا نهاية
    static readonly BitmapCache Icons = new(32L * 1024 * 1024);

    public static void Forget(string? path)
    {
        if (string.IsNullOrEmpty(path)) return;
        lock (Stamps) Stamps.Remove(path);
        Covers.RemoveWhere(k => k.StartsWith(path + "|"));
    }

    // نتذكّر هل الملف موجود ووقت تعديله لثواني، بدل ما نسأل القرص عن كل صورة في كل إطار
    static readonly Dictionary<string, (long ticks, long at)> Stamps = new();

    /// <summary>وقت آخر تعديل للملف (0 = غير موجود).</summary>
    public static long Stamp(string? path)
    {
        if (string.IsNullOrWhiteSpace(path)) return 0;
        long now = Environment.TickCount64;
        lock (Stamps)
            if (Stamps.TryGetValue(path, out var st) && now - st.at < 3000) return st.ticks;
        long t;
        try { t = File.Exists(path) ? File.GetLastWriteTimeUtc(path).Ticks : 0; } catch { t = 0; }
        lock (Stamps) Stamps[path] = (t, now);
        return t;
    }

    public static bool Exists(string? path) => Stamp(path) != 0;

    /// <summary>يجهّز صور البلاطات في الخلفية قبل ما تحتاجها الواجهة (عشان ما يقطّع التنقّل).</summary>
    public static void Prefetch(IEnumerable<(string path, int w, int h)> tiles, IEnumerable<string> logos)
    {
        var t = tiles.ToList();
        var l = logos.ToList();
        Task.Run(() =>
        {
            foreach (var (path, w, h) in t) try { Tile(path, w, h); } catch { }
            foreach (var p in l) try { Cover(p, 0, 0, keepAspect: true); } catch { }
        });
    }

    public static Bitmap? Cover(string path, int w, int h, bool keepAspect = false)
    {
        var stamp = Stamp(path);
        if (stamp == 0) return null;
        var key = $"{path}|{w}|{h}|{keepAspect}|{stamp}";
        if (Covers.TryGetValue(key, out var bmp)) return bmp;
        try
        {
            using var ms = new MemoryStream(File.ReadAllBytes(path));
            using var src = Image.FromStream(ms);
            if (keepAspect)
            {
                // الشعارات أحياناً ضخمة: نصغّرها لحجم معقول بدل ما نخزّنها بحجمها الأصلي
                float k = Math.Min(1f, Math.Min(1600f / src.Width, 900f / src.Height));
                bmp = k < 1 ? new Bitmap(src, Math.Max(1, (int)(src.Width * k)), Math.Max(1, (int)(src.Height * k))) : new Bitmap(src);
                Covers[key] = bmp;
                return bmp;
            }
            float r = Math.Max((float)w / src.Width, (float)h / src.Height);
            float sw = w / r, sh = h / r;
            var srcRect = new RectangleF((src.Width - sw) / 2, (src.Height - sh) / 2, sw, sh);
            bmp = new Bitmap(w, h);
            using var g = Graphics.FromImage(bmp);
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            g.DrawImage(src, new RectangleF(0, 0, w, h), srcRect, GraphicsUnit.Pixel);
        }
        catch { bmp = null; }
        Covers[key] = bmp;
        return bmp;
    }

    /// <summary>
    /// صورة بحجم البلاطة: إذا كانت نسبة الصورة قريبة نقصّها لتملأ، وإذا كانت عريضة
    /// (مثل header) نعرضها كاملة فوق نسخة مموّهة منها بدل ما تنقص.
    /// </summary>
    public static Bitmap? Tile(string path, int w, int h)
    {
        if (w < 2 || h < 2) return null;
        var stamp = Stamp(path);
        if (stamp == 0) return null;
        var key = $"{path}|tile|{w}|{h}|{stamp}";
        if (Covers.TryGetValue(key, out var bmp)) return bmp;
        try
        {
            using var ms = new MemoryStream(File.ReadAllBytes(path));
            using var src = Image.FromStream(ms);
            float srcA = (float)src.Width / src.Height, dstA = (float)w / h;
            bmp = new Bitmap(w, h);
            using var g = Graphics.FromImage(bmp);
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            if (Math.Abs(srcA - dstA) / dstA < 0.28f)
            {
                Fill(g, src, new Rectangle(0, 0, w, h));
            }
            else
            {
                // خلفية مموّهة + الصورة كاملة في الوسط
                int sw = Math.Max(4, w / 14), sh = Math.Max(4, h / 14);
                using (var small = new Bitmap(sw, sh))
                {
                    using (var gs = Graphics.FromImage(small)) { gs.InterpolationMode = InterpolationMode.HighQualityBilinear; Fill(gs, src, new Rectangle(0, 0, sw, sh)); }
                    g.InterpolationMode = InterpolationMode.HighQualityBilinear;
                    g.DrawImage(small, new Rectangle(-w / 10, -h / 10, w + w / 5, h + h / 5));
                }
                using (var dim = new SolidBrush(Color.FromArgb(70, 0, 0, 0))) g.FillRectangle(dim, 0, 0, w, h);
                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                float k = Math.Min((float)w / src.Width, (float)h / src.Height);
                int fw = (int)(src.Width * k), fh = (int)(src.Height * k);
                g.DrawImage(src, new Rectangle((w - fw) / 2, (h - fh) / 2, fw, fh));
            }
        }
        catch { bmp = null; }
        Covers[key] = bmp;
        return bmp;
    }

    static void Fill(Graphics g, Image src, Rectangle r)
    {
        float k = Math.Max((float)r.Width / src.Width, (float)r.Height / src.Height);
        float sw = r.Width / k, sh = r.Height / k;
        g.DrawImage(src, r, new RectangleF((src.Width - sw) / 2, (src.Height - sh) / 2, sw, sh), GraphicsUnit.Pixel);
    }

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    static extern uint PrivateExtractIcons(string file, int index, int cx, int cy, IntPtr[] icons, int[] ids, uint n, uint flags);
    [DllImport("user32.dll")]
    static extern bool DestroyIcon(IntPtr h);

    public static Bitmap? FileIcon(string path, int size)
    {
        if (string.IsNullOrWhiteSpace(path)) return null;
        path = path.Trim('"');
        var key = $"{path}|{size}";
        if (Icons.TryGetValue(key, out var bmp)) return bmp;
        bmp = null;
        try
        {
            if (File.Exists(path))
            {
                var h = new IntPtr[1];
                var ids = new int[1];
                if (path.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) &&
                    PrivateExtractIcons(path, 0, size, size, h, ids, 1, 0) > 0 && h[0] != IntPtr.Zero)
                {
                    using var ic = Icon.FromHandle(h[0]);
                    bmp = ic.ToBitmap();
                    DestroyIcon(h[0]);
                }
                else if (!path.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
                {
                    // ملف exe بدون أيقونة خاصة فيه يعطي أيقونة ويندوز العامة، فما نستخدمها
                    using var ic = Icon.ExtractAssociatedIcon(path);
                    if (ic != null) { using var big = new Icon(ic, size, size); bmp = big.ToBitmap(); }
                }
            }
        }
        catch { bmp = null; }
        if (bmp != null && IsGeneric(bmp)) { bmp.Dispose(); bmp = null; }   // أيقونة ويندوز العامة = ما فيه أيقونة
        Icons[key] = bmp;
        return bmp;
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    struct SHSTOCKICONINFO
    {
        public uint cbSize; public IntPtr hIcon; public int iSysIconIndex; public int iIcon;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)] public string szPath;
    }
    [DllImport("shell32.dll")] static extern int SHGetStockIconInfo(uint siid, uint flags, ref SHSTOCKICONINFO info);

    static Bitmap? generic;
    static bool genericTried;

    /// <summary>هل الأيقونة هي أيقونة البرامج العامة في ويندوز (نافذة زرقاء)؟</summary>
    static bool IsGeneric(Bitmap bmp)
    {
        try
        {
            if (!genericTried)
            {
                genericTried = true;
                var info = new SHSTOCKICONINFO { cbSize = (uint)Marshal.SizeOf<SHSTOCKICONINFO>() };
                if (SHGetStockIconInfo(2 /* SIID_APPLICATION */, 0x100 /* SHGSI_ICON */, ref info) == 0 && info.hIcon != IntPtr.Zero)
                {
                    using (var ic = Icon.FromHandle(info.hIcon)) using (var tb = ic.ToBitmap()) generic = Small(tb);
                    DestroyIcon(info.hIcon);
                }
            }
            if (generic == null) return false;
            using var a = Small(bmp);
            long diff = 0;
            for (int y = 0; y < 24; y++)
                for (int x = 0; x < 24; x++)
                {
                    Color p = a.GetPixel(x, y), q = generic.GetPixel(x, y);
                    diff += Math.Abs(p.R - q.R) + Math.Abs(p.G - q.G) + Math.Abs(p.B - q.B) + Math.Abs(p.A - q.A);
                }
            return diff / (24 * 24) < 24;   // متطابقة تقريباً
        }
        catch { return false; }
    }

    static Bitmap Small(Image src)
    {
        var b = new Bitmap(24, 24);
        using var g = Graphics.FromImage(b);
        g.InterpolationMode = InterpolationMode.HighQualityBilinear;
        g.DrawImage(src, 0, 0, 24, 24);
        return b;
    }
}

/// <summary>
/// تخزين مؤقت للصور بحد أعلى للذاكرة: إذا امتلأ يحذف الأقدم استخداماً ويحرّر ذاكرته.
/// (قبل كانت الصور تتراكم مع كل تغيير لحجم النافذة لين تخلص ذاكرة الجهاز.)
/// </summary>
class BitmapCache
{
    readonly long budget;
    long bytes;
    readonly Dictionary<string, (Bitmap? bmp, long used)> map = new();
    readonly List<(Bitmap bmp, long at)> retired = new();

    public BitmapCache(long budget) => this.budget = budget;

    static long Size(Bitmap? b)
    {
        try { return b == null ? 0 : (long)b.Width * b.Height * 4; } catch { return 0; }
    }

    readonly object gate = new();

    public bool TryGetValue(string key, out Bitmap? bmp)
    {
        lock (gate) return TryGet(key, out bmp);
    }

    bool TryGet(string key, out Bitmap? bmp)
    {
        if (map.TryGetValue(key, out var e))
        {
            map[key] = (e.bmp, Environment.TickCount64);
            bmp = e.bmp;
            return true;
        }
        bmp = null;
        return false;
    }

    public Bitmap? this[string key]
    {
        set
        {
            lock (gate)
            {
                if (map.Remove(key, out var old)) Retire(old.bmp);
                map[key] = (value, Environment.TickCount64);
                bytes += Size(value);
                Trim();
            }
        }
    }

    public void RemoveWhere(Func<string, bool> match)
    {
        lock (gate)
            foreach (var k in map.Keys.Where(match).ToList())
                if (map.Remove(k, out var e)) Retire(e.bmp);
    }

    void Retire(Bitmap? b)
    {
        if (b == null) return;
        bytes -= Size(b);
        retired.Add((b, Environment.TickCount64));
    }

    void Trim()
    {
        long now = Environment.TickCount64;
        if (bytes > budget)
        {
            // نحذف الأقدم استخداماً، وما نلمس اللي انرسم في آخر ثانيتين
            foreach (var (k, e) in map.Where(x => now - x.Value.used > 2000).OrderBy(x => x.Value.used).ToList())
            {
                if (bytes <= budget * 3 / 4) break;
                map.Remove(k);
                Retire(e.bmp);
            }
        }
        // تحرير الذاكرة فعلياً بعد مهلة قصيرة، عشان ما نحرر صورة قاعدة تنرسم الحين
        for (int i = retired.Count - 1; i >= 0; i--)
            if (now - retired[i].at > 5000) { try { retired[i].bmp.Dispose(); } catch { } retired.RemoveAt(i); }
    }
}
