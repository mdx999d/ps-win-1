using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;

namespace GameLauncher;

/// <summary>
/// حساب ساعات اللعب:
/// 1) يقرأ ساعاتك الحقيقية المسجّلة في Steam.
/// 2) يراقب العمليات الشغّالة كل بضع ثوانٍ: أي برنامج يعمل من داخل مجلد لعبة
///    يُحسب وقت لعب لها — مهما كان اللانشر اللي شغّلها (حتى لو شغّلتها من برّا البرنامج).
/// </summary>
public class PlayTracker
{
    readonly MainForm app;
    readonly System.Windows.Forms.Timer timer = new() { Interval = 5000 };
    readonly Dictionary<string, DateTime> active = new();
    DateTime lastTick = DateTime.Now, lastSave = DateTime.Now;
    bool busy;

    public event Action? Changed;
    public event Action<string>? Stopped;
    public int ActiveCount => active.Count;

    public PlayTracker(MainForm app)
    {
        this.app = app;
        timer.Tick += async (_, _) => await Tick();
        timer.Start();
    }

    public bool IsRunning(string id) => active.ContainsKey(id);
    public void Kick() { timer.Stop(); timer.Interval = 3000; timer.Start(); }
    public void Stop() { timer.Stop(); timer.Dispose(); }

    static readonly string[] BadRoots =
    {
        Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),
        Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86),
        Environment.GetFolderPath(Environment.SpecialFolder.Windows),
        Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
        Environment.GetFolderPath(Environment.SpecialFolder.Desktop),
    };

    public static string? GameDir(Game g)
    {
        string? dir = null;
        if (Directory.Exists(g.WorkDir)) dir = g.WorkDir;
        else if (Util.IsExe(g.Target) && g.Source != "riot") dir = Path.GetDirectoryName(g.Target.Trim('"'));
        if (string.IsNullOrEmpty(dir)) return null;
        dir = dir.TrimEnd('\\', '/');
        if (dir.Length <= 3) return null;                              // C:\
        if (BadRoots.Any(r => r != "" && string.Equals(r.TrimEnd('\\'), dir, StringComparison.OrdinalIgnoreCase))) return null;
        if (dir.Count(c => c == '\\') < 1) return null;
        return dir + "\\";
    }

    async Task Tick()
    {
        timer.Interval = 5000;
        if (busy) return;
        if (!app.Lib.On(Opt.TrackTime)) { if (active.Count > 0) { active.Clear(); Changed?.Invoke(); } lastTick = DateTime.Now; return; }
        busy = true;
        try
        {
            // فحص المجلدات والعمليات كله في الخلفية عشان ما يقطّع الواجهة كل 5 ثواني
            var games = app.Lib.Games.Select(g => (g.Id, g.WorkDir, g.Target, g.Source)).ToList();
            var running = await Task.Run(() =>
            {
                var paths = RunningPaths();
                var set = new HashSet<string>();
                foreach (var (id, workDir, target, source) in games)
                {
                    var dir = GameDir(new Game { WorkDir = workDir, Target = target, Source = source });
                    if (dir != null && paths.Any(p => p.StartsWith(dir, StringComparison.OrdinalIgnoreCase))) set.Add(id);
                }
                return set;
            });
            if (app.IsDisposed) return;
            var now = DateTime.Now;
            double delta = Math.Min(15, (now - lastTick).TotalSeconds);
            lastTick = now;

            bool changed = false;
            foreach (var id in running)
            {
                var g = app.Lib.Get(id);
                if (g == null) continue;
                if (!active.ContainsKey(id))
                {
                    active[id] = now;
                    g.LastPlayed = Util.Now;
                    g.Sessions++;
                    changed = true;
                }
                else g.AddPlay(delta);
            }
            var stopped = active.Keys.Where(k => !running.Contains(k)).ToList();
            foreach (var id in stopped)
            {
                active.Remove(id);
                changed = true;
                app.Lib.Save();
            }
            if (changed) Changed?.Invoke();
            foreach (var id in stopped) Stopped?.Invoke(id);
            if ((now - lastSave).TotalSeconds > 60 && active.Count > 0) { app.Lib.Save(); lastSave = now; }
        }
        catch (Exception e) { Log.Error("حساب وقت اللعب", e); }
        finally { busy = false; }
    }

    // --------------------------------------------------------------- process paths
    [DllImport("kernel32.dll")] static extern IntPtr OpenProcess(uint access, bool inherit, int pid);
    [DllImport("kernel32.dll")] static extern bool CloseHandle(IntPtr h);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
    static extern bool QueryFullProcessImageName(IntPtr h, int flags, StringBuilder name, ref int size);

    static List<string> RunningPaths()
    {
        var list = new List<string>();
        int self = Environment.ProcessId;
        foreach (var p in Process.GetProcesses())
        {
            try
            {
                if (p.Id == self || p.Id <= 4) continue;
                var h = OpenProcess(0x1000, false, p.Id); // PROCESS_QUERY_LIMITED_INFORMATION
                if (h == IntPtr.Zero) continue;
                try
                {
                    var sb = new StringBuilder(1024);
                    int size = sb.Capacity;
                    if (QueryFullProcessImageName(h, 0, sb, ref size)) list.Add(sb.ToString());
                }
                finally { CloseHandle(h); }
            }
            catch { }
            finally { p.Dispose(); }
        }
        return list;
    }

    // --------------------------------------------------------------- Steam hours
    /// <summary>appid → (دقائق اللعب، آخر تشغيل) من ملفات Steam المحلية لكل الحسابات.</summary>
    public static Dictionary<string, (long minutes, long last)> SteamPlaytimes()
    {
        var res = new Dictionary<string, (long, long)>();
        var steam = Detect.FindSteam();
        if (steam == null) return res;
        var userdata = Path.Combine(steam, "userdata");
        if (!Directory.Exists(userdata)) return res;
        foreach (var u in Directory.GetDirectories(userdata))
        {
            var f = Path.Combine(u, "config", "localconfig.vdf");
            if (!File.Exists(f)) continue;
            try
            {
                var root = Vdf.Parse(File.ReadAllText(f));
                var apps = Vdf.Path(root, "UserLocalConfigStore", "Software", "Valve", "Steam", "apps");
                if (apps == null) continue;
                foreach (var (appid, v) in apps)
                {
                    if (v is not Dictionary<string, object> d) continue;
                    long.TryParse(Vdf.Str(d, "Playtime"), out var min);
                    long.TryParse(Vdf.Str(d, "LastPlayed"), out var last);
                    if (res.TryGetValue(appid, out var old)) res[appid] = (Math.Max(old.Item1, min), Math.Max(old.Item2, last));
                    else res[appid] = (min, last);
                }
            }
            catch { }
        }
        return res;
    }
}

/// <summary>قارئ بسيط لملفات Valve KeyValues (.vdf).</summary>
public static class Vdf
{
    public static Dictionary<string, object> Parse(string text)
    {
        int i = 0;
        return ParseObj(text, ref i);
    }

    static Dictionary<string, object> ParseObj(string t, ref int i)
    {
        var d = new Dictionary<string, object>(StringComparer.OrdinalIgnoreCase);
        string? key = null;
        while (i < t.Length)
        {
            char c = t[i];
            if (c == '"')
            {
                var s = ReadStr(t, ref i);
                if (key == null) key = s;
                else { d[key] = s; key = null; }
            }
            else if (c == '{')
            {
                i++;
                var o = ParseObj(t, ref i);
                if (key != null) { d[key] = o; key = null; }
            }
            else if (c == '}') { i++; return d; }
            else if (c == '/' && i + 1 < t.Length && t[i + 1] == '/') { while (i < t.Length && t[i] != '\n') i++; }
            else i++;
        }
        return d;
    }

    static string ReadStr(string t, ref int i)
    {
        var sb = new StringBuilder();
        i++;
        while (i < t.Length && t[i] != '"')
        {
            if (t[i] == '\\' && i + 1 < t.Length) { sb.Append(t[i + 1]); i += 2; continue; }
            sb.Append(t[i++]);
        }
        i++;
        return sb.ToString();
    }

    public static Dictionary<string, object>? Path(Dictionary<string, object> d, params string[] keys)
    {
        object cur = d;
        foreach (var k in keys)
        {
            if (cur is Dictionary<string, object> m && m.TryGetValue(k, out var n)) cur = n;
            else return null;
        }
        return cur as Dictionary<string, object>;
    }

    public static string Str(Dictionary<string, object> d, string k) => d.TryGetValue(k, out var v) ? v as string ?? "" : "";
}
