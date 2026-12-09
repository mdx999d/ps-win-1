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
        Theme = "theme", Anim = "anim", Sounds = "sounds", Music = "music", MusicFile = "music_file", GuideButton = "guide_button",
        HideMissing = "hide_missing", SgdbKey = "sgdb_key", AutoUpdate = "auto_update", LastUpdateCheck = "last_update_check";

    static readonly Dictionary<string, bool> Defaults = new()
    {
        [AutoStart] = true, [StartMin] = false, [Fullscreen] = true, [Tray] = false, [MinOnPlay] = true,
        [RestoreAfter] = true, [AutoScan] = true, [TrackTime] = true, [SteamHours] = true, [AutoArt] = true, [Pad] = true, [Anim] = true, [Sounds] = true, [Music] = false, [GuideButton] = true, [HideMissing] = true, [AutoUpdate] = true,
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

