using System.Media;
using System.Runtime.InteropServices;
using System.Text;

namespace GameLauncher;

/// <summary>
/// أصوات الواجهة (تنقّل، اختيار، رجوع) — نصنعها داخل البرنامج بدون ملفات —
/// وموسيقى خلفية من ملف يختاره المستخدم (mp3 أو wav).
/// </summary>
public static class Sound
{
    static SoundPlayer? nav, select, back;
    static long lastNav;
    public static bool Enabled = true;

    static SoundPlayer Make(params (double freq, double ms, double vol)[] notes)
    {
        const int rate = 44100;
        var samples = new List<short>();
        foreach (var (f, ms, vol) in notes)
        {
            int n = (int)(rate * ms / 1000);
            for (int i = 0; i < n; i++)
            {
                double t = (double)i / rate;
                double env = Math.Min(1, i / (rate * 0.004)) * Math.Exp(-5.5 * i / n);   // بداية ناعمة ونهاية تتلاشى
                double v = Math.Sin(2 * Math.PI * f * t) * 0.8 + Math.Sin(4 * Math.PI * f * t) * 0.2;
                samples.Add((short)(v * env * vol * short.MaxValue));
            }
        }
        var ms2 = new MemoryStream();
        using (var w = new BinaryWriter(ms2, Encoding.ASCII, true))
        {
            int data = samples.Count * 2;
            w.Write(Encoding.ASCII.GetBytes("RIFF")); w.Write(36 + data); w.Write(Encoding.ASCII.GetBytes("WAVE"));
            w.Write(Encoding.ASCII.GetBytes("fmt ")); w.Write(16); w.Write((short)1); w.Write((short)1);
            w.Write(rate); w.Write(rate * 2); w.Write((short)2); w.Write((short)16);
            w.Write(Encoding.ASCII.GetBytes("data")); w.Write(data);
            foreach (var s in samples) w.Write(s);
        }
        ms2.Position = 0;
        var p = new SoundPlayer(ms2);
        p.Load();
        return p;
    }

    static void Init()
    {
        if (nav != null) return;
        try
        {
            nav = Make((1320, 45, 0.16));
            select = Make((880, 70, 0.22), (1320, 120, 0.2));
            back = Make((990, 60, 0.18), (660, 90, 0.16));
        }
        catch (Exception e) { Log.Error("الأصوات", e); Enabled = false; }
    }

    static void Play(SoundPlayer? p)
    {
        if (!Enabled) return;
        try { Init(); p ??= nav; p?.Play(); } catch { }
    }

    public static void Nav()
    {
        long now = Environment.TickCount64;
        if (now - lastNav < 60) return;   // لا نكرر الصوت بسرعة وقت الضغط المستمر
        lastNav = now;
        Init();
        Play(nav);
    }

    public static void Select() { Init(); Play(select); }
    public static void Back() { Init(); Play(back); }

    // ------------------------------------------------------------------ music (MCI)
    [DllImport("winmm.dll", CharSet = CharSet.Unicode)]
    static extern int mciSendString(string cmd, StringBuilder? ret, int len, IntPtr cb);

    static string? musicFile;
    static bool musicOpen, musicPlaying;

    public static bool StartMusic(string? file)
    {
        StopMusic();
        if (string.IsNullOrEmpty(file) || !File.Exists(file)) return false;
        try
        {
            var type = file.EndsWith(".wav", StringComparison.OrdinalIgnoreCase) ? "waveaudio" : "mpegvideo";
            if (mciSendString($"open \"{file}\" type {type} alias pswin_bgm", null, 0, IntPtr.Zero) != 0) return false;
            musicOpen = true;
            musicFile = file;
            mciSendString("setaudio pswin_bgm volume to 250", null, 0, IntPtr.Zero);   // هادية
            ResumeMusic();
            return true;
        }
        catch (Exception e) { Log.Error("الموسيقى", e); return false; }
    }

    public static void PauseMusic()
    {
        if (!musicOpen || !musicPlaying) return;
        try { mciSendString("pause pswin_bgm", null, 0, IntPtr.Zero); } catch { }
        musicPlaying = false;
    }

    public static void ResumeMusic()
    {
        if (!musicOpen || musicPlaying) return;
        try
        {
            if (mciSendString("play pswin_bgm repeat", null, 0, IntPtr.Zero) != 0)
                mciSendString("play pswin_bgm", null, 0, IntPtr.Zero);   // بعض الصيغ ما تدعم التكرار
        }
        catch { }
        musicPlaying = true;
    }

    public static void StopMusic()
    {
        if (!musicOpen) return;
        try { mciSendString("close pswin_bgm", null, 0, IntPtr.Zero); } catch { }
        musicOpen = musicPlaying = false;
        musicFile = null;
    }

    public static bool MusicOn => musicOpen;
    public static string? MusicFile => musicFile;
}
