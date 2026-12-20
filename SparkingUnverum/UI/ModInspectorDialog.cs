using System;
using System.Diagnostics;
using System.IO;
using System.Windows;

namespace SparkingUnverum.UI
{
    public enum InspectAnswer { Keep, Discard, DiscardOpenReShade }

    // Tells the user what a new mod really is before it is kept: ReShade, upscalers and dll injectors are not installed
    // as mods, and an archive with nothing the build knows is only kept if the user wants
    public static class ModInspectorDialog
    {
        public static InspectAnswer Ask(ModContent content, string name, Window owner, bool canOpenReShade, string keptArchive = null)
        {
            switch (content.Kind)
            {
                case ModContentKind.Mixed:
                    Global.logger.WriteLine(Loc.T("Inspect.MixedLog", name, ModInspector.Describe(content), content.Injector.Count), LoggerType.Warning);
                    Show(owner, Loc.T("Inspect.Mixed", name, ModInspector.Describe(content), ModInspector.FileList(content)), MessageBoxButton.OK, MessageBoxImage.Information);
                    return InspectAnswer.Keep;

                case ModContentKind.Injector:
                    {
                        Global.logger.WriteLine(Loc.T("Inspect.InjectorLog", name, ModInspector.Describe(content)), LoggerType.Warning);
                        var text = Loc.T("Inspect.Injector", name, ModInspector.Describe(content), ModInspector.FileList(content));
                        if (keptArchive != null)
                            text += "\n\n" + Loc.T("Inspect.ArchiveKept", keptArchive);
                        text += "\n\n" + (canOpenReShade ? Loc.T("Inspect.InjectorAskReShade") : Loc.T("Inspect.InjectorAskFolder"));
                        var answer = Show(owner, text, MessageBoxButton.YesNo, MessageBoxImage.Warning);
                        if (answer == MessageBoxResult.Yes)
                        {
                            OpenGameFolder();
                            if (canOpenReShade)
                                return InspectAnswer.DiscardOpenReShade;
                        }
                        return InspectAnswer.Discard;
                    }

                case ModContentKind.Empty:
                    Global.logger.WriteLine(Loc.T("Inspect.EmptyLog", name), LoggerType.Warning);
                    return Show(owner, Loc.T("Inspect.Empty", name), MessageBoxButton.YesNo, MessageBoxImage.Question) == MessageBoxResult.Yes
                        ? InspectAnswer.Keep : InspectAnswer.Discard;

                default:
                    return InspectAnswer.Keep;
            }
        }

        private static MessageBoxResult Show(Window owner, string text, MessageBoxButton buttons, MessageBoxImage image) =>
            owner != null && owner.IsVisible
                ? MessageBox.Show(owner, text, "Majin Unverum", buttons, image)
                : MessageBox.Show(text, "Majin Unverum", buttons, image);

        private static void OpenGameFolder()
        {
            var folder = GamePaths.Current?.Win64;
            if (folder == null || !Directory.Exists(folder))
                return;
            try
            {
                Process.Start(new ProcessStartInfo("explorer.exe", $"\"{folder}\"") { UseShellExecute = true });
            }
            catch (Exception e)
            {
                Global.logger.WriteLine(e.Message, LoggerType.Error);
            }
        }

        // The user's Downloads folder, where a downloaded ReShade or upscaler is left to install by hand
        public static string KeepArchive(string archive)
        {
            try
            {
                var downloads = Environment.GetEnvironmentVariable("MAJINUNVERUM_TEST_ROOT") is { Length: > 0 } test
                    ? Path.Combine(test, "UserDownloads")
                    : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads");
                Directory.CreateDirectory(downloads);
                var target = Path.Combine(downloads, Path.GetFileName(archive));
                for (var i = 2; File.Exists(target); i++)
                    target = Path.Combine(downloads, $"{Path.GetFileNameWithoutExtension(archive)} ({i}){Path.GetExtension(archive)}");
                File.Move(archive, target);
                return target;
            }
            catch (Exception e)
            {
                Global.logger.WriteLine(e.Message, LoggerType.Error);
                return null;
            }
        }
    }
}
