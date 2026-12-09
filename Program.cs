namespace GameLauncher;

static class Program
{
    public const string Title = "PS Win";
    public static Icon? AppIcon;
    public static bool FromStartup;
    public static event Action? ShowRequested;
    public static event Action? QuitRequested;

    [STAThread]
    static void Main(string[] args)
    {
        // أي خطأ ما انمسك في أي مكان يتسجّل في crash.log بدل ما يقفل البرنامج بصمت
        AppDomain.CurrentDomain.UnhandledException += (_, e) =>
        {
            Log.Error("خطأ قاتل", e.ExceptionObject as Exception);
            if (e.IsTerminating)
                Ui.Error("صار خطأ واضطر البرنامج يقفل.\nتفاصيل الخطأ محفوظة في:\n" + Log.File);
        };
        TaskScheduler.UnobservedTaskException += (_, e) => { Log.Error("مهمة خلفية", e.Exception); e.SetObserved(); };

        // لازم قبل أي نافذة أو رسالة
        Application.SetHighDpiMode(HighDpiMode.SystemAware);
        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);

        Unblock();
        FromStartup = args.Any(a => a.Equals("--startup", StringComparison.OrdinalIgnoreCase));
        using var mutex = new Mutex(true, "GameLauncher_SingleInstance_7f3a", out bool first);
        using var showEvent = new EventWaitHandle(false, EventResetMode.AutoReset, "PSWin_ShowWindow_7f3a");
        using var quitEvent = new EventWaitHandle(false, EventResetMode.AutoReset, "PSWin_Quit_7f3a");
        if (!first)
        {
            // نسخة ثانية (أقدم أو من مكان ثاني) شغّالة؟ نقفلها ونكمّل بهذي، بدل ما تفتح القديمة وتحسب إن التحديث ما اشتغل
            if (!ReplaceOther(quitEvent) || !TakeOver(mutex))
            {
                showEvent.Set();   // نفس البرنامج مفتوح: نطلّعه قدّامك بدل نسخة ثانية
                return;
            }
        }
        new Thread(() => { while (showEvent.WaitOne()) { try { ShowRequested?.Invoke(); } catch { } } }) { IsBackground = true }.Start();
        new Thread(() => { while (quitEvent.WaitOne()) { try { QuitRequested?.Invoke(); } catch { } } }) { IsBackground = true }.Start();

        Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
        Application.ThreadException += (_, e) => OnUiError(e.Exception);

        try { AppIcon = Icon.ExtractAssociatedIcon(Environment.ProcessPath!); } catch { }
        Log.Info($"تشغيل PS Win {Application.ProductVersion}");
        try
        {
            Application.Run(new MainForm());
        }
        catch (Exception e)
        {
            Log.Error("فشل تشغيل الواجهة", e);
            Ui.Error("تعذّر تشغيل البرنامج:\n" + e.Message + "\n\nالتفاصيل في:\n" + Log.File);
        }
    }

    static Version MyVersion => typeof(Program).Assembly.GetName().Version ?? new Version(0, 0);

    /// <summary>يقفل نسخة ثانية شغّالة من البرنامج إذا كانت أقدم أو من ملف ثاني (بعد ما يسأل). يرجع true إذا انقفلت.</summary>
    static bool ReplaceOther(EventWaitHandle quitEvent)
    {
        try
        {
            var me = Environment.ProcessPath ?? "";
            var self = Environment.ProcessId;
            foreach (var p in System.Diagnostics.Process.GetProcesses())
            {
                using (p)
                {
                    if (p.Id == self) continue;
                    string path;
                    try
                    {
                        if (!p.ProcessName.Contains("PSWin", StringComparison.OrdinalIgnoreCase) &&
                            !p.ProcessName.Equals(System.Diagnostics.Process.GetCurrentProcess().ProcessName, StringComparison.OrdinalIgnoreCase)) continue;
                        path = p.MainModule?.FileName ?? "";
                    }
                    catch { continue; }
                    if (path == "") continue;
                    var info = System.Diagnostics.FileVersionInfo.GetVersionInfo(path);
                    if (info.ProductName != Title) continue;
                    Version.TryParse(info.FileVersion, out var other);
                    bool samePath = string.Equals(path, me, StringComparison.OrdinalIgnoreCase);
                    if (samePath && (other == null || other >= MyVersion)) return false;   // نفس البرنامج: نطلّعه بس

                    var mine = $"{MyVersion.Major}.{MyVersion.Minor}.{MyVersion.Build}";
                    var theirs = other == null ? "" : $" (الإصدار {other.Major}.{other.Minor}.{other.Build})";
                    if (!Ui.YesNo($"فيه نسخة ثانية من PS Win شغّالة الحين{theirs}.\n\nنقفلها ونشغّل هذي النسخة ({mine})؟\nمكتبتك وساعاتك ما تتأثر.")) return false;
                    quitEvent.Set();                       // النسخ الجديدة تقفل نفسها بهدوء وتحفظ
                    if (!p.WaitForExit(4000)) { p.Kill(); p.WaitForExit(4000); }   // النسخ القديمة ما تفهم الطلب
                    Log.Info($"تم استبدال نسخة شغّالة: {path}");
                    return true;
                }
            }
        }
        catch (Exception e) { Log.Error("استبدال النسخة الشغّالة", e); }
        return false;
    }

    static bool TakeOver(Mutex mutex)
    {
        try { return mutex.WaitOne(5000); }
        catch (AbandonedMutexException) { return true; }   // النسخة القديمة انقفلت بالقوة: القفل صار لنا
    }

    [System.Runtime.InteropServices.DllImport("kernel32.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode)]
    static extern bool DeleteFileW(string path);

    /// <summary>
    /// ويندوز يعلّم الملفات المحمّلة من الإنترنت ويطلع تحذير «Unknown Publisher» كل مرة.
    /// بعد ما توافق أول مرة، نشيل العلامة عن البرنامج عشان ما يرجع التحذير (وما يطلع وقت التشغيل مع الويندوز).
    /// </summary>
    static void Unblock()
    {
        try { if (Environment.ProcessPath is { } exe) DeleteFileW(exe + ":Zone.Identifier"); } catch { }
    }

    // نفس الخطأ لو تكرر بسرعة (مثلاً داخل مؤقّت) ما نغرق المستخدم برسائل
    static string lastError = "";
    static DateTime lastErrorAt;
    static bool showingError;

    static void OnUiError(Exception e)
    {
        Log.Error("خطأ في الواجهة", e);
        var sig = e.GetType().Name + e.Message;
        if (showingError || (sig == lastError && DateTime.Now - lastErrorAt < TimeSpan.FromMinutes(1))) return;
        lastError = sig;
        lastErrorAt = DateTime.Now;
        showingError = true;
        try { Ui.Error("حدث خطأ غير متوقع، والبرنامج مكمّل عادي:\n" + e.Message); }
        finally { showingError = false; }
    }
}

/// <summary>سجل بسيط للأخطاء في %APPDATA%\GameLauncher\crash.log (يساعد نعرف سبب أي مشكلة).</summary>
public static class Log
{
    public static readonly string File = Path.Combine(Library.AppDir, "crash.log");
    static readonly object Gate = new();

    public static void Info(string msg) => Write("INFO", msg);

    public static void Error(string where, Exception? e) => Write("ERROR", $"{where}: {e}");

    static void Write(string level, string msg)
    {
        try
        {
            lock (Gate)
            {
                Directory.CreateDirectory(Library.AppDir);
                var fi = new FileInfo(File);
                if (fi.Exists && fi.Length > 512 * 1024)   // ما نخلي السجل يكبر بلا حد
                    System.IO.File.Move(File, File + ".old", true);
                System.IO.File.AppendAllText(File, $"[{DateTime.Now:yyyy-MM-dd HH:mm:ss}] {level} {msg}{Environment.NewLine}");
            }
        }
        catch { }
    }
}
