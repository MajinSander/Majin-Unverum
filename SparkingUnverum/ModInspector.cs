using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace SparkingUnverum
{
    // What a folder about to become a mod holds: things Majin Unverum puts in the game, and things it never will
    // (ReShade, DLSS/FSR upscalers, dll injectors) because they go next to the game's exe by hand
    public enum ModContentKind
    {
        Mod,        // only things the build installs
        Mixed,      // a mod with ReShade/upscaler/dll files next to it: the mod part is installed, the rest is left out
        Injector,   // only ReShade/upscaler/dll files: not a mod
        Empty       // nothing the build knows how to install
    }

    public enum InjectorKind { ReShade, Upscaler, Dll }

    public class ModContent
    {
        public ModContentKind Kind { get; set; }
        public bool ReShade { get; set; }
        public bool Upscaler { get; set; }
        // Relative paths of the files the build will leave out, with what they are
        public List<(string Path, InjectorKind Kind)> Injector { get; } = new();
        public int ModFiles { get; set; }
    }

    public static class ModInspector
    {
        // Names a game loads as if they were Windows' own: a dll with one of these names is an injector
        private static readonly HashSet<string> ProxyDlls = new(StringComparer.OrdinalIgnoreCase)
        {
            "dxgi.dll", "d3d9.dll", "d3d10.dll", "d3d11.dll", "d3d12.dll", "dinput8.dll", "winmm.dll", "version.dll", "dsound.dll",
            "xinput1_3.dll", "xinput1_4.dll", "winhttp.dll", "wininet.dll", "bink2w64.dll"
        };
        private static readonly HashSet<string> ReShadeFiles = new(StringComparer.OrdinalIgnoreCase)
        {
            "ReShade.ini", "ReShade64.dll", "ReShade32.dll", "ReShadePreset.ini", "ReShade.log", "ReShade64.json"
        };
        private static readonly string[] ReShadeFolders = { "reshade-shaders", "reshade-presets", "reshade-addons" };
        private static readonly string[] ReShadeExtensions = { ".fx", ".fxh", ".addon", ".addon64", ".addon32" };
        private static readonly HashSet<string> UpscalerFiles = new(StringComparer.OrdinalIgnoreCase)
        {
            "nvngx_dlss.dll", "nvngx_dlssg.dll", "nvngx_dlssd.dll", "nvngx.dll", "nvngx.ini", "libxess.dll", "libxess_dx11.dll", "libxess_fg.dll",
            "OptiScaler.ini", "OptiScaler.dll", "nvapi64.dll", "fakenvapi.ini", "dlssg_to_fsr3_amd_is_better.dll"
        };
        private static readonly string[] UpscalerPrefixes = { "sl.", "amd_fidelityfx_", "ffx_", "nvngx_" };
        // What the build places in the game (see ModLoader.Build)
        private static readonly string[] LooseAssetExtensions = { ".usm", ".mp4", ".bmp", ".awb" };
        // UE4SS itself: Majin Unverum installs its own copy, so these are neither content nor something to warn about
        private static readonly HashSet<string> Ue4ssFiles = new(StringComparer.OrdinalIgnoreCase)
        {
            "dwmapi.dll", "ue4ss.dll", "opengl32.dll", "patternsleuth_bind.dll", "UE4SS-settings.ini"
        };

        public static ModContent Inspect(string folder)
        {
            var result = new ModContent();
            if (!Directory.Exists(folder))
            {
                result.Kind = ModContentKind.Empty;
                return result;
            }
            var options = new EnumerationOptions { RecurseSubdirectories = true, AttributesToSkip = FileAttributes.ReparsePoint, IgnoreInaccessible = true };
            var files = Directory.GetFiles(folder, "*", options);
            var plugins = files.Where(f => f.EndsWith(".uplugin", StringComparison.OrdinalIgnoreCase)).Select(Path.GetDirectoryName).Distinct().ToList();
            bool InPlugin(string file) => plugins.Any(p => file.StartsWith(p + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase));
            var rootMods = ModLoader.RootUe4ssMods(folder).ToList();
            bool InRootMod(string file) => rootMods.Any(p => file.StartsWith(p + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase));
            bool InFolder(string relative, Func<string, bool> match) =>
                Path.GetDirectoryName(relative)?.Split(Path.DirectorySeparatorChar, StringSplitOptions.RemoveEmptyEntries).Any(match) == true;

            foreach (var file in files)
            {
                var relative = Path.GetRelativePath(folder, file);
                var name = Path.GetFileName(file);
                var extension = Path.GetExtension(file).ToLowerInvariant();

                if (InPlugin(file) || InRootMod(file) || extension == ".uplugin" || extension == ".asi"
                    || InFolder(relative, d => d.EndsWith("ue4ss", StringComparison.OrdinalIgnoreCase) || d.EndsWith("LogicMods", StringComparison.OrdinalIgnoreCase)))
                {
                    if (!Ue4ssFiles.Contains(name))
                        result.ModFiles++;
                    continue;
                }
                if (extension == ".pak" || LooseAssetExtensions.Contains(extension) || ModLoader.IsSongPackFile(file)
                    || extension == ".json" && ModLoader.IsZeroSparkJson(file))
                {
                    result.ModFiles++;
                    continue;
                }

                var kind = Classify(relative, name, extension, file);
                if (kind != null)
                {
                    result.Injector.Add((relative, kind.Value));
                    if (kind == InjectorKind.ReShade)
                        result.ReShade = true;
                    if (kind == InjectorKind.Upscaler)
                        result.Upscaler = true;
                }
            }

            result.Kind = result.ModFiles > 0
                ? result.Injector.Count > 0 ? ModContentKind.Mixed : ModContentKind.Mod
                : result.Injector.Count > 0 ? ModContentKind.Injector : ModContentKind.Empty;
            return result;
        }

        private static InjectorKind? Classify(string relative, string name, string extension, string file)
        {
            if (ReShadeFiles.Contains(name) || ReShadeExtensions.Contains(extension)
                || Path.GetDirectoryName(relative)?.Split(Path.DirectorySeparatorChar).Any(d => ReShadeFolders.Contains(d, StringComparer.OrdinalIgnoreCase)) == true)
                return InjectorKind.ReShade;
            if (extension != ".dll" && extension != ".ini")
                return null;
            if (UpscalerFiles.Contains(name) || extension == ".dll" && UpscalerPrefixes.Any(p => name.StartsWith(p, StringComparison.OrdinalIgnoreCase)))
                return InjectorKind.Upscaler;
            if (extension == ".dll" && ProxyDlls.Contains(name))
                return IsReShadeDll(file) ? InjectorKind.ReShade : InjectorKind.Dll;
            return null;
        }

        // ReShade's own dll says so in its version resource, whatever it is called
        private static bool IsReShadeDll(string file)
        {
            try
            {
                if (new FileInfo(file).Length > 64 * 1024 * 1024)
                    return false;
                return string.Equals(ReShadeSlots.VersionString(File.ReadAllBytes(file), "ProductName"), "ReShade", StringComparison.OrdinalIgnoreCase);
            }
            catch
            {
                return false;
            }
        }

        // The kind of the injector part, for the messages: ReShade wins over an upscaler, an upscaler over a plain dll
        public static string Describe(ModContent content) =>
            content.ReShade && content.Upscaler ? Loc.T("Inspect.ReShadeAndUpscaler")
            : content.ReShade ? Loc.T("Inspect.ReShade")
            : content.Upscaler ? Loc.T("Inspect.Upscaler")
            : Loc.T("Inspect.Dll");

        // A short list of the files left out, for messages
        public static string FileList(ModContent content, int max = 6)
        {
            var names = content.Injector.Select(i => i.Path).ToList();
            var shown = string.Join("\n", names.Take(max).Select(n => "  • " + n));
            return names.Count > max ? shown + "\n  " + Loc.T("Inspect.More", names.Count - max) : shown;
        }
    }
}
