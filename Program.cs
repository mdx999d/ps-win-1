namespace GameLauncher;

static class Program
{
    public const string Title = "PS Win";
    public static Icon? AppIcon;
    public static bool FromStartup;
    public static event Action? ShowRequested;

    [STAThread]
    static void Main(string[] args)
    {
        FromStartup = args.Any(a => a.Equals("--startup", StringComparison.OrdinalIgnoreCase));
        using var mutex = new Mutex(true, "GameLauncher_SingleInstance_7f3a", out bool first);
        using var showEvent = new EventWaitHandle(false, EventResetMode.AutoReset, "PSWin_ShowWindow_7f3a");
        if (!first)
        {
            showEvent.Set();   // البرنامج مفتوح: نطلّعه قدّامك بدل نسخة ثانية
            return;
        }
        new Thread(() => { while (showEvent.WaitOne()) { try { ShowRequested?.Invoke(); } catch { } } }) { IsBackground = true }.Start();

        Application.SetHighDpiMode(HighDpiMode.SystemAware);
        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);
        Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
        Application.ThreadException += (_, e) => Ui.Error("حدث خطأ غير متوقع:\n" + e.Exception.Message);

        try { AppIcon = Icon.ExtractAssociatedIcon(Environment.ProcessPath!); } catch { }
        Application.Run(new MainForm());
    }
}
