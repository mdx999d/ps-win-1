using System.Diagnostics;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using Microsoft.Win32;

namespace GameLauncher;

/// <summary>باقي اللانشرات: GOG, Ubisoft, EA, Battle.net, Riot, Rockstar, Amazon, Xbox.</summary>
public static partial class Detect
{
    public static readonly Dictionary<string, string> SourceNames = new()
    {
        ["steam"] = "Steam", ["epic"] = "Epic Games", ["gog"] = "GOG", ["ubisoft"] = "Ubisoft",
        ["ea"] = "EA", ["battlenet"] = "Battle.net", ["riot"] = "Riot", ["rockstar"] = "Rockstar",
        ["amazon"] = "Amazon", ["xbox"] = "Xbox", ["scan"] = "", ["manual"] = "",
    };

    public static string SourceName(string s) => SourceNames.TryGetValue(s ?? "", out var n) ? n : "";

    /// <summary>يبحث في كل اللانشرات ويرجع الألعاب المثبتة.</summary>
    public static List<Game> All(Action<string>? progress = null)
    {
        var all = new List<Game>();
        var steps = new (string name, Func<List<Game>> fn)[]
        {
            ("Steam", Steam), ("Epic Games", Epic), ("GOG", Gog), ("Ubisoft / EA / Battle.net / Riot / Rockstar / Amazon", FromUninstall),
            ("Xbox / Game Pass", Xbox),
        };
        foreach (var (name, fn) in steps)
        {
            progress?.Invoke(name);
            try { all.AddRange(fn()); } catch (Exception e) { Debug.WriteLine(name + ": " + e); }
        }
        // إزالة المكرر
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        return all.Where(g => seen.Add(g.Target + "|" + g.Args)).ToList();
    }

    // ------------------------------------------------------------ GOG
    public static List<Game> Gog()
    {
        var res = new List<Game>();
        foreach (var view in new[] { RegistryView.Registry32, RegistryView.Registry64 })
        {
            using var bk = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, view);
            using var games = bk.OpenSubKey(@"SOFTWARE\GOG.com\Games");
            if (games == null) continue;
            foreach (var id in games.GetSubKeyNames())
            {
                using var k = games.OpenSubKey(id);
                if (k == null) continue;
                var name = k.GetValue("gameName") as string ?? k.GetValue("GAMENAME") as string ?? "";
                var exe = k.GetValue("exe") as string ?? k.GetValue("EXE") as string ?? "";
                var wd = k.GetValue("workingDir") as string ?? k.GetValue("path") as string ?? "";
                var args = k.GetValue("launchParam") as string ?? "";
                var dependsOn = k.GetValue("dependsOn") as string ?? "";
                if (name == "" || exe == "" || dependsOn != "") continue; // تجاهل الإضافات DLC
                res.Add(new Game { Name = name, Target = exe, Args = args, WorkDir = wd, Source = "gog", Category = "GOG", IconPath = exe });
            }
        }
        return res;
    }

    // ------------------------------------------------------------ Uninstall registry (عدة لانشرات)
    record Unin(string Key, string Name, string Publisher, string Location, string Uninstall, string Icon);

    static List<Unin> UninstallEntries()
    {
        var list = new List<Unin>();
        var roots = new[]
        {
            (RegistryHive.LocalMachine, RegistryView.Registry64), (RegistryHive.LocalMachine, RegistryView.Registry32),
            (RegistryHive.CurrentUser, RegistryView.Registry64),
        };
        foreach (var (hive, view) in roots)
        {
            try
            {
                using var bk = RegistryKey.OpenBaseKey(hive, view);
                using var un = bk.OpenSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall");
                if (un == null) continue;
                foreach (var n in un.GetSubKeyNames())
                {
                    try
                    {
                        using var k = un.OpenSubKey(n);
                        if (k == null) continue;
                        string V(string v) => (k.GetValue(v) as string ?? "").Trim();
                        var name = V("DisplayName");
                        if (name == "") continue;
                        list.Add(new Unin(n, name, V("Publisher"), V("InstallLocation").Trim('"'), V("UninstallString"), V("DisplayIcon")));
                    }
                    catch { }
                }
            }
            catch { }
        }
        return list;
    }

    static string FolderOf(Unin u)
    {
        if (u.Location != "" && Directory.Exists(u.Location)) return u.Location;
        var icon = Regex.Replace(u.Icon, @",\s*-?\d+$", "").Trim('"');
        if (icon != "" && File.Exists(icon)) return Path.GetDirectoryName(icon) ?? "";
        return "";
    }

    static string IconOf(Unin u)
    {
        var icon = Regex.Replace(u.Icon, @",\s*-?\d+$", "").Trim('"');
        return icon.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) && File.Exists(icon) &&
               !icon.Contains("unins", StringComparison.OrdinalIgnoreCase) ? icon : "";
    }

    static Game? ExeGame(Unin u, string source, string cat)
    {
        var dir = FolderOf(u);
        if (dir == "") return null;
        var exe = IconOf(u);
        if (exe == "" || !exe.StartsWith(dir, StringComparison.OrdinalIgnoreCase)) exe = BestExe(dir, 3) ?? "";
        if (exe == "") return null;
        return new Game { Name = u.Name, Target = exe, WorkDir = dir, Source = source, Category = cat, IconPath = exe };
    }

    public static List<Game> FromUninstall()
    {
        var res = new List<Game>();
        foreach (var u in UninstallEntries())
        {
            var pub = u.Publisher.ToLowerInvariant();
            var nm = u.Name.ToLowerInvariant();

            // Riot: RiotClientServices.exe --uninstall-product=valorant --uninstall-patchline=live
            var riot = Regex.Match(u.Uninstall, "\"?([^\"]*RiotClientServices\\.exe)\"?.*--uninstall-product=(\\S+).*--uninstall-patchline=(\\S+)", RegexOptions.IgnoreCase);
            if (riot.Success)
            {
                var product = riot.Groups[2].Value.Trim('"');
                if (product.Equals("riot_client", StringComparison.OrdinalIgnoreCase)) continue;
                var dir = FolderOf(u);
                res.Add(new Game
                {
                    Name = u.Name, Target = riot.Groups[1].Value,
                    Args = $"--launch-product={product} --launch-patchline={riot.Groups[3].Value.Trim('"')}",
                    Source = "riot", Category = "Riot", WorkDir = dir, IconPath = IconOf(u),
                });
                continue;
            }

            // Amazon Games: "Amazon Game Remover.exe" -m Game -p <id>
            var amz = Regex.Match(u.Uninstall, @"Amazon Game Remover\.exe.*-p\s+([\w\-\.]+)", RegexOptions.IgnoreCase);
            if (amz.Success)
            {
                res.Add(new Game
                {
                    Name = u.Name, Target = $"amazon-games://play/{amz.Groups[1].Value}", Source = "amazon",
                    Category = "Amazon", WorkDir = FolderOf(u), IconPath = IconOf(u),
                });
                continue;
            }

            // Ubisoft: مفتاح "Uplay Install 123"
            var ubi = Regex.Match(u.Key, @"^Uplay Install (\d+)$", RegexOptions.IgnoreCase);
            if (ubi.Success)
            {
                res.Add(new Game
                {
                    Name = u.Name, Target = $"uplay://launch/{ubi.Groups[1].Value}/0", Source = "ubisoft",
                    Category = "Ubisoft", WorkDir = FolderOf(u), IconPath = IconOf(u),
                });
                continue;
            }

            Game? g = null;
            if (pub.Contains("electronic arts") && !nm.Contains("ea app") && !nm.Contains("origin") && !nm.Contains("ea desktop"))
                g = ExeGame(u, "ea", "EA");
            else if (pub.Contains("blizzard") && !nm.StartsWith("battle.net"))
                g = ExeGame(u, "battlenet", "Battle.net");
            else if (pub.Contains("rockstar games") && !nm.Contains("launcher") && !nm.Contains("social club"))
                g = ExeGame(u, "rockstar", "Rockstar");
            if (g != null) res.Add(g);
        }
        return res;
    }

    // ------------------------------------------------------------ Xbox / Game Pass / Microsoft Store
    public static List<Game> Xbox()
    {
        var res = new List<Game>();
        var configs = new List<string>();
        foreach (var d in DriveInfo.GetDrives())
        {
            try
            {
                if (!d.IsReady || d.DriveType != DriveType.Fixed) continue;
                foreach (var root in new[] { Path.Combine(d.RootDirectory.FullName, "XboxGames"),
                                             Path.Combine(d.RootDirectory.FullName, "Program Files", "ModifiableWindowsApps") })
                {
                    if (!Directory.Exists(root)) continue;
                    foreach (var gdir in Directory.GetDirectories(root))
                    {
                        foreach (var c in new[] { Path.Combine(gdir, "Content", "MicrosoftGame.config"), Path.Combine(gdir, "MicrosoftGame.config") })
                            if (File.Exists(c)) { configs.Add(c); break; }
                    }
                }
            }
            catch { }
        }
        if (configs.Count == 0) return res;

        var startApps = GetStartApps();
        foreach (var cfg in configs)
        {
            try
            {
                var x = XDocument.Load(cfg);
                var ns = x.Root?.Name.Namespace ?? XNamespace.None;
                string? A(string el, string attr) => x.Descendants().FirstOrDefault(e => e.Name.LocalName == el)?.Attribute(attr)?.Value;
                var identity = A("Identity", "Name") ?? "";
                var display = A("ShellVisuals", "DefaultDisplayName") ?? "";
                var exeName = A("Executable", "Name") ?? "";
                var content = Path.GetDirectoryName(cfg)!;
                var folderName = Path.GetFileName(content.EndsWith("Content", StringComparison.OrdinalIgnoreCase) ? Path.GetDirectoryName(content)! : content);
                if (display == "" || display.StartsWith("ms-resource", StringComparison.OrdinalIgnoreCase)) display = folderName;
                var exe = exeName != "" ? Path.Combine(content, exeName) : "";

                var aumid = startApps.FirstOrDefault(a => identity != "" && a.StartsWith(identity + "_", StringComparison.OrdinalIgnoreCase));
                var target = aumid != null ? @"shell:AppsFolder\" + aumid : exe;
                if (target == "") continue;
                var (cover, hero) = XboxArt(content);
                res.Add(new Game
                {
                    Name = display, Target = target, Source = "xbox", Category = "Xbox", WorkDir = content,
                    IconPath = File.Exists(exe) ? exe : "", Cover = cover ?? "", Hero = hero ?? "",
                });
            }
            catch { }
        }
        return res;
    }

    /// <summary>
    /// صور لعبة Xbox / Game Pass من ملفاتها على جهازك (الشعار المربع وصورة شاشة البداية)،
    /// تُستخدم لما ما نلقى صور اللعبة في Steam.
    /// </summary>
    public static (string? cover, string? hero) XboxArt(string contentDir)
    {
        try
        {
            if (string.IsNullOrEmpty(contentDir) || !Directory.Exists(contentDir)) return (null, null);
            var cfg = new[] { Path.Combine(contentDir, "MicrosoftGame.config"), Path.Combine(contentDir, "Content", "MicrosoftGame.config") }
                .FirstOrDefault(File.Exists);
            if (cfg == null) return (null, null);
            var dir = Path.GetDirectoryName(cfg)!;
            var sv = XDocument.Load(cfg).Descendants().FirstOrDefault(e => e.Name.LocalName == "ShellVisuals");
            if (sv == null) return (null, null);
            string? Img(params string[] attrs)
            {
                string? best = null; long bestLen = 0;
                foreach (var a in attrs)
                {
                    var rel = sv.Attribute(a)?.Value;
                    if (string.IsNullOrWhiteSpace(rel)) continue;
                    foreach (var f in ImageVariants(Path.Combine(dir, rel.Replace('/', '\\'))))
                    {
                        var len = new FileInfo(f).Length;
                        if (len > bestLen) { best = f; bestLen = len; }
                    }
                    if (best != null) return best;   // نلتزم بالترتيب: الأكبر أولاً
                }
                return best;
            }
            return (Img("Square480x480Logo", "Square150x150Logo", "StoreLogo"), Img("SplashScreenImage"));
        }
        catch { return (null, null); }
    }

    /// <summary>الملف نفسه أو نسخه بأحجام مختلفة مثل Logo.scale-200.png.</summary>
    static IEnumerable<string> ImageVariants(string path)
    {
        if (File.Exists(path)) yield return path;
        var d = Path.GetDirectoryName(path);
        if (d == null || !Directory.Exists(d)) yield break;
        string[] files;
        try { files = Directory.GetFiles(d, Path.GetFileNameWithoutExtension(path) + ".*" + Path.GetExtension(path)); } catch { yield break; }
        foreach (var f in files) yield return f;
    }

    static List<string> GetStartApps()
    {
        try
        {
            var psi = new ProcessStartInfo("powershell.exe",
                "-NoProfile -NonInteractive -Command \"[Console]::OutputEncoding=[Text.Encoding]::UTF8; Get-StartApps | Select-Object -ExpandProperty AppID\"")
            {
                RedirectStandardOutput = true, UseShellExecute = false, CreateNoWindow = true,
                StandardOutputEncoding = System.Text.Encoding.UTF8,
            };
            using var p = Process.Start(psi)!;
            var output = p.StandardOutput.ReadToEnd();
            p.WaitForExit(15000);
            return output.Split('\n').Select(l => l.Trim()).Where(l => l.Contains('!')).ToList();
        }
        catch { return new(); }
    }
}
