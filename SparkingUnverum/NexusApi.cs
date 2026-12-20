using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using System.Threading.Tasks;

namespace SparkingUnverum
{
    public enum NexusSort
    {
        Updated,
        Newest,
        MostDownloaded,
        MostEndorsed
    }

    public class NexusMod
    {
        public long Id { get; set; }
        public string Name { get; set; }
        public string Summary { get; set; }
        public string Version { get; set; }
        public string Author { get; set; }
        public Uri Picture { get; set; }
        public Uri Thumbnail { get; set; }
        public DateTime? Updated { get; set; }
        public DateTime? Created { get; set; }
        public long Downloads { get; set; }
        public long Endorsements { get; set; }
        public bool Adult { get; set; }
        public string Status { get; set; }
        public bool Available => Status == null || Status.Equals("published", StringComparison.OrdinalIgnoreCase);
        public Uri Page => new(NexusApi.ModUrl(Id));
    }

    public class NexusFile
    {
        public long Id { get; set; }
        public long ModId { get; set; }
        public string Name { get; set; }
        public string Version { get; set; }
        // MAIN, UPDATE, OPTIONAL, MISCELLANEOUS, OLD_VERSION, ARCHIVED, DELETED
        public string Category { get; set; }
        public long Size { get; set; }
        public DateTime Date { get; set; }
        public string Description { get; set; }
        // Files that are still offered as the current ones of the mod
        public bool Current => Category is "MAIN" or "UPDATE" or "OPTIONAL" or "MISCELLANEOUS";
    }

    public class NexusAccount
    {
        public string Name { get; set; }
        public bool Premium { get; set; }
    }

    // What an nxm:// link of the "Mod Manager Download" button of nexusmods.com carries
    public class NxmLink
    {
        public string Game { get; set; }
        public long ModId { get; set; }
        public long FileId { get; set; }
        public string Key { get; set; }
        public long Expires { get; set; }
    }

    public class NexusException : Exception
    {
        public HttpStatusCode? Status { get; }
        public NexusException(string message, HttpStatusCode? status = null) : base(message) => Status = status;
    }

    // Nexus Mods: the public GraphQL API (v2) to browse mods and their files without an account, and the API v1 with
    // the user's personal API key to get download links (Premium accounts directly, free ones through the nxm:// link)
    public static class NexusApi
    {
        public const string GameDomain = "dragonballsparkingzero";
        public const long GameId = 6892;
        public const string SiteUrl = "https://www.nexusmods.com/" + GameDomain;
        public const string ApiKeyPage = "https://www.nexusmods.com/settings/api-keys";
        private const string GraphQl = "https://api.nexusmods.com/v2/graphql";
        private const string V1 = "https://api.nexusmods.com/v1";
        public const int PerPage = 20;

        public static readonly HttpClient Client = CreateClient();

        private static HttpClient CreateClient()
        {
            var client = new HttpClient { Timeout = TimeSpan.FromSeconds(30) };
            client.DefaultRequestHeaders.UserAgent.ParseAdd($"MajinUnverum/{App.Version}");
            client.DefaultRequestHeaders.Add("Application-Name", "Majin Unverum");
            client.DefaultRequestHeaders.Add("Application-Version", App.Version);
            return client;
        }

        public static string ModUrl(long id) => $"{SiteUrl}/mods/{id}";
        public static string FilesUrl(long id) => $"{ModUrl(id)}?tab=files";
        // The page of a file with the "slow download" for free accounts, which then opens the nxm:// link
        public static string ManagerDownloadUrl(long modId, long fileId) => $"{ModUrl(modId)}?tab=files&file_id={fileId}&nmm=1";

        public static bool TryParseModUrl(string url, out long id)
        {
            id = 0;
            if (string.IsNullOrWhiteSpace(url))
                return false;
            var match = Regex.Match(url.Trim(), @"^(https?://)?(www\.)?nexusmods\.com/" + GameDomain + @"/mods/(\d+)", RegexOptions.IgnoreCase);
            return match.Success && long.TryParse(match.Groups[3].Value, out id);
        }

        // nxm://dragonballsparkingzero/mods/630/files/1234?key=...&expires=...&user_id=...
        public static bool TryParseNxm(string line, out NxmLink link)
        {
            link = null;
            if (string.IsNullOrWhiteSpace(line))
                return false;
            var match = Regex.Match(line.Trim().Trim('"'), @"^nxm://([^/]+)/mods/(\d+)/files/(\d+)(\?(.*))?$", RegexOptions.IgnoreCase);
            if (!match.Success)
                return false;
            var query = (match.Groups[5].Value ?? string.Empty).Split('&', StringSplitOptions.RemoveEmptyEntries)
                .Select(p => p.Split('=', 2)).Where(p => p.Length == 2)
                .GroupBy(p => p[0], StringComparer.OrdinalIgnoreCase).ToDictionary(g => g.Key, g => Uri.UnescapeDataString(g.First()[1]), StringComparer.OrdinalIgnoreCase);
            link = new NxmLink
            {
                Game = match.Groups[1].Value,
                ModId = long.Parse(match.Groups[2].Value),
                FileId = long.Parse(match.Groups[3].Value),
                Key = query.GetValueOrDefault("key"),
                Expires = long.TryParse(query.GetValueOrDefault("expires"), out var expires) ? expires : 0
            };
            return true;
        }

        public static bool IsNxm(string line) => line != null && line.Trim().Trim('"').StartsWith("nxm://", StringComparison.OrdinalIgnoreCase);

        // ---------- The user's API key, kept encrypted for the Windows user ----------

        public static string ApiKey
        {
            get
            {
                var stored = Global.config?.NexusKey;
                if (string.IsNullOrEmpty(stored))
                    return null;
                try
                {
                    return Encoding.UTF8.GetString(ProtectedData.Unprotect(Convert.FromBase64String(stored), Entropy, DataProtectionScope.CurrentUser));
                }
                catch
                {
                    return null;
                }
            }
            set
            {
                Global.config.NexusKey = string.IsNullOrWhiteSpace(value) ? null
                    : Convert.ToBase64String(ProtectedData.Protect(Encoding.UTF8.GetBytes(value.Trim()), Entropy, DataProtectionScope.CurrentUser));
            }
        }
        private static readonly byte[] Entropy = Encoding.UTF8.GetBytes("MajinUnverum.Nexus");
        public static bool HasKey => !string.IsNullOrEmpty(ApiKey);

        // ---------- GraphQL (no account needed) ----------

        private const string ModFields = "modId name summary version author pictureUrl thumbnailUrl updatedAt createdAt downloads endorsements adultContent status";

        private static async Task<JsonNode> Query(string query, object variables)
        {
            var body = JsonSerializer.Serialize(new { query, variables });
            using var content = new StringContent(body, Encoding.UTF8, "application/json");
            using var response = await Client.PostAsync(GraphQl, content);
            var text = await response.Content.ReadAsStringAsync();
            if (!response.IsSuccessStatusCode)
                throw new NexusException(Loc.T("Nexus.HttpError", (int)response.StatusCode), response.StatusCode);
            var json = JsonNode.Parse(text);
            if (json?["errors"] is JsonArray errors && errors.Count > 0 && json["data"] == null)
                throw new NexusException(errors[0]?["message"]?.GetValue<string>() ?? "GraphQL");
            return json?["data"];
        }

        private static NexusMod ReadMod(JsonNode node) => node == null ? null : new NexusMod
        {
            Id = node["modId"]?.GetValue<long>() ?? 0,
            Name = node["name"]?.GetValue<string>(),
            Summary = node["summary"]?.GetValue<string>(),
            Version = node["version"]?.GetValue<string>(),
            Author = node["author"]?.GetValue<string>(),
            Picture = Url(node["pictureUrl"]),
            Thumbnail = Url(node["thumbnailUrl"]) ?? Url(node["pictureUrl"]),
            Updated = Date(node["updatedAt"]),
            Created = Date(node["createdAt"]),
            Downloads = node["downloads"]?.GetValue<long>() ?? 0,
            Endorsements = node["endorsements"]?.GetValue<long>() ?? 0,
            Adult = node["adultContent"]?.GetValue<bool>() ?? false,
            Status = node["status"]?.GetValue<string>()
        };

        private static Uri Url(JsonNode node) => node?.GetValue<string>() is { Length: > 0 } text && Uri.TryCreate(text, UriKind.Absolute, out var uri) ? uri : null;
        private static DateTime? Date(JsonNode node) =>
            node?.GetValue<string>() is { Length: > 0 } text && DateTime.TryParse(text, System.Globalization.CultureInfo.InvariantCulture,
                System.Globalization.DateTimeStyles.AdjustToUniversal | System.Globalization.DateTimeStyles.AssumeUniversal, out var date) ? date : null;

        // A page of the mods of the game, in an order, optionally only the ones with a name like the search
        public static async Task<(List<NexusMod> Mods, int Total)> Browse(NexusSort sort, string search, int page, bool adult)
        {
            var sortField = sort switch
            {
                NexusSort.Newest => "createdAt",
                NexusSort.MostDownloaded => "downloads",
                NexusSort.MostEndorsed => "endorsements",
                _ => "updatedAt"
            };
            var filter = new JsonObject { ["gameDomainName"] = new JsonArray(new JsonObject { ["value"] = GameDomain }) };
            if (!string.IsNullOrWhiteSpace(search))
                filter["name"] = new JsonArray(new JsonObject { ["value"] = search.Trim(), ["op"] = "WILDCARD" });
            if (!adult)
                filter["adultContent"] = new JsonArray(new JsonObject { ["value"] = false });
            var query = "query Browse($filter: ModsFilter, $sort: [ModsSort!], $offset: Int, $count: Int) { mods(filter: $filter, sort: $sort, offset: $offset, count: $count) { totalCount nodes { " + ModFields + " } } }";
            var data = await Query(query, new
            {
                filter,
                sort = new JsonArray(new JsonObject { [sortField] = new JsonObject { ["direction"] = "DESC" } }),
                offset = Math.Max(0, page - 1) * PerPage,
                count = PerPage
            });
            var mods = (data?["mods"]?["nodes"] as JsonArray ?? new JsonArray()).Select(ReadMod).Where(m => m != null).ToList();
            return (mods, data?["mods"]?["totalCount"]?.GetValue<int>() ?? mods.Count);
        }

        // Several mods at once (update checks), unknown ids are left out
        public static async Task<List<NexusMod>> GetMods(IEnumerable<long> ids)
        {
            var result = new List<NexusMod>();
            foreach (var chunk in ids.Distinct().Chunk(50))
            {
                var query = "query Mods($ids: [CompositeDomainWithIdInput!]!) { legacyModsByDomain(ids: $ids) { nodes { " + ModFields + " } } }";
                var data = await Query(query, new { ids = chunk.Select(id => new { gameDomain = GameDomain, modId = id }).ToArray() });
                result.AddRange((data?["legacyModsByDomain"]?["nodes"] as JsonArray ?? new JsonArray()).Select(ReadMod).Where(m => m != null));
            }
            return result;
        }

        public static async Task<NexusMod> GetMod(long id) => (await GetMods(new[] { id })).FirstOrDefault();

        // Files of a mod, newest first
        public static async Task<List<NexusFile>> GetFiles(long modId)
        {
            var query = "query Files($modId: ID!, $gameId: ID!) { modFiles(modId: $modId, gameId: $gameId) { fileId name version category size sizeInBytes date description } }";
            var data = await Query(query, new { modId = modId.ToString(), gameId = GameId.ToString() });
            return (data?["modFiles"] as JsonArray ?? new JsonArray()).Where(n => n != null).Select(n => new NexusFile
            {
                Id = n["fileId"]?.GetValue<long>() ?? 0,
                ModId = modId,
                Name = n["name"]?.GetValue<string>(),
                Version = n["version"]?.GetValue<string>(),
                Category = n["category"]?.GetValue<string>()?.ToUpperInvariant(),
                Size = long.TryParse(n["sizeInBytes"]?.ToString(), out var bytes) ? bytes : (n["size"]?.GetValue<long>() ?? 0) * 1024,
                Date = DateTimeOffset.FromUnixTimeSeconds(n["date"]?.GetValue<long>() ?? 0).UtcDateTime,
                Description = n["description"]?.GetValue<string>()
            }).OrderByDescending(f => f.Date).ToList();
        }

        // ---------- API v1 (personal API key) ----------

        private static HttpRequestMessage V1Request(string path, string key)
        {
            var request = new HttpRequestMessage(HttpMethod.Get, V1 + path);
            request.Headers.Add("apikey", key);
            request.Headers.Accept.ParseAdd("application/json");
            return request;
        }

        public static async Task<NexusAccount> Validate(string key)
        {
            using var request = V1Request("/users/validate.json", key);
            using var response = await Client.SendAsync(request);
            if (response.StatusCode == HttpStatusCode.Unauthorized)
                throw new NexusException(Loc.T("Nexus.KeyInvalid"), response.StatusCode);
            if (!response.IsSuccessStatusCode)
                throw new NexusException(Loc.T("Nexus.HttpError", (int)response.StatusCode), response.StatusCode);
            var json = JsonNode.Parse(await response.Content.ReadAsStringAsync());
            return new NexusAccount
            {
                Name = json?["name"]?.GetValue<string>(),
                Premium = (json?["is_premium"]?.GetValue<bool>() ?? false) || (json?["is_premium?"]?.GetValue<bool>() ?? false)
            };
        }

        // The address to download a file from: Premium accounts get it directly, free ones need the key and expiry
        // of the nxm:// link the website gives after its "slow download"
        public static async Task<string> DownloadLink(long modId, long fileId, string key, NxmLink nxm = null)
        {
            var path = $"/games/{GameDomain}/mods/{modId}/files/{fileId}/download_link.json";
            if (nxm?.Key != null)
                path += $"?key={Uri.EscapeDataString(nxm.Key)}&expires={nxm.Expires}";
            using var request = V1Request(path, key);
            using var response = await Client.SendAsync(request);
            var text = await response.Content.ReadAsStringAsync();
            if (response.StatusCode == HttpStatusCode.Unauthorized)
                throw new NexusException(Loc.T("Nexus.KeyInvalid"), response.StatusCode);
            if (response.StatusCode == HttpStatusCode.Forbidden)
                throw new NexusException(nxm == null ? Loc.T("Nexus.NeedsPremium") : Loc.T("Nexus.LinkExpired"), response.StatusCode);
            if (response.StatusCode == HttpStatusCode.Gone || response.StatusCode == HttpStatusCode.NotFound)
                throw new NexusException(Loc.T("Nexus.FileGone"), response.StatusCode);
            if (!response.IsSuccessStatusCode)
                throw new NexusException(Loc.T("Nexus.HttpError", (int)response.StatusCode), response.StatusCode);
            var links = JsonNode.Parse(text) as JsonArray;
            var uri = links?.Select(l => l?["URI"]?.GetValue<string>()).FirstOrDefault(u => !string.IsNullOrEmpty(u));
            return uri ?? throw new NexusException(Loc.T("Nexus.NoLink"));
        }

        // ---------- Files downloaded by hand from the website ----------

        // Names nexusmods.com gives to downloads: "SpiritShelter 1553 1 2026-10-14T02-53Z IckekzU7w.rar" (now)
        // and "RenoDX for DBZ Sparking Zero-512-3-1-0-1759909888.7z" (before)
        public static bool TryParseDownloadName(string fileName, out long modId)
        {
            modId = 0;
            var name = System.IO.Path.GetFileNameWithoutExtension(fileName ?? string.Empty);
            var now = Regex.Match(name, @"^.+? (\d+) \S+ \d{4}-\d{2}-\d{2}T\d{2}-\d{2}Z [A-Za-z0-9]{6,12}$");
            if (now.Success)
                return long.TryParse(now.Groups[1].Value, out modId);
            var before = Regex.Match(name, @"^.+?-(\d+)-[0-9a-zA-Z.\-]*-?(\d{10})$");
            return before.Success && long.TryParse(before.Groups[1].Value, out modId);
        }

        // "SpiritShelter 1553 1 2026-10-14T02-53Z IckekzU7w.rar" -> "SpiritShelter", null for other names
        public static string NameOfDownload(string fileName)
        {
            var name = System.IO.Path.GetFileNameWithoutExtension(fileName ?? string.Empty);
            var now = Regex.Match(name, @"^(.+?) \d+ \S+ \d{4}-\d{2}-\d{2}T\d{2}-\d{2}Z [A-Za-z0-9]{6,12}$");
            if (now.Success)
                return now.Groups[1].Value.Trim();
            var before = Regex.Match(name, @"^(.+?)-\d+-[0-9a-zA-Z.\-]*-?\d{10}$");
            return before.Success ? before.Groups[1].Value.Trim() : null;
        }
    }
}
