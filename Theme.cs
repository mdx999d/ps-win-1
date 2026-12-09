using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;

namespace GameLauncher;

public static class Theme
{
    public static readonly Color Bg = ColorTranslator.FromHtml("#15171c");
    public static readonly Color Side = ColorTranslator.FromHtml("#1c1f26");
    public static readonly Color Card = ColorTranslator.FromHtml("#242832");
    public static readonly Color CardHover = ColorTranslator.FromHtml("#2e3340");
    public static readonly Color CardSel = ColorTranslator.FromHtml("#33415e");
    public static readonly Color Text = ColorTranslator.FromHtml("#e8eaf0");
    public static readonly Color Muted = ColorTranslator.FromHtml("#8a90a0");
    public static readonly Color Accent = ColorTranslator.FromHtml("#4f8cff");
    public static readonly Color AccentDark = ColorTranslator.FromHtml("#3a6fd8");
    public static readonly Color Danger = ColorTranslator.FromHtml("#e05555");
    public static readonly Color Gold = ColorTranslator.FromHtml("#f5c542");
    public static readonly Color Green = ColorTranslator.FromHtml("#2fb36a");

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
        Covers.RemoveWhere(k => k.StartsWith(path + "|"));
    }

    public static Bitmap? Cover(string path, int w, int h, bool keepAspect = false)
    {
        if (string.IsNullOrWhiteSpace(path) || !File.Exists(path)) return null;
        var key = $"{path}|{w}|{h}|{keepAspect}|{File.GetLastWriteTimeUtc(path).Ticks}";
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
        if (string.IsNullOrWhiteSpace(path) || !File.Exists(path) || w < 2 || h < 2) return null;
        var key = $"{path}|tile|{w}|{h}|{File.GetLastWriteTimeUtc(path).Ticks}";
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
                else
                {
                    using var ic = Icon.ExtractAssociatedIcon(path);
                    if (ic != null) { using var big = new Icon(ic, size, size); bmp = big.ToBitmap(); }
                }
            }
        }
        catch { bmp = null; }
        Icons[key] = bmp;
        return bmp;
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

    public bool TryGetValue(string key, out Bitmap? bmp)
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
            if (map.Remove(key, out var old)) Retire(old.bmp);
            map[key] = (value, Environment.TickCount64);
            bytes += Size(value);
            Trim();
        }
    }

    public void RemoveWhere(Func<string, bool> match)
    {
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
