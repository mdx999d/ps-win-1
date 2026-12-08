using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.Win32;

namespace GameLauncher;

/// <summary>اكتشاف الألعاب: Steam و Epic وفحص المجلدات.</summary>
public static partial class Detect
{
    static readonly string[] SkipExeWords =
    {
        "unins", "setup", "install", "crash", "redist", "vcredist", "vc_redist", "dxsetup",
        "dotnet", "ue4prereq", "ueprereq", "prereq", "report", "helper", "updater", "update",
        "cef", "easyanticheat", "battleye", "be_service", "launcherpatcher", "dxwebsetup",
        "physx", "oalinst", "touchup", "cleanup", "notification", "webhelper", "quicksfv",
        "unitycrashhandler", "vc_", "directx", "uninstall", "config", "benchmark",
    };
    static readonly string[] SkipDirWords =
        { "redist", "_commonredist", "directx", "support", "prereq", "installer", "__installer", "vcredist" };

    static readonly HashSet<string> SteamSkipIds = new() { "228980", "1070560", "1391110", "1628350", "1493710", "1826330" };
    static readonly string[] SteamSkipWords =
        { "redistributable", "proton", "steam linux runtime", "steamworks common", "steamvr" };

    // ------------------------------------------------------------ Steam
    public static string? FindSteam()
    {
        var c = new List<string?>();
        try { c.Add(Registry.GetValue(@"HKEY_CURRENT_USER\Software\Valve\Steam", "SteamPath", null) as string); } catch { }
        try { c.Add(Registry.GetValue(@"HKEY_LOCAL_MACHINE\SOFTWARE\WOW6432Node\Valve\Steam", "InstallPath", null) as string); } catch { }
        try { c.Add(Registry.GetValue(@"HKEY_LOCAL_MACHINE\SOFTWARE\Valve\Steam", "InstallPath", null) as string); } catch { }
        c.Add(@"C:\Program Files (x86)\Steam");
        c.Add(@"C:\Program Files\Steam");
        foreach (var p in c)
        {
            if (string.IsNullOrWhiteSpace(p)) continue;
            var full = Path.GetFullPath(p.Replace('/', '\\'));
            if (Directory.Exists(Path.Combine(full, "steamapps"))) return full;
        }
        return null;
    }

    public static List<Game> Steam()
    {
        var result = new List<Game>();
        var steam = FindSteam();
        if (steam == null) return result;

        var libs = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { steam };
        try
        {
            var vdf = File.ReadAllText(Path.Combine(steam, "steamapps", "libraryfolders.vdf"));
            foreach (Match m in Regex.Matches(vdf, "\"path\"\\s+\"(.+?)\""))
                libs.Add(m.Groups[1].Value.Replace(@"\\", @"\"));
        }
        catch { }

        var seen = new HashSet<string>();
        var cache = Path.Combine(steam, "appcache", "librarycache");
        foreach (var lib in libs)
        {
            var apps = Path.Combine(lib, "steamapps");
            if (!Directory.Exists(apps)) continue;
            IEnumerable<string> files;
            try { files = Directory.GetFiles(apps, "appmanifest_*.acf"); } catch { continue; }
            foreach (var acf in files)
            {
                string t;
                try { t = File.ReadAllText(acf); } catch { continue; }
                var id = Regex.Match(t, "\"appid\"\\s+\"(\\d+)\"").Groups[1].Value;
                var name = Regex.Match(t, "\"name\"\\s+\"(.+?)\"").Groups[1].Value;
                var dir = Regex.Match(t, "\"installdir\"\\s+\"(.+?)\"").Groups[1].Value;
                if (id == "" || name == "" || SteamSkipIds.Contains(id) || !seen.Add(id)) continue;
                if (SteamSkipWords.Any(w => name.ToLowerInvariant().Contains(w))) continue;

                var cover = LocalArt(cache, id, "library_600x900", "header");
                var hero = LocalArt(cache, id, "library_hero");
                var logo = LocalArt(cache, id, "logo");

                var work = dir == "" ? "" : Path.Combine(apps, "common", dir);
                result.Add(new Game
                {
                    Name = name, Target = $"steam://rungameid/{id}", Source = "steam", Category = "Steam",
                    Cover = cover, Hero = hero, Logo = logo, SteamAppId = id, WorkDir = work,
                    IconPath = cover == "" && Directory.Exists(work) ? BestExe(work, 3) ?? "" : "",
                });
            }
        }
        return result;
    }

    /// <summary>صور Steam المحفوظة على الجهاز (التنسيق القديم والجديد).</summary>
    static string LocalArt(string cache, string id, params string[] names)
    {
        foreach (var n in names)
        {
            foreach (var ext in new[] { ".jpg", ".png" })
            {
                var old = Path.Combine(cache, $"{id}_{n}{ext}");
                if (File.Exists(old)) return old;
            }
            var dir = Path.Combine(cache, id);
            if (!Directory.Exists(dir)) continue;
            try
            {
                var f = Directory.EnumerateFiles(dir, n + "*.*", SearchOption.AllDirectories)
                    .Where(x => x.EndsWith(".jpg", StringComparison.OrdinalIgnoreCase) || x.EndsWith(".png", StringComparison.OrdinalIgnoreCase))
                    .OrderByDescending(x => new FileInfo(x).Length).FirstOrDefault();
                if (f != null) return f;
            }
            catch { }
        }
        return "";
    }

    // ------------------------------------------------------------ Epic
    public static List<Game> Epic()
    {
        var result = new List<Game>();
        var dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData),
                               "Epic", "EpicGamesLauncher", "Data", "Manifests");
        if (!Directory.Exists(dir)) return result;
        foreach (var item in Directory.GetFiles(dir, "*.item"))
        {
            try
            {
                using var doc = JsonDocument.Parse(File.ReadAllText(item));
                var r = doc.RootElement;
                string S(string k) => r.TryGetProperty(k, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() ?? "" : "";
                if (r.TryGetProperty("bIsIncompleteInstall", out var inc) && inc.ValueKind == JsonValueKind.True) continue;
                if (r.TryGetProperty("AppCategories", out var cats) && cats.ValueKind == JsonValueKind.Array)
                {
                    var list = cats.EnumerateArray().Select(c => (c.GetString() ?? "").ToLowerInvariant()).ToList();
                    if (list.Count > 0 && !list.Contains("games")) continue;
                }
                var app = S("AppName");
                if (app == "") continue;
                string ns = S("CatalogNamespace"), cid = S("CatalogItemId");
                var url = ns != "" && cid != ""
                    ? $"com.epicgames.launcher://apps/{ns}%3A{cid}%3A{app}?action=launch&silent=true"
                    : $"com.epicgames.launcher://apps/{app}?action=launch&silent=true";
                var install = S("InstallLocation");
                var exe = S("LaunchExecutable");
                result.Add(new Game
                {
                    Name = S("DisplayName") is { Length: > 0 } dn ? dn : app,
                    Target = url, Source = "epic", Category = "Epic", WorkDir = install,
                    IconPath = install != "" && exe != "" ? Path.Combine(install, exe) : "",
                });
            }
            catch { }
        }
        return result;
    }

    // ------------------------------------------------------------ Folder scan
    static bool ExeOk(string file)
    {
        var n = Path.GetFileName(file).ToLowerInvariant();
        return !SkipExeWords.Any(n.Contains);
    }

    public static string? BestExe(string folder, int maxDepth = 4)
    {
        string? best = null;
        long bestScore = -1;
        var key = Regex.Replace(Path.GetFileName(folder).ToLowerInvariant(), @"[^a-z0-9]", "");
        if (key.Length > 5) key = key[..5];

        void Walk(string dir, int depth)
        {
            string[] files;
            try { files = Directory.GetFiles(dir, "*.exe"); } catch { return; }
            foreach (var f in files)
            {
                if (!ExeOk(f)) continue;
                long size;
                try { size = new FileInfo(f).Length; } catch { continue; }
                var fn = Regex.Replace(Path.GetFileNameWithoutExtension(f).ToLowerInvariant(), @"[^a-z0-9]", "");
                if (key.Length > 0 && fn.Contains(key)) size *= 3;      // يشبه اسم المجلد
                size = (long)(size / (1 + depth * 0.3));                 // الأقرب للجذر أفضل
                if (size > bestScore) { bestScore = size; best = f; }
            }
            if (depth + 1 >= maxDepth) return;
            string[] dirs;
            try { dirs = Directory.GetDirectories(dir); } catch { return; }
            foreach (var d in dirs)
            {
                var dn = Path.GetFileName(d).ToLowerInvariant();
                if (SkipDirWords.Any(dn.Contains)) continue;
                Walk(d, depth + 1);
            }
        }

        Walk(folder, 0);
        return best;
    }

    public static List<Game> ScanFolder(string root)
    {
        var result = new List<Game>();
        string[] subdirs;
        try { subdirs = Directory.GetDirectories(root); } catch { return result; }

        List<string> direct;
        try { direct = Directory.GetFiles(root, "*.exe").Where(ExeOk).ToList(); } catch { direct = new(); }
        if (direct.Count > 0 && subdirs.Length < 6)
        {
            // المجلد نفسه لعبة واحدة
            var exe = BestExe(root, 2);
            if (exe != null)
            {
                result.Add(new Game { Name = Util.CleanName(Path.GetFileName(root)), Target = exe, Source = "scan" });
                return result;
            }
        }

        foreach (var d in subdirs.OrderBy(x => x, StringComparer.CurrentCultureIgnoreCase))
        {
            var dn = Path.GetFileName(d);
            if (dn.StartsWith("$") || dn.StartsWith(".")) continue;
            var exe = BestExe(d);
            if (exe != null)
                result.Add(new Game { Name = Util.CleanName(dn), Target = exe, Source = "scan" });
        }
        return result;
    }
}
