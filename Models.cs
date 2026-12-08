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

    public Game Clone() => (Game)MemberwiseClone();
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

    public void Load()
    {
        try
        {
            if (!File.Exists(DataFile)) return;
            var data = JsonSerializer.Deserialize<LibraryData>(File.ReadAllText(DataFile), JsonOpts);
            if (data != null)
            {
                Games = data.Games ?? new();
                Settings = data.Settings ?? new();
            }
        }
        catch
        {
            try { File.Copy(DataFile, DataFile + ".broken", true); } catch { }
        }
    }

    public void Save()
    {
        try
        {
            Directory.CreateDirectory(AppDir);
            var tmp = DataFile + ".tmp";
            File.WriteAllText(tmp, JsonSerializer.Serialize(new LibraryData { Games = Games, Settings = Settings }, JsonOpts));
            File.Move(tmp, DataFile, true);
        }
        catch (Exception e)
        {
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
