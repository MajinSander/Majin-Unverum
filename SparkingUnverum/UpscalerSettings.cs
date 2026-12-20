using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;

namespace SparkingUnverum
{
    // Settings of fakekey2k's Upscaler (DBSZ Upscaler, Nexus Mods 1551) and of the game values it depends on.
    // The upscaler is a dxgi.dll next to the game with its files in Win64\Upscaler; it keeps its choices in
    // Upscaler\Upscaler.ini. Its render resolution follows the game's own resolution scale (sg.ResolutionQuality in
    // GameUserSettings.ini), and the frame limit of the game (FrameRateLimit) lives in the same file.
    // Majin Unverum never installs the upscaler: it only reads and writes these values, with the game closed
    public static class UpscalerSettings
    {
        public const string ModName = "fakekey2k's Upscaler";
        public const string ModUrl = "https://www.nexusmods.com/dragonballsparkingzero/mods/1551";
        // Remove CA - Unlock FPS (Gantz79): its "Unlock FPS" files take the game's 60 FPS cap away
        public const string UnlockFpsUrl = "https://www.nexusmods.com/dragonballsparkingzero/mods/30?tab=files";
        public const string FolderName = "Upscaler";
        public const string IniName = "Upscaler.ini";
        private const string Section = "Upscaler";

        // Resolution scale: the upscaler picks its mode from it (README of 1.4.0)
        public const int MinScale = 50;
        public const int MaxScale = 150;
        public const int DlaaScale = 100;
        public const int QualityScale = 67;
        public const int BalancedScale = 58;
        public const int PerformanceScale = 50;

        // DLSS render presets as the upscaler numbers them
        public static readonly int[] RenderPresets = { 0, 11, 13, 12, 10, 6, 5 };
        public static readonly int[] FsrVersions = { 0, 3, 4 };
        // Frame limits offered, 0 = no limit
        public static readonly int[] FrameLimits = { 30, 60, 120, 144, 165, 240, 0 };

        public enum DlssMode { Supersampling, Dlaa, Quality, Balanced, Performance, BelowPerformance }
        public enum FpsCap { Unknown, Unlocked, Locked, Mixed }

        public class Values
        {
            public bool Enabled { get; set; } = true;
            public int Upscaler { get; set; }          // 0 = DLSS, 1 = FSR
            public int RenderPreset { get; set; }      // 0 = Default
            public int FsrVersion { get; set; }        // 0 = Default
            public bool Fsr4ForceInt8 { get; set; }
            public int MotionVectors { get; set; }     // 0 = Velocity + Camera
            public bool FrameGen { get; set; }
            public int FrameGenBackend { get; set; }   // 0 = DLSS-G, 1 = FSR FG 3
        }

        public class GameValues
        {
            public int Scale { get; set; } = DlaaScale;
            public int FrameLimit { get; set; } = 60;  // 0 = no limit
            public int Width { get; set; }
            public int Height { get; set; }
            public int AntiAliasing { get; set; } = -1; // the game's own option, -1 when unknown
        }

        // GameUserSettings.ini of the game, a property so the tests never touch the real one
        public static string GameUserSettingsPath { get; set; } = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "SparkingZERO", "Saved", "Config", "Windows", "GameUserSettings.ini");

        public static string FolderPath(GamePaths paths) => Path.Combine(paths.Win64, FolderName);
        public static string IniPath(GamePaths paths) => Path.Combine(FolderPath(paths), IniName);
        public static string DllPath(GamePaths paths) => Path.Combine(paths.Win64, "dxgi.dll");

        // The upscaler is in the game: its dxgi.dll (by its own name) or its folder with DLSS/Streamline/FSR files
        public static bool IsInstalled(GamePaths paths)
        {
            if (paths == null)
                return false;
            if (File.Exists(IniPath(paths)))
                return true;
            var folder = FolderPath(paths);
            return Directory.Exists(folder) && (File.Exists(Path.Combine(folder, "nvngx_dlss.dll")) || File.Exists(Path.Combine(folder, "sl.interposer.dll"))
                || File.Exists(Path.Combine(folder, "amd_fidelityfx_upscaler_dx12.dll"))) && IsOurDll(DllPath(paths));
        }

        private static bool IsOurDll(string dll)
        {
            try
            {
                if (!File.Exists(dll))
                    return false;
                var info = System.Diagnostics.FileVersionInfo.GetVersionInfo(dll);
                return (info.ProductName ?? "").Contains("Upscaler", StringComparison.OrdinalIgnoreCase)
                    || (info.FileDescription ?? "").Contains("Upscaler", StringComparison.OrdinalIgnoreCase);
            }
            catch
            {
                return false;
            }
        }

        // "fakekey2k's Upscaler 1.4.0" when the dll says so, null otherwise
        public static string InstalledName(GamePaths paths)
        {
            try
            {
                var dll = DllPath(paths);
                if (!File.Exists(dll))
                    return null;
                var info = System.Diagnostics.FileVersionInfo.GetVersionInfo(dll);
                var name = info.ProductName ?? info.FileDescription;
                if (string.IsNullOrEmpty(name) || !name.Contains("Upscaler", StringComparison.OrdinalIgnoreCase))
                    return null;
                var cut = name.IndexOf(" for ", StringComparison.OrdinalIgnoreCase);
                return (cut > 0 ? name[..cut] : name) + (string.IsNullOrEmpty(info.FileVersion) ? "" : " " + info.FileVersion);
            }
            catch
            {
                return null;
            }
        }

        public static Values Read(GamePaths paths)
        {
            var values = new Values();
            var lines = ReadLines(IniPath(paths));
            values.Enabled = Int(lines, Section, "EnableUpscaler", 1) != 0;
            values.Upscaler = Int(lines, Section, "Upscaler", 0) == 1 ? 1 : 0;
            values.RenderPreset = Known(Int(lines, Section, "RenderPreset", 0), RenderPresets);
            values.FsrVersion = Known(Int(lines, Section, "FsrVersion", 0), FsrVersions);
            values.Fsr4ForceInt8 = Int(lines, Section, "Fsr4ForceInt8", 0) != 0;
            values.MotionVectors = Math.Clamp(Int(lines, Section, "MotionVectors", 0), 0, 2);
            values.FrameGen = Int(lines, Section, "EnableFrameGen", 0) != 0;
            values.FrameGenBackend = Int(lines, Section, "FrameGenBackend", 0) == 1 ? 1 : 0;
            return values;
        }

        // Changes only these keys, the upscaler's comments and anything else in the ini stay
        public static void Write(GamePaths paths, Values values)
        {
            var lines = ReadLines(IniPath(paths));
            Set(lines, Section, "EnableUpscaler", values.Enabled ? "1" : "0");
            Set(lines, Section, "Upscaler", values.Upscaler == 1 ? "1" : "0");
            Set(lines, Section, "RenderPreset", Known(values.RenderPreset, RenderPresets).ToString(CultureInfo.InvariantCulture));
            Set(lines, Section, "FsrVersion", Known(values.FsrVersion, FsrVersions).ToString(CultureInfo.InvariantCulture));
            Set(lines, Section, "Fsr4ForceInt8", values.Fsr4ForceInt8 ? "1" : "0");
            Set(lines, Section, "MotionVectors", Math.Clamp(values.MotionVectors, 0, 2).ToString(CultureInfo.InvariantCulture));
            Set(lines, Section, "EnableFrameGen", values.FrameGen ? "1" : "0");
            Set(lines, Section, "FrameGenBackend", values.FrameGenBackend == 1 ? "1" : "0");
            Directory.CreateDirectory(FolderPath(paths));
            Save(IniPath(paths), lines);
        }

        public static GameValues ReadGame()
        {
            var game = new GameValues();
            var lines = ReadLines(GameUserSettingsPath);
            game.Scale = Math.Clamp(Int(lines, "ScalabilityGroups", "sg.ResolutionQuality", DlaaScale), MinScale, MaxScale);
            var limit = Number(lines, "/Script/SS.SSGameUserSettings", "FrameRateLimit", 60);
            game.FrameLimit = limit <= 0 ? 0 : (int)Math.Round(limit);
            game.Width = Int(lines, "/Script/SS.SSGameUserSettings", "ResolutionSizeX", 0);
            game.Height = Int(lines, "/Script/SS.SSGameUserSettings", "ResolutionSizeY", 0);
            game.AntiAliasing = Int(lines, "/Script/SS.SSGameUserSettings", "Option_AntiAliasingQuality", -1);
            return game;
        }

        // Only the resolution scale and the frame limit, the rest of the game's settings stay as the game wrote them
        public static void WriteGame(int scale, int frameLimit)
        {
            var lines = ReadLines(GameUserSettingsPath);
            Set(lines, "ScalabilityGroups", "sg.ResolutionQuality", Math.Clamp(scale, MinScale, MaxScale).ToString(CultureInfo.InvariantCulture));
            Set(lines, "/Script/SS.SSGameUserSettings", "FrameRateLimit", Math.Max(frameLimit, 0).ToString("0.000000", CultureInfo.InvariantCulture));
            Directory.CreateDirectory(Path.GetDirectoryName(GameUserSettingsPath));
            Save(GameUserSettingsPath, lines);
        }

        public static bool HasGameSettings => File.Exists(GameUserSettingsPath);

        // DLSS mode the upscaler uses at a resolution scale
        public static DlssMode Mode(int scale) => scale > 100 ? DlssMode.Supersampling
            : scale == 100 ? DlssMode.Dlaa
            : scale >= 67 ? DlssMode.Quality
            : scale >= 58 ? DlssMode.Balanced
            : scale >= 50 ? DlssMode.Performance
            : DlssMode.BelowPerformance;

        public static (int Width, int Height) RenderSize(int width, int height, int scale) =>
            ((int)Math.Round(width * Math.Min(scale, 100) / 100.0), (int)Math.Round(height * Math.Min(scale, 100) / 100.0));

        // Pulled to the presets of the DLSS modes when close to them
        public static int Snap(double value)
        {
            foreach (var preset in new[] { PerformanceScale, BalancedScale, QualityScale, DlaaScale })
                if (Math.Abs(value - preset) <= 2)
                    return preset;
            return (int)Math.Round(value);
        }

        // Whether the mods in the game keep the 60 FPS cap: a config pak (DefaultEngine.ini) says bUseFixedFrameRate.
        // Only small paks are read, the ones that carry an ini; names are the mod folders inside ~mods
        public static (FpsCap Cap, List<string> Unlocking, List<string> Locking) CheckFpsCap(GamePaths paths)
        {
            var unlocking = new List<string>();
            var locking = new List<string>();
            if (paths != null && Directory.Exists(paths.TildeMods))
            {
                var on = Encoding.ASCII.GetBytes("bUseFixedFrameRate=False");
                var off = Encoding.ASCII.GetBytes("bUseFixedFrameRate=True");
                foreach (var pak in Directory.EnumerateFiles(paths.TildeMods, "*.pak", SearchOption.AllDirectories))
                {
                    try
                    {
                        if (new FileInfo(pak).Length > 4 * 1024 * 1024)
                            continue;
                        var bytes = File.ReadAllBytes(pak);
                        var name = ModFolderName(paths, pak);
                        if (IndexOfIgnoreCase(bytes, on) >= 0)
                            unlocking.Add(name);
                        else if (IndexOfIgnoreCase(bytes, off) >= 0)
                            locking.Add(name);
                    }
                    catch { }
                }
            }
            var cap = unlocking.Count > 0 && locking.Count > 0 ? FpsCap.Mixed
                : unlocking.Count > 0 ? FpsCap.Unlocked
                : locking.Count > 0 ? FpsCap.Locked
                : FpsCap.Unknown;
            return (cap, unlocking.Distinct().ToList(), locking.Distinct().ToList());
        }

        // ~mods\a\<mod>\file.pak -> <mod>; a pak right in ~mods (or its letter folder) goes by its own name
        private static string ModFolderName(GamePaths paths, string pak)
        {
            var parts = Path.GetRelativePath(paths.TildeMods, pak).Split(Path.DirectorySeparatorChar);
            if (parts.Length >= 3 && parts[0].Length == 1)
                return parts[1];
            if (parts.Length >= 2 && parts[0].Length > 1)
                return parts[0];
            return Path.GetFileNameWithoutExtension(pak);
        }

        private static int IndexOfIgnoreCase(byte[] bytes, byte[] text)
        {
            for (int i = 0; i + text.Length <= bytes.Length; i++)
            {
                int j = 0;
                while (j < text.Length && char.ToLowerInvariant((char)bytes[i + j]) == char.ToLowerInvariant((char)text[j]))
                    j++;
                if (j == text.Length)
                    return i;
            }
            return -1;
        }

        // ---------- ini helpers: section aware, comments and unknown lines kept ----------

        private static List<string> ReadLines(string path)
        {
            try
            {
                return File.Exists(path) ? File.ReadAllLines(path).ToList() : new List<string>();
            }
            catch
            {
                return new List<string>();
            }
        }

        private static void Save(string path, List<string> lines)
        {
            var temp = path + ".tmp";
            File.WriteAllText(temp, string.Join("\r\n", lines) + "\r\n");
            File.Move(temp, path, true);
        }

        private static bool IsSection(string line, out string name)
        {
            var trimmed = line.Trim();
            name = trimmed.Length > 2 && trimmed[0] == '[' && trimmed[^1] == ']' ? trimmed[1..^1] : null;
            return name != null;
        }

        private static bool IsKey(string line, string key)
        {
            var equals = line.IndexOf('=');
            var trimmed = line.TrimStart();
            return equals > 0 && !trimmed.StartsWith(";") && !trimmed.StartsWith("#") && line[..equals].Trim().Equals(key, StringComparison.OrdinalIgnoreCase);
        }

        // Value of a key in a section (the first one), null when missing
        private static string Get(List<string> lines, string section, string key)
        {
            string current = null;
            foreach (var line in lines)
            {
                if (IsSection(line, out var name))
                    current = name;
                else if (string.Equals(current, section, StringComparison.OrdinalIgnoreCase) && IsKey(line, key))
                {
                    var text = line[(line.IndexOf('=') + 1)..];
                    var comment = text.IndexOf(';');
                    return (comment >= 0 ? text[..comment] : text).Trim();
                }
            }
            return null;
        }

        private static int Int(List<string> lines, string section, string key, int fallback) =>
            (int)Math.Round(Number(lines, section, key, fallback));

        private static double Number(List<string> lines, string section, string key, double fallback)
        {
            var text = Get(lines, section, key);
            return text != null && double.TryParse(text.Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out var value) ? value : fallback;
        }

        private static int Known(int value, int[] known) => known.Contains(value) ? value : 0;

        // Replaces the key in its section, adds it at the end of the section, or adds the section at the end
        private static void Set(List<string> lines, string section, string key, string value)
        {
            string current = null;
            int sectionStart = -1, sectionEnd = -1;
            for (int i = 0; i < lines.Count; i++)
            {
                if (IsSection(lines[i], out var name))
                {
                    if (sectionStart >= 0 && sectionEnd < 0)
                        sectionEnd = i;
                    current = name;
                    if (sectionStart < 0 && name.Equals(section, StringComparison.OrdinalIgnoreCase))
                        sectionStart = i;
                }
                else if (string.Equals(current, section, StringComparison.OrdinalIgnoreCase) && IsKey(lines[i], key))
                {
                    lines[i] = $"{key}={value}";
                    return;
                }
            }
            if (sectionStart < 0)
            {
                if (lines.Count > 0 && lines[^1].Trim().Length > 0)
                    lines.Add("");
                lines.Add($"[{section}]");
                lines.Add($"{key}={value}");
                return;
            }
            if (sectionEnd < 0)
                sectionEnd = lines.Count;
            // After the last non-empty line of the section, so the blank line before the next section stays
            var insert = sectionEnd;
            while (insert > sectionStart + 1 && lines[insert - 1].Trim().Length == 0)
                insert--;
            lines.Insert(insert, $"{key}={value}");
        }
    }
}
