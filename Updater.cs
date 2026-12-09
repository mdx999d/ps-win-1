using System.Diagnostics;
using System.IO.Compression;
using System.Net.Http;
using System.Text;
using System.Text.Json;

namespace GameLauncher;

/// <summary>
/// التحديث التلقائي من صفحة Releases في GitHub.
/// يقرأ آخر إصدار، وإذا رقمه (مثل v1.4.0) أحدث من الحالي يحمّله ويستبدل البرنامج ويعيد تشغيله.
/// </summary>
public static class Updater
{
    const string Repo = "mdx999d/ps-win-1";
    static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(60) };
    static bool busy;

    static Updater()
    {
        Http.DefaultRequestHeaders.UserAgent.ParseAdd("PSWin-Updater");
        Http.DefaultRequestHeaders.Accept.ParseAdd("application/vnd.github+json");
    }

    public static Version Current
    {
        get
        {
            var v = typeof(Updater).Assembly.GetName().Version ?? new Version(0, 0, 0);
            return new Version(v.Major, v.Minor, Math.Max(0, v.Build));
        }
    }

    static Version? ParseTag(string? tag)
    {
        if (string.IsNullOrWhiteSpace(tag)) return null;
        var t = tag.Trim().TrimStart('v', 'V');
        if (!Version.TryParse(t, out var v)) return null;
        return new Version(v.Major, v.Minor, Math.Max(0, v.Build));
    }

    /// <summary>manual = المستخدم ضغط الزر: نعلّمه بالنتيجة حتى لو ما فيه تحديث.</summary>
    public static async Task Check(MainForm app, bool manual)
    {
        if (busy) return;
        busy = true;
        try
        {
            var json = await Http.GetStringAsync($"https://api.github.com/repos/{Repo}/releases/latest");
            using var doc = JsonDocument.Parse(json);
            var root = doc.RootElement;
            var tag = root.GetProperty("tag_name").GetString();
            var latest = ParseTag(tag);
            app.Lib.Settings[Opt.LastUpdateCheck] = Util.Now.ToString(System.Globalization.CultureInfo.InvariantCulture);
            if (latest == null || latest <= Current)
            {
                if (manual) Ui.Info($"عندك آخر إصدار ✔ ({Current})", app);
                return;
            }
            string? url = null;
            foreach (var a in root.GetProperty("assets").EnumerateArray())
            {
                var name = a.GetProperty("name").GetString() ?? "";
                if (name.Equals("PSWin.zip", StringComparison.OrdinalIgnoreCase) || (url == null && name.Equals("PSWin.exe", StringComparison.OrdinalIgnoreCase)))
                    url = a.GetProperty("browser_download_url").GetString();
            }
            if (url == null)
            {
                if (manual) Ui.Info($"فيه إصدار جديد ({latest}) بس ما فيه ملف PSWin.zip مرفق فيه.", app);
                return;
            }
            if (!Ui.YesNo($"فيه تحديث جديد لـ PS Win!\n\nإصدارك: {Current}\nالجديد: {latest}\n\nتبي تحدّث الحين؟ (ياخذ دقيقة، والبرنامج يرجع يفتح لحاله)", app)) return;
            await Install(app, url);
        }
        catch (Exception e)
        {
            Log.Error("التحقق من التحديث", e);
            if (manual) Ui.Error("تعذّر التحقق من التحديثات. تأكد من اتصال الإنترنت.\n" + e.Message, app);
        }
        finally { busy = false; }
    }

    static async Task Install(MainForm app, string url)
    {
        var exe = Environment.ProcessPath ?? throw new InvalidOperationException("مسار البرنامج غير معروف");
        var dir = Path.Combine(Path.GetTempPath(), "PSWin-update");
        if (Directory.Exists(dir)) try { Directory.Delete(dir, true); } catch { }
        Directory.CreateDirectory(dir);

        app.UseWaitCursor = true;
        try
        {
            var bytes = await Http.GetByteArrayAsync(url);
            string newExe;
            if (url.EndsWith(".zip", StringComparison.OrdinalIgnoreCase))
            {
                var zip = Path.Combine(dir, "PSWin.zip");
                await File.WriteAllBytesAsync(zip, bytes);
                ZipFile.ExtractToDirectory(zip, dir, true);
                newExe = Directory.GetFiles(dir, "*.exe", SearchOption.AllDirectories).FirstOrDefault()
                         ?? throw new InvalidDataException("الملف المضغوط ما فيه PSWin.exe");
            }
            else
            {
                newExe = Path.Combine(dir, "PSWin.exe");
                await File.WriteAllBytesAsync(newExe, bytes);
            }

            // سكربت صغير: ينتظر البرنامج يقفل، ينسخ الجديد مكانه، ويشغّله
            var ps = $@"
$ErrorActionPreference = 'SilentlyContinue'
try {{ Wait-Process -Id {Environment.ProcessId} -Timeout 30 }} catch {{}}
$ok = $false
for ($i = 0; $i -lt 20 -and -not $ok; $i++) {{
  try {{ Copy-Item -LiteralPath '{newExe.Replace("'", "''")}' -Destination '{exe.Replace("'", "''")}' -Force -ErrorAction Stop; $ok = $true }} catch {{ Start-Sleep -Milliseconds 500 }}
}}
Start-Process -FilePath '{exe.Replace("'", "''")}'
Remove-Item -LiteralPath '{dir.Replace("'", "''")}' -Recurse -Force
";
            var encoded = Convert.ToBase64String(Encoding.Unicode.GetBytes(ps));
            Process.Start(new ProcessStartInfo("powershell.exe", $"-NoProfile -ExecutionPolicy Bypass -WindowStyle Hidden -EncodedCommand {encoded}")
            {
                UseShellExecute = false, CreateNoWindow = true,
            });
            Log.Info("تحديث: إعادة التشغيل للنسخة الجديدة");
            app.ExitForUpdate();
        }
        finally { app.UseWaitCursor = false; }
    }

    /// <summary>فحص صامت عند الفتح، مرة باليوم.</summary>
    public static void AutoCheck(MainForm app)
    {
        if (!app.Lib.On(Opt.AutoUpdate)) return;
        double.TryParse(app.Lib.Settings.GetValueOrDefault(Opt.LastUpdateCheck), System.Globalization.NumberStyles.Float,
            System.Globalization.CultureInfo.InvariantCulture, out var last);
        if (Util.Now - last < 86400) return;
        _ = Check(app, manual: false);
    }
}
