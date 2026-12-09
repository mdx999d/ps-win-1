using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;

namespace GameLauncher;

public class Game
{
    [JsonPropertyName("id")] public string Id { get; set; } = Guid.NewGuid().ToString("N");
    [JsonPropertyName("name")] public string Name { get; set; } = "";
    [JsonPropertyName("target")] public string Target { get; set; } = "";
    [JsonPropertyName("args")] public string Args { get; set; } = "";
    [JsonPropertyName("workdir")] public string WorkDir { get; set; } = "";
    [JsonPropertyName("category")] public string Category { get; set; } = "";
    [JsonPropertyName("favorite")] public bool Favorite { get; set; }
    [JsonPropertyName("cover")] public string Cover { get; set; } = "";
    [JsonPropertyName("icon")] public string IconPath { get; set; } = "";
    [JsonPropertyName("hero")] public string Hero { get; set; } = "";
    [JsonPropertyName("logo")] public string Logo { get; set; } = "";
    [JsonPropertyName("steam_appid")] public string SteamAppId { get; set; } = "";
    [JsonPropertyName("art_tried")] public bool ArtTried { get; set; }
    [JsonPropertyName("art_ver")] public int ArtVer { get; set; }
    [JsonPropertyName("source")] public string Source { get; set; } = "manual";
    [JsonPropertyName("added")] public double Added { get; set; } = Util.Now;
    [JsonPropertyName("last_played")] public double LastPlayed { get; set; }
    [JsonPropertyName("playtime")] public double Playtime { get; set; }
    [JsonPropertyName("launches")] public int Launches { get; set; }
    /// <summary>ثواني اللعب لكل يوم (yyyy-MM-dd) — للإحصائيات.</summary>
    [JsonPropertyName("daily")] public Dictionary<string, double> Daily { get; set; } = new();
    [JsonPropertyName("sessions")] public int Sessions { get; set; }
    [JsonPropertyName("size")] public long SizeBytes { get; set; }
    [JsonPropertyName("size_at")] public double SizeAt { get; set; }
    /// <summary>اللعبة انحذفت من الجهاز (نخفيها ونحتفظ بساعاتها لو رجعت).</summary>
    [JsonPropertyName("missing")] public bool Missing { get; set; }

    public Game Clone()
    {
        var c = (Game)MemberwiseClone();
        c.Daily = new Dictionary<string, double>(Daily);
        return c;
    }

    public static string Day(DateTime d) => d.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);

    public void AddPlay(double seconds)
    {
        Playtime += seconds;
        var k = Day(DateTime.Now);
        Daily[k] = Daily.GetValueOrDefault(k) + seconds;
        if (Daily.Count > 400)   // نخلي آخر سنة تقريباً
            foreach (var old in Daily.Keys.OrderBy(x => x).Take(Daily.Count - 400).ToList()) Daily.Remove(old);
    }

    /// <summary>ثواني اللعب في آخر n يوم (اليوم منها).</summary>
    public double LastDays(int n)
    {
        double t = 0;
        for (int i = 0; i < n; i++) t += Daily.GetValueOrDefault(Day(DateTime.Now.AddDays(-i)));
        return t;
    }
}

public class LibraryData
{
    [JsonPropertyName("games")] public List<Game> Games { get; set; } = new();
    [JsonPropertyName("settings")] public Dictionary<string, string> Settings { get; set; } = new();
}

public class Library
{
    public static readonly string AppDir =
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "GameLauncher");
    public static readonly string DataFile = Path.Combine(AppDir, "library.json");

    static readonly JsonSerializerOptions JsonOpts = new()
    {
        WriteIndented = true,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        NumberHandling = JsonNumberHandling.AllowReadingFromString,
    };

    public List<Game> Games { get; private set; } = new();
    public Dictionary<string, string> Settings { get; private set; } = new();

    public Library() => Load();

    static readonly string BackupFile = DataFile + ".bak";
    bool saveErrorShown;

    static LibraryData? Read(string path)
    {
        if (!File.Exists(path)) return null;
        var text = File.ReadAllText(path);
        if (string.IsNullOrWhiteSpace(text)) throw new InvalidDataException("الملف فاضي");
        return JsonSerializer.Deserialize<LibraryData>(text, JsonOpts) ?? throw new InvalidDataException("الملف غير صالح");
    }

    public void Load()
    {
        LibraryData? data = null;
        try
        {
            data = Read(DataFile);
            // نسخة احتياطية من آخر مكتبة سليمة، مرة وحدة عند كل فتح
            if (data != null) try { File.Copy(DataFile, BackupFile, true); } catch { }
        }
        catch (Exception e)
        {
            // الملف خربان (مثلاً انطفى الجهاز وهو يحفظ): نحتفظ بنسخة منه ونرجع لآخر نسخة سليمة
            Log.Error("قراءة المكتبة", e);
            try { File.Copy(DataFile, $"{DataFile}.broken-{DateTime.Now:yyyyMMdd-HHmmss}", true); } catch { }
            try { data = Read(BackupFile); if (data != null) Log.Info("تم استرجاع المكتبة من النسخة الاحتياطية"); }
            catch (Exception e2) { Log.Error("قراءة النسخة الاحتياطية", e2); }
        }
        if (data == null) return;
        Games = (data.Games ?? new()).Where(g => g != null).ToList();
        Settings = data.Settings ?? new();
        foreach (var g in Games)
        {
            // حقول ناقصة في ملف قديم أو معدّل يدوياً ما تطيّح البرنامج
            if (string.IsNullOrEmpty(g.Id)) g.Id = Guid.NewGuid().ToString("N");
            g.Name ??= ""; g.Target ??= ""; g.Args ??= ""; g.WorkDir ??= ""; g.Category ??= "";
            g.Cover ??= ""; g.IconPath ??= ""; g.Hero ??= ""; g.Logo ??= ""; g.SteamAppId ??= ""; g.Source ??= "manual";
            g.Daily ??= new();
        }
    }

    public void Save()
    {
        try
        {
            Directory.CreateDirectory(AppDir);
            var tmp = DataFile + ".tmp";
            var bytes = JsonSerializer.SerializeToUtf8Bytes(new LibraryData { Games = Games, Settings = Settings }, JsonOpts);
            using (var fs = new FileStream(tmp, FileMode.Create, FileAccess.Write, FileShare.None))
            {
                fs.Write(bytes);
                fs.Flush(true);   // نتأكد إن الملف انكتب فعلاً على القرص قبل ما نستبدل القديم
            }
            File.Move(tmp, DataFile, true);
            saveErrorShown = false;
        }
        catch (Exception e)
        {
            Log.Error("حفظ المكتبة", e);
            if (saveErrorShown) return;   // رسالة وحدة بس، مو مع كل محاولة حفظ
            saveErrorShown = true;
            Ui.Error("تعذّر حفظ المكتبة:\n" + e.Message);
        }
    }

    public string Sort
    {
        get => Settings.TryGetValue("sort", out var s) ? s : "name";
        set => Settings["sort"] = value;
    }

    static string Norm(string t) => (t ?? "").Trim().Trim('"').ToLowerInvariant();

    public bool Has(Game n) => Games.Any(g => g.Id != n.Id && Norm(g.Target) == Norm(n.Target) && Norm(g.Args) == Norm(n.Args));

    public bool Add(Game g)
    {
        if (Has(g)) return false;
        Games.Add(g);
        return true;
    }

    public void Remove(string id) => Games.RemoveAll(g => g.Id == id);
    public Game? Get(string? id) => id == null ? null : Games.FirstOrDefault(g => g.Id == id);

    public List<string> Categories() =>
        Games.Select(g => g.Category).Where(c => !string.IsNullOrWhiteSpace(c))
             .Distinct().OrderBy(c => c, StringComparer.CurrentCultureIgnoreCase).ToList();
}

public static class Util
{
    public static double Now => DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() / 1000.0;

    public static string FmtPlaytime(double seconds)
    {
        var s = (long)seconds;
        if (s <= 0) return "لم تُلعب بعد";
        if (s < 60) return "أقل من دقيقة";
        long h = s / 3600, m = s % 3600 / 60;
        if (h == 0) return $"{m} دقيقة";
        return m > 0 ? $"{h} ساعة و {m} دقيقة" : $"{h} ساعة";
    }

    /// <summary>ساعات اللعب بشكل مختصر: "12.5 ساعة" أو "40 دقيقة".</summary>
    public static string FmtHours(double seconds)
    {
        if (seconds < 60) return "أقل من دقيقة";
        if (seconds < 3600) return $"{(int)(seconds / 60)} دقيقة";
        var h = seconds / 3600;
        return h < 10 ? $"{h:0.#} ساعة" : $"{h:0} ساعة";
    }

    public static string FmtDate(double ts) =>
        ts <= 0 ? "أبداً" : DateTimeOffset.FromUnixTimeMilliseconds((long)(ts * 1000)).LocalDateTime.ToString("yyyy-MM-dd HH:mm");

    public static string CleanName(string name)
    {
        name = Regex.Replace(name, @"[_\.]+", " ");
        name = Regex.Replace(name, @"(?<=[a-z])(?=[A-Z])", " ");
        name = Regex.Replace(name, @"\s+", " ");
        return name.Trim();
    }

    public static bool IsUrl(string t) => Regex.IsMatch(t ?? "", @"^[a-zA-Z][a-zA-Z0-9+.\-]*://");

    public static bool IsExe(string t) => (t ?? "").Trim('"').EndsWith(".exe", StringComparison.OrdinalIgnoreCase);
}
