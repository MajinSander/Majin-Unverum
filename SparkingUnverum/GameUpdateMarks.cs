using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;

namespace SparkingUnverum
{
    public enum CompatMark
    {
        None,
        // Published or updated on GameBanana after the last update of the game
        NewerThanGame,
        // The user checked that it works with this version of the game
        Verified
    }

    // Marks in the mod list after an update of the game: mods newer than it and the ones the user checked by hand
    public static class GameUpdateMarks
    {
        // Date read from the game install, refreshed with the sizes of the mods
        public static DateTime? Detected { get; private set; }

        // The date the user typed wins over the detected one
        public static DateTime? GameUpdate => Global.config?.GameUpdateDate is DateTime manual ? AsUtc(manual) : Detected;

        public static DateTime AsUtc(DateTime date) =>
            date.Kind == DateTimeKind.Local ? date.ToUniversalTime() : DateTime.SpecifyKind(date, DateTimeKind.Utc);

        public static void Refresh() => Detected = Detect(GamePaths.Current);

        // Steam writes when it last updated the game in appmanifest_<id>.acf ("LastUpdated", Unix time).
        // Without it (a copy outside Steam), the newest file of the game itself
        public static DateTime? Detect(GamePaths paths)
        {
            if (paths == null || !Directory.Exists(paths.Root))
                return null;
            try
            {
                var steamapps = Path.GetDirectoryName(Path.GetDirectoryName(paths.Root));
                if (steamapps != null)
                {
                    var manifest = Path.Combine(steamapps, $"appmanifest_{SparkingGame.SteamAppId}.acf");
                    if (File.Exists(manifest) && ReadLastUpdated(File.ReadAllText(manifest)) is DateTime fromSteam)
                        return fromSteam;
                }
            }
            catch { }
            try
            {
                var files = new List<string>();
                if (Directory.Exists(paths.Paks))
                    // Only the paks of the game, never ~mods or LogicMods
                    files.AddRange(Directory.GetFiles(paths.Paks).Where(f => f.EndsWith(".pak", StringComparison.OrdinalIgnoreCase)
                        || f.EndsWith(".utoc", StringComparison.OrdinalIgnoreCase) || f.EndsWith(".ucas", StringComparison.OrdinalIgnoreCase)));
                var shipping = Path.Combine(paths.Win64, "SparkingZERO-Win64-Shipping.exe");
                if (File.Exists(shipping))
                    files.Add(shipping);
                if (files.Count > 0)
                    return files.Max(f => File.GetLastWriteTimeUtc(f));
            }
            catch { }
            return null;
        }

        public static DateTime? ReadLastUpdated(string acf)
        {
            var match = Regex.Match(acf ?? string.Empty, "\"LastUpdated\"\\s+\"(\\d+)\"");
            if (!match.Success || !long.TryParse(match.Groups[1].Value, out var seconds) || seconds <= 0)
                return null;
            return DateTimeOffset.FromUnixTimeSeconds(seconds).UtcDateTime;
        }

        // lastUpdate: date of the GameBanana page in mod.json, installed: when Majin Unverum extracted it
        public static CompatMark Get(string name, DateTime? lastUpdate, DateTime? installed)
        {
            var config = Global.config;
            if (name == null || config == null)
                return CompatMark.None;
            var game = GameUpdate;
            // A check made before the last update of the game says nothing about this version
            if (config.VerifiedMods != null && config.VerifiedMods.TryGetValue(name, out var verified) && (game == null || AsUtc(verified) >= game))
                return CompatMark.Verified;
            if (game == null || lastUpdate == null || AsUtc(lastUpdate.Value) <= game)
                return CompatMark.None;
            // After "remove all marks" only mods installed later are marked again, until the next update of the game
            if (config.MarksClearedAt is DateTime cleared && AsUtc(cleared) >= game && (installed == null || AsUtc(installed.Value) <= AsUtc(cleared)))
                return CompatMark.None;
            return CompatMark.NewerThanGame;
        }

        public static CompatMark Get(string name) => Get(name, ModInfo.LastUpdate(name), ModInfo.Installed(name));

        // Short date in the language of the program, in the time zone of the PC
        public static string FormatDate(DateTime date) =>
            AsUtc(date).ToLocalTime().ToString("d", new System.Globalization.CultureInfo(Loc.Language == "es" ? "es-ES" : "en-US"));

        public static string Tooltip(string name, CompatMark mark) => mark switch
        {
            CompatMark.Verified => Loc.T("Marks.VerifiedTooltip", FormatDate(Global.config.VerifiedMods[name])),
            CompatMark.NewerThanGame => Loc.T("Marks.NewerTooltip", FormatDate(GameUpdate.Value)),
            _ => null
        };

        // Text of the prompt: empty = read it from Steam again
        public static bool TryParseDate(string text, out DateTime? date)
        {
            date = null;
            if (string.IsNullOrWhiteSpace(text))
                return true;
            var culture = new System.Globalization.CultureInfo(Loc.Language == "es" ? "es-ES" : "en-US");
            if (!DateTime.TryParse(text.Trim(), culture, System.Globalization.DateTimeStyles.AssumeLocal, out var parsed)
                && !DateTime.TryParse(text.Trim(), System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.AssumeLocal, out parsed))
                return false;
            if (parsed.Year < 2024 || parsed > DateTime.Now.AddDays(1))
                return false;
            date = parsed.ToUniversalTime();
            return true;
        }

        public static void SetVerified(string name, bool verified)
        {
            Global.config.VerifiedMods ??= new(StringComparer.OrdinalIgnoreCase);
            if (verified)
                Global.config.VerifiedMods[name] = DateTime.UtcNow;
            else
                Global.config.VerifiedMods.Remove(name);
        }

        public static void ClearAll()
        {
            Global.config.VerifiedMods?.Clear();
            Global.config.MarksClearedAt = DateTime.UtcNow;
        }

        public static void RenameMod(string oldName, string newName)
        {
            var seals = Global.config?.VerifiedMods;
            if (seals != null && seals.Remove(oldName, out var date))
                seals[newName] = date;
        }
    }
}
