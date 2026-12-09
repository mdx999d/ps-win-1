using System.Net.Http;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace GameLauncher;

/// <summary>
/// تحميل صور الألعاب (غلاف طولي + خلفية + شعار) من خوادم Steam العامة.
/// يعمل لأي لعبة موجودة في متجر Steam حتى لو كانت مثبتة من لانشر آخر.
/// </summary>
public static class Art
{
    public const int Version = 3;   // رفع الرقم يخلي البرنامج يعيد محاولة جلب الصور الناقصة
    static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(20) };
    public static string Dir => Path.Combine(Library.AppDir, "art");

    const string AssetBase = "https://shared.akamai.steamstatic.com/store_item_assets/";
    static readonly string[] Cdns =
    {
        "https://shared.akamai.steamstatic.com/store_item_assets/steam/apps/{0}/{1}",
        "https://cdn.cloudflare.steamstatic.com/steam/apps/{0}/{1}",
    };

    static Art() => Http.DefaultRequestHeaders.UserAgent.ParseAdd("Mozilla/5.0 PSWin/1.4");

    /// <summary>مفتاح SteamGridDB (اختياري): صور لألعاب مو موجودة في Steam مثل Epic و Riot.</summary>
    public static string SgdbKey = "";

    public static bool NeedsArt(Game g) =>
        g.ArtVer < Version || (!g.ArtTried && (!File.Exists(g.Cover) || !File.Exists(g.Hero)));

    /// <summary>هل الصورة عريضة (مثل header) وليست غلافاً طولياً؟</summary>
    public static bool IsWide(string path)
    {
        try
        {
            if (!File.Exists(path)) return false;
            using var fs = File.OpenRead(path);
            using var img = Image.FromStream(fs, false, false);
            return img.Width > img.Height * 0.9;
        }
        catch { return false; }
    }

    /// <summary>يرجع true إذا تغيّر شيء.</summary>
    public static async Task<bool> Fetch(Game g, bool force = false)
    {
        g.ArtTried = true;
        g.ArtVer = Version;
        string? id = force ? null : (g.SteamAppId != "" ? g.SteamAppId : null);
        var m = Regex.Match(g.Target ?? "", @"steam://rungameid/(\d+)");
        if (m.Success) id = m.Groups[1].Value;
        id ??= await SearchSteam(g.Name);
        if (id == null)
        {
            bool got = await FromSgdb(g, force);
            return LocalArt(g, force) | got;
        }
        g.SteamAppId = id;
        Directory.CreateDirectory(Dir);

        var assets = await GetAssets(id);
        bool changed = false;

        async Task<string?> Get(string kind, params string[] keys)
        {
            foreach (var k in keys)
                if (assets.TryGetValue(k, out var url))
                {
                    var p = await DownloadUrl(url, id, kind);
                    if (p != null) return p;
                }
            return null;
        }

        if (force || !File.Exists(g.Cover) || IsWide(g.Cover))
        {
            var p = await Get("cover", "library_capsule_2x", "library_capsule")
                    ?? await Download(id, "library_600x900_2x.jpg", "cover")
                    ?? await Download(id, "library_600x900.jpg", "cover");
            if (p == null && !File.Exists(g.Cover))
                p = await Get("cover", "header", "main_capsule") ?? await Download(id, "header.jpg", "cover");
            if (p != null) { g.Cover = p; changed = true; }
        }
        if (force || !File.Exists(g.Hero))
        {
            var p = await Get("hero", "library_hero_2x", "library_hero")
                    ?? await Download(id, "library_hero.jpg", "hero")
                    ?? await Get("hero", "page_background", "hero_capsule_2x", "hero_capsule");
            if (p != null) { g.Hero = p; changed = true; }
        }
        if (force || !File.Exists(g.Logo))
        {
            var p = await Get("logo", "library_logo_2x", "library_logo", "logo_2x", "logo")
                    ?? await Download(id, "logo.png", "logo");
            if (p != null) { g.Logo = p; changed = true; }
        }
        return LocalArt(g, false) | changed;
    }

    // ------------------------------------------------------------------ SteamGridDB
    const string Sgdb = "https://www.steamgriddb.com/api/v2/";

    static async Task<JsonDocument?> SgdbGet(string path)
    {
        using var req = new HttpRequestMessage(HttpMethod.Get, Sgdb + path);
        req.Headers.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", SgdbKey);
        using var resp = await Http.SendAsync(req).ConfigureAwait(false);
        if (!resp.IsSuccessStatusCode) return null;
        return JsonDocument.Parse(await resp.Content.ReadAsStringAsync().ConfigureAwait(false));
    }

    static async Task<string?> SgdbFirstUrl(string path)
    {
        using var doc = await SgdbGet(path);
        if (doc == null || !doc.RootElement.TryGetProperty("data", out var data) || data.ValueKind != JsonValueKind.Array) return null;
        foreach (var it in data.EnumerateArray())
            if (it.TryGetProperty("url", out var u) && u.GetString() is { Length: > 0 } url) return url;
        return null;
    }

    /// <summary>صور من SteamGridDB للعبة مو موجودة في Steam (لو المستخدم حط مفتاح).</summary>
    static async Task<bool> FromSgdb(Game g, bool force)
    {
        if (string.IsNullOrWhiteSpace(SgdbKey)) return false;
        try
        {
            var q = Regex.Replace(g.Name, "[™®©]", "").Trim();
            if (q.Length < 2) return false;
            string? gid = null;
            using (var doc = await SgdbGet("search/autocomplete/" + Uri.EscapeDataString(q)))
            {
                if (doc == null || !doc.RootElement.TryGetProperty("data", out var data) || data.ValueKind != JsonValueKind.Array) return false;
                var items = data.EnumerateArray().Select(i => (id: i.GetProperty("id").ToString(), name: i.TryGetProperty("name", out var n) ? n.GetString() ?? "" : "")).ToList();
                var nq = Norm(q);
                gid = items.FirstOrDefault(i => Norm(i.name) == nq).id
                      ?? items.FirstOrDefault(i => nq.Length >= 4 && (Norm(i.name).StartsWith(nq) || nq.StartsWith(Norm(i.name)) && Norm(i.name).Length >= 4)).id;
            }
            if (gid == null) return false;
            Directory.CreateDirectory(Dir);
            var key = "sgdb" + gid;
            bool changed = false;
            if (force || !File.Exists(g.Cover) || IsWide(g.Cover))
            {
                var u = await SgdbFirstUrl($"grids/game/{gid}?dimensions=600x900,342x482,660x930&types=static");
                var p = await DownloadUrl(u, key, "cover");
                if (p != null) { g.Cover = p; changed = true; }
            }
            if (force || !File.Exists(g.Hero))
            {
                var p = await DownloadUrl(await SgdbFirstUrl($"heroes/game/{gid}?types=static"), key, "hero");
                if (p != null) { g.Hero = p; changed = true; }
            }
            if (force || !File.Exists(g.Logo))
            {
                var p = await DownloadUrl(await SgdbFirstUrl($"logos/game/{gid}?types=static"), key, "logo");
                if (p != null) { g.Logo = p; changed = true; }
            }
            return changed;
        }
        catch (Exception e) { Log.Error("SteamGridDB", e); return false; }
    }

    /// <summary>يجرّب المفتاح: يرجع true إذا SteamGridDB قبله.</summary>
    public static async Task<bool> TestSgdbKey()
    {
        try { using var doc = await SgdbGet("search/autocomplete/minecraft"); return doc != null; }
        catch { return false; }
    }

    /// <summary>يكمّل الصور الناقصة من ملفات اللعبة نفسها (ألعاب Xbox / Game Pass).</summary>
    static bool LocalArt(Game g, bool force)
    {
        if (g.Source != "xbox") return false;
        var (cover, hero) = Detect.XboxArt(g.WorkDir);
        bool changed = false;
        if (cover != null && (force || !File.Exists(g.Cover))) { g.Cover = cover; changed = true; }
        if (hero != null && (force || !File.Exists(g.Hero))) { g.Hero = hero; changed = true; }
        return changed;
    }

    /// <summary>روابط صور اللعبة من واجهة متجر Steam (تدعم الروابط الجديدة المشفّرة).</summary>
    static async Task<Dictionary<string, string>> GetAssets(string id)
    {
        var res = new Dictionary<string, string>();
        try
        {
            var input = $"{{\"ids\":[{{\"appid\":{id}}}],\"context\":{{\"language\":\"english\",\"country_code\":\"US\",\"steam_realm\":1}},\"data_request\":{{\"include_assets\":true}}}}";
            var json = await Http.GetStringAsync(
                "https://api.steampowered.com/IStoreBrowseService/GetItems/v1/?input_json=" + Uri.EscapeDataString(input)).ConfigureAwait(false);
            using var doc = JsonDocument.Parse(json);
            var item = doc.RootElement.GetProperty("response").GetProperty("store_items")[0];
            if (!item.TryGetProperty("assets", out var a)) return res;
            var fmt = a.TryGetProperty("asset_url_format", out var f) ? f.GetString() ?? "" : "";
            if (fmt == "") return res;
            foreach (var p in a.EnumerateObject())
            {
                if (p.Value.ValueKind != JsonValueKind.String || p.Name == "asset_url_format") continue;
                res[p.Name] = AssetBase + fmt.Replace("${FILENAME}", p.Value.GetString());
            }
            // الشعار غالباً موجود في نفس المجلد حتى لو ما ذُكر
            if (!res.ContainsKey("logo")) res["logo"] = AssetBase + fmt.Replace("${FILENAME}", "logo.png");
            if (!res.ContainsKey("logo_2x")) res["logo_2x"] = AssetBase + fmt.Replace("${FILENAME}", "logo_2x.png");
        }
        catch { }
        return res;
    }

    static async Task<string?> Download(string id, string file, string kind)
    {
        foreach (var cdn in Cdns)
        {
            var p = await DownloadUrl(string.Format(cdn, id, file), id, kind);
            if (p != null) return p;
        }
        return null;
    }

    static async Task<string?> DownloadUrl(string? url, string id, string kind)
    {
        if (string.IsNullOrEmpty(url)) return null;
        try
        {
            // كل الشغل الثقيل هنا (التحميل وفحص الصورة والحفظ) بعيد عن واجهة البرنامج
            using var resp = await Http.GetAsync(url).ConfigureAwait(false);
            if (!resp.IsSuccessStatusCode) return null;
            var type = resp.Content.Headers.ContentType?.MediaType ?? "";
            if (!type.StartsWith("image")) return null;
            var bytes = await resp.Content.ReadAsByteArrayAsync().ConfigureAwait(false);
            if (bytes.Length < 2000) return null;
            // نتأكد إن الصورة سليمة قبل نحفظها (صورة ناقصة أو خربانة تسبب مشاكل في العرض)
            try { using var ms = new MemoryStream(bytes); using var img = Image.FromStream(ms, false, true); }
            catch { return null; }
            var ext = type.Contains("png") ? ".png" : ".jpg";
            var path = Path.Combine(Dir, $"{id}_{kind}{ext}");
            var tmp = path + ".tmp";
            await File.WriteAllBytesAsync(tmp, bytes).ConfigureAwait(false);
            File.Move(tmp, path, true);
            foreach (var old in new[] { ".png", ".jpg" })
            {
                var o = Path.Combine(Dir, $"{id}_{kind}{old}");
                if (o != path && File.Exists(o)) try { File.Delete(o); } catch { }
            }
            return path;
        }
        catch { return null; }
    }

    static string Norm(string s) => Regex.Replace(s.ToLowerInvariant()
        .Replace("™", "").Replace("®", "").Replace("©", "")
        .Replace(" edition", "").Replace("game of the year", "goty"), @"[^a-z0-9]", "");

    /// <summary>البحث عن رقم اللعبة في متجر Steam بالاسم.</summary>
    public static async Task<string?> SearchSteam(string name)
    {
        var q = Regex.Replace(name, "[™®©]", "").Trim();
        if (q.Length < 2) return null;
        try
        {
            var json = await Http.GetStringAsync(
                $"https://store.steampowered.com/api/storesearch/?term={Uri.EscapeDataString(q)}&l=english&cc=US").ConfigureAwait(false);
            using var doc = JsonDocument.Parse(json);
            var items = doc.RootElement.GetProperty("items").EnumerateArray()
                .Select(i => (id: i.GetProperty("id").ToString(), name: i.GetProperty("name").GetString() ?? "")).ToList();
            if (items.Count == 0) return null;
            var nq = Norm(q);
            var exact = items.FirstOrDefault(i => Norm(i.name) == nq);
            if (exact.id != null) return exact.id;
            if (nq.Length >= 4)
            {
                var close = items.FirstOrDefault(i => Norm(i.name).StartsWith(nq) || (nq.StartsWith(Norm(i.name)) && Norm(i.name).Length >= 4));
                if (close.id != null) return close.id;
            }
            return null; // لا نخاطر بصورة لعبة خاطئة
        }
        catch { return null; }
    }
}
