using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using SparkingUnverum.UI;

namespace SparkingUnverum
{
    // Downloads and installs mods from Nexus Mods. Premium accounts download right away with their API key; free ones
    // go through the website's "slow download", which hands an nxm:// link back to Majin Unverum
    public class NexusDownloader
    {
        // Asked when the API key is missing or a free account has to go through the website: Settings opens on Nexus
        public static Action OpenSettings;

        private static void Say(string text, MessageBoxImage image = MessageBoxImage.Information) =>
            MessageBox.Show(text, "Majin Unverum", MessageBoxButton.OK, image);

        public static void OpenUrl(string url)
        {
            try
            {
                Process.Start(new ProcessStartInfo(url) { UseShellExecute = true });
            }
            catch (Exception e)
            {
                Global.logger.WriteLine(Loc.T("Main.OpenError", url, e.Message), LoggerType.Error);
            }
        }

        // Download button of the Nexus tab (and of the FOV window): pick a file, then download it the way the account allows
        public async Task<string> Download(long modId, long preselectedFile = 0, bool update = false)
        {
            var (mod, files) = await Fetch(modId);
            if (mod == null)
                return null;
            // SparkingFOV also has an ASI version; the FOV window works with its version.dll
            if (mod.Id == SparkingFov.NexusId && preselectedFile == 0)
                preselectedFile = Offered(files).FirstOrDefault(f => !(f.Name ?? string.Empty).Contains("ASI", StringComparison.OrdinalIgnoreCase))?.Id ?? 0;
            var file = Choose(mod, files, preselectedFile);
            if (file == null)
                return null;
            var key = NexusApi.ApiKey;
            if (key == null)
            {
                var answer = MessageBox.Show(Loc.T("Nexus.NoKeyAsk", mod.Name), "Majin Unverum", MessageBoxButton.YesNoCancel, MessageBoxImage.Information);
                if (answer == MessageBoxResult.Yes)
                    OpenSettings?.Invoke();
                else if (answer == MessageBoxResult.No)
                    OpenUrl(NexusApi.FilesUrl(mod.Id));
                return null;
            }
            if (Global.config.NexusPremium)
            {
                try
                {
                    var url = await NexusApi.DownloadLink(mod.Id, file.Id, key);
                    return await Install(mod, file, url, update);
                }
                catch (NexusException e) when (e.Status == System.Net.HttpStatusCode.Forbidden)
                {
                    // Not Premium any more: the website way
                    Global.config.NexusPremium = false;
                    Global.UpdateConfig();
                }
                catch (Exception e)
                {
                    Fail(mod.Name, e);
                    return null;
                }
            }
            return WebsiteDownload(mod, file);
        }

        // Free accounts: the website gives the link after its countdown, through nxm://
        private static string WebsiteDownload(NexusMod mod, NexusFile file)
        {
            if (!RegistryConfig.NxmIsOurs())
            {
                if (MessageBox.Show(Loc.T("Nexus.HandlerAsk"), "Majin Unverum", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes)
                {
                    OpenUrl(NexusApi.FilesUrl(mod.Id));
                    Say(Loc.T("Nexus.ManualHint", mod.Name));
                    return null;
                }
                EnableHandler();
            }
            Global.logger.WriteLine(Loc.T("Nexus.WebsiteLog", mod.Name, file.Name), LoggerType.Info);
            OpenUrl(NexusApi.ManagerDownloadUrl(mod.Id, file.Id));
            Say(Loc.T("Nexus.WebsiteHint", mod.Name));
            return null;
        }

        // Makes nxm:// open Majin Unverum, keeping what was there (Vortex, Mod Organizer) to give it back
        public static bool EnableHandler()
        {
            if (!RegistryConfig.NxmIsOurs())
                Global.config.NexusPreviousHandler = RegistryConfig.NxmCommand();
            var ok = RegistryConfig.InstallNxmHandler();
            Global.config.NexusHandler = ok;
            Global.UpdateConfig();
            return ok;
        }

        public static bool DisableHandler()
        {
            var ok = RegistryConfig.RestoreNxmHandler(Global.config.NexusPreviousHandler);
            Global.config.NexusHandler = false;
            Global.config.NexusPreviousHandler = null;
            Global.UpdateConfig();
            return ok;
        }

        // An nxm:// link from the "Mod Manager Download" button (or the end of the slow download)
        public async Task<string> FromNxm(string line)
        {
            if (!NexusApi.TryParseNxm(line, out var link))
            {
                Global.logger.WriteLine(Loc.T("Download.InvalidLink", line), LoggerType.Error);
                return null;
            }
            if (!link.Game.Equals(NexusApi.GameDomain, StringComparison.OrdinalIgnoreCase))
            {
                Global.logger.WriteLine(Loc.T("Nexus.WrongGame", link.Game), LoggerType.Warning);
                Say(Loc.T("Nexus.WrongGame", link.Game), MessageBoxImage.Warning);
                return null;
            }
            var key = NexusApi.ApiKey;
            if (key == null)
            {
                if (MessageBox.Show(Loc.T("Nexus.NxmNoKey"), "Majin Unverum", MessageBoxButton.YesNo, MessageBoxImage.Information) == MessageBoxResult.Yes)
                    OpenSettings?.Invoke();
                return null;
            }
            var (mod, files) = await Fetch(link.ModId);
            if (mod == null)
                return null;
            var file = files.FirstOrDefault(f => f.Id == link.FileId)
                ?? new NexusFile { Id = link.FileId, ModId = link.ModId, Name = mod.Name, Version = mod.Version, Date = DateTime.UtcNow };
            try
            {
                var url = await NexusApi.DownloadLink(mod.Id, file.Id, key, link);
                return await Install(mod, file, url);
            }
            catch (Exception e)
            {
                Fail(mod.Name, e);
                return null;
            }
        }

        // The newest current file of an installed mod, or the one the user picks
        public async Task<string> Update(string folder)
        {
            var metadata = ModDownloader.ReadMetadata(folder);
            if (metadata?.homepage == null || !NexusApi.TryParseModUrl(metadata.homepage.ToString(), out var modId))
                return null;
            return await Download(modId, 0, true);
        }

        private static async Task<(NexusMod, List<NexusFile>)> Fetch(long modId)
        {
            try
            {
                var mod = await NexusApi.GetMod(modId);
                if (mod == null || !mod.Available)
                {
                    Say(Loc.T("Nexus.Unavailable", mod?.Name ?? modId.ToString()));
                    return (null, null);
                }
                var files = await NexusApi.GetFiles(modId);
                if (files.Count == 0)
                {
                    Say(Loc.T("Nexus.NoFiles", mod.Name));
                    return (null, null);
                }
                return (mod, files);
            }
            catch (Exception e)
            {
                Global.logger.WriteLine(Loc.T("Nexus.FetchError", e.Message), LoggerType.Error);
                Say(Loc.T("Nexus.FetchError", e.Message), MessageBoxImage.Warning);
                return (null, null);
            }
        }

        private static void Fail(string name, Exception e)
        {
            Global.logger.WriteLine(Loc.T("Nexus.DownloadError", name, e.Message), LoggerType.Error);
            Say(Loc.T("Nexus.DownloadError", name, e.Message), MessageBoxImage.Warning);
        }

        // Current files first (main ones on top), the old ones only when there is nothing else; one file needs no question
        public static List<NexusFile> Offered(List<NexusFile> files)
        {
            var current = files.Where(f => f.Current).ToList();
            var list = current.Count > 0 ? current : files.Where(f => f.Category != "DELETED").ToList();
            return list.OrderBy(f => f.Category switch { "MAIN" => 0, "UPDATE" => 1, "OPTIONAL" => 2, _ => 3 }).ThenByDescending(f => f.Date).ToList();
        }

        private static NexusFile Choose(NexusMod mod, List<NexusFile> files, long preselected)
        {
            if (preselected != 0 && files.FirstOrDefault(f => f.Id == preselected) is { } chosen)
                return chosen;
            var offered = Offered(files);
            if (offered.Count == 1)
                return offered[0];
            var installedFile = FindInstalled(mod.Id) is { } folder ? ModDownloader.ReadMetadata(Path.Combine(Global.ModsPath, folder))?.nexusfile : null;
            var newest = offered.Where(f => f.Category == "MAIN").OrderByDescending(f => f.Date).FirstOrDefault();
            var choices = offered.Select((f, i) => new Choice
            {
                OptionText = string.IsNullOrWhiteSpace(f.Version) || (f.Name ?? string.Empty).Contains(f.Version) ? f.Name : $"{f.Name} {f.Version}",
                OptionSubText = string.Join(" · ", new[]
                {
                    Loc.T("Nexus.Category." + (f.Category ?? "MAIN")),
                    StringConverters.FormatSize(f.Size),
                    StringConverters.FormatTimeAgo(DateTime.UtcNow - f.Date),
                    f == newest ? Loc.T("Files.Newest") : null,
                    f.Id == installedFile ? Loc.T("Files.Mine") : null,
                    string.IsNullOrWhiteSpace(f.Description) ? null : StringConverters.ConvertHtmlToText(f.Description).Trim()
                }.Where(x => !string.IsNullOrEmpty(x))),
                Index = i
            }).ToList();
            var window = new ChoiceWindow(choices, Loc.T("Nexus.ChooseFile", mod.Name)) { Owner = Application.Current?.MainWindow };
            window.ShowDialog();
            return window.choice is int index ? offered[index] : null;
        }

        // Name of the mod folder downloaded from the same Nexus page, if any
        public static string FindInstalled(long modId)
        {
            if (!Directory.Exists(Global.ModsPath))
                return null;
            foreach (var dir in Directory.GetDirectories(Global.ModsPath))
            {
                var metadata = ModDownloader.ReadMetadata(dir);
                if (metadata?.homepage != null && NexusApi.TryParseModUrl(metadata.homepage.ToString(), out var id) && id == modId)
                    return Path.GetFileName(dir);
            }
            return null;
        }

        // Downloads the file, extracts it into the mod folder (a new one, or the one already installed) and writes mod.json.
        // SparkingFOV is not a mod of the list: its files go next to the exe for the FOV window
        public async Task<string> Install(NexusMod mod, NexusFile file, string url, bool update = false)
        {
            if (mod.Id == SparkingFov.NexusId)
                return await InstallFov(file, url) ? SparkingFov.ModName : null;
            var existing = FindInstalled(mod.Id);
            string folderName = null;
            var replace = false;
            if (existing != null && update)
            {
                if (GameProcess.IsRunning())
                {
                    Say(Loc.T("Game.Running", Loc.T("Game.ActionUpdate")));
                    return null;
                }
                folderName = existing;
                replace = true;
            }
            else if (existing != null)
            {
                var answer = MessageBox.Show(Loc.T("Download.AlreadyInstalled", mod.Name, existing), "Majin Unverum", MessageBoxButton.YesNoCancel, MessageBoxImage.Question);
                if (answer == MessageBoxResult.Cancel)
                    return null;
                if (answer == MessageBoxResult.Yes)
                {
                    if (GameProcess.IsRunning())
                    {
                        Say(Loc.T("Game.Running", Loc.T("Game.ActionUpdate")));
                        return null;
                    }
                    folderName = existing;
                    replace = true;
                }
            }
            folderName ??= ModDownloader.UniqueFolderName(ArchiveHelper.SafeFolderName(mod.Name));
            var destination = Path.Combine(Global.ModsPath, folderName);

            var fileName = ArchiveName(url, file);
            var downloader = new ModDownloader();
            var archive = await downloader.DownloadFile(url, fileName, new CancellationTokenSource());
            if (archive == null)
                return null;
            var installedBefore = replace ? ModDownloader.ReadMetadata(destination)?.installed : null;
            string kept = null;
            var extracted = false;
            try
            {
                extracted = await ModDownloader.WithExtractionBox(fileName, progress =>
                {
                    if (replace)
                        kept = ArchiveHelper.SetAside(destination);
                    return ArchiveHelper.Extract(archive, destination, progress);
                });
                if (!extracted)
                    Global.logger.WriteLine(Loc.T("Download.EmptyArchive", fileName), LoggerType.Warning);
            }
            catch (Exception e)
            {
                Global.logger.WriteLine(Loc.T("Download.ExtractError", fileName, e.Message), LoggerType.Error);
                Say(Loc.T("Download.ExtractError", fileName, e.Message), MessageBoxImage.Warning);
            }
            if (kept != null)
                await Task.Run(() => ArchiveHelper.RestoreUserFiles(destination, kept, extracted ? installedBefore : DateTime.MinValue));
            if (!extracted)
            {
                ModDownloader.TryDelete(archive);
                if (!replace && Directory.Exists(destination) && !Directory.EnumerateFileSystemEntries(destination).Any())
                    Directory.Delete(destination);
                return null;
            }

            // A ReShade, an upscaler or an archive with nothing to install is not kept as a new mod
            var content = await Task.Run(() => ModInspector.Inspect(destination));
            if (replace)
            {
                if (content.Kind != ModContentKind.Mod)
                    Global.logger.WriteLine(Loc.T("Inspect.UpdateLog", mod.Name, content.Kind == ModContentKind.Empty ? Loc.T("Inspect.Nothing") : ModInspector.Describe(content)), LoggerType.Warning);
            }
            else
            {
                string keptArchive = null;
                if (content.Kind == ModContentKind.Injector)
                {
                    keptArchive = ModInspectorDialog.KeepArchive(archive);
                    if (keptArchive != null)
                        archive = null;
                }
                var answer = ModInspectorDialog.Ask(content, mod.Name, Application.Current?.MainWindow, false, keptArchive);
                if (answer != InspectAnswer.Keep)
                {
                    if (archive != null)
                        ModDownloader.TryDelete(archive);
                    await Task.Run(() => { if (Directory.Exists(destination)) Directory.Delete(destination, true); });
                    Global.logger.WriteLine(Loc.T("Inspect.NotAdded", mod.Name), LoggerType.Info);
                    return null;
                }
            }
            if (archive != null)
                ModDownloader.TryDelete(archive);
            WriteMetadata(destination, mod, file, true);
            Global.logger.WriteLine(Loc.T("Download.Installed", mod.Name, folderName), LoggerType.Info);
            return folderName;
        }

        public static event Action FovDownloaded;

        private async Task<bool> InstallFov(NexusFile file, string url)
        {
            var fileName = ArchiveName(url, file);
            var archive = await new ModDownloader().DownloadFile(url, fileName, new CancellationTokenSource());
            if (archive == null)
                return false;
            var temp = Path.Combine(Path.GetTempPath(), "MajinUnverum-fov-" + Guid.NewGuid().ToString("N"));
            try
            {
                var extracted = await ModDownloader.WithExtractionBox(fileName, progress => ArchiveHelper.Extract(archive, temp, progress));
                var ok = extracted && await Task.Run(() => SparkingFov.TakeFiles(temp));
                if (!ok)
                {
                    Global.logger.WriteLine(Loc.T("Fov.DownloadBad", fileName), LoggerType.Warning);
                    Say(Loc.T("Fov.DownloadBad", fileName), MessageBoxImage.Warning);
                    return false;
                }
                Global.logger.WriteLine(Loc.T("Fov.Downloaded", SparkingFov.LocalFolder), LoggerType.Info);
                FovDownloaded?.Invoke();
                return true;
            }
            catch (Exception e)
            {
                Fail(SparkingFov.ModName, e);
                return false;
            }
            finally
            {
                ModDownloader.TryDelete(archive);
                try { if (Directory.Exists(temp)) Directory.Delete(temp, true); } catch { }
            }
        }

        // The name of the file in the address of the download servers, or one made from the file of the page
        public static string ArchiveName(string url, NexusFile file)
        {
            try
            {
                var name = Uri.UnescapeDataString(Path.GetFileName(new Uri(url).AbsolutePath));
                if (!string.IsNullOrWhiteSpace(name) && Path.HasExtension(name))
                    return string.Concat(name.Split(Path.GetInvalidFileNameChars()));
            }
            catch { }
            return string.Concat($"{file.Name} {file.Version}.zip".Split(Path.GetInvalidFileNameChars()));
        }

        public static void WriteMetadata(string modFolder, NexusMod mod, NexusFile file, bool installedNow)
        {
            var metadata = ModDownloader.ReadMetadata(modFolder) ?? new Metadata();
            if (installedNow)
                metadata.installed = DateTime.UtcNow;
            metadata.submitter = mod.Author;
            metadata.description = mod.Summary;
            metadata.preview = mod.Picture;
            metadata.homepage = mod.Page;
            metadata.cat = "Nexus Mods";
            metadata.avi = null;
            metadata.upic = null;
            metadata.caticon = null;
            if (file != null)
            {
                metadata.files = new List<string> { file.Name };
                metadata.nexusfile = file.Id;
                metadata.version = file.Version;
                metadata.filedescription = string.IsNullOrWhiteSpace(file.Description) ? file.Name : StringConverters.ConvertHtmlToText(file.Description).Trim();
                metadata.lastupdate = file.Date > (mod.Updated ?? DateTime.MinValue) ? file.Date : mod.Updated ?? file.Date;
            }
            else
                metadata.lastupdate = mod.Updated ?? DateTime.UtcNow;
            ModDownloader.SaveMetadata(modFolder, metadata);
        }

        // A file downloaded by hand from nexusmods.com and dragged in: its name says which mod it is, its size which file
        public static async Task<bool> Link(string modFolder, string archive)
        {
            if (!NexusApi.TryParseDownloadName(Path.GetFileName(archive), out var modId) || !File.Exists(archive))
                return false;
            try
            {
                var size = new FileInfo(archive).Length;
                var mod = await NexusApi.GetMod(modId);
                if (mod == null)
                    return false;
                var file = (await NexusApi.GetFiles(modId)).FirstOrDefault(f => f.Size == size);
                if (file == null)
                    return false;
                WriteMetadata(modFolder, mod, file, true);
                Global.logger.WriteLine(Loc.T("Nexus.Linked", Path.GetFileName(modFolder), mod.Name), LoggerType.Info);
                return true;
            }
            catch (Exception e)
            {
                Global.logger.WriteLine(Loc.T("Nexus.FetchError", e.Message), LoggerType.Warning);
                return false;
            }
        }
    }

    // Updates of the mods that came from Nexus Mods
    public static class NexusUpdates
    {
        public class Pending
        {
            public string Folder { get; init; }
            public NexusMod Mod { get; init; }
            public NexusFile File { get; init; }
            public string Name => Path.GetFileName(Folder);
        }

        public static async Task<(List<Pending> Pending, List<string> Unavailable)> Check()
        {
            var pending = new List<Pending>();
            var unavailable = new List<string>();
            if (!Directory.Exists(Global.ModsPath))
                return (pending, unavailable);
            var installed = new List<(string Folder, Metadata Metadata, long Id)>();
            foreach (var folder in Directory.GetDirectories(Global.ModsPath))
            {
                var metadata = ModDownloader.ReadMetadata(folder);
                if (metadata?.homepage != null && NexusApi.TryParseModUrl(metadata.homepage.ToString(), out var id))
                    installed.Add((folder, metadata, id));
            }
            if (installed.Count == 0)
                return (pending, unavailable);
            var mods = (await NexusApi.GetMods(installed.Select(i => i.Id))).ToDictionary(m => m.Id);
            foreach (var item in installed)
            {
                if (!mods.TryGetValue(item.Id, out var mod))
                    continue;
                if (!mod.Available)
                {
                    unavailable.Add(Path.GetFileName(item.Folder));
                    continue;
                }
                // Only the mods changed since they were installed need a look at their files
                var known = item.Metadata.lastupdate?.ToUniversalTime() ?? DateTime.MinValue;
                if (mod.Updated == null || mod.Updated.Value <= known.AddMinutes(1))
                    continue;
                var newer = NewerFile(item.Metadata, await NexusApi.GetFiles(item.Id));
                if (newer != null)
                    pending.Add(new Pending { Folder = item.Folder, Mod = mod, File = newer });
            }
            return (pending, unavailable);
        }

        // The newest main file, when it is not the one installed and came out after it
        public static NexusFile NewerFile(Metadata metadata, List<NexusFile> files)
        {
            var main = files.Where(f => f.Category == "MAIN").OrderByDescending(f => f.Date).FirstOrDefault()
                ?? files.Where(f => f.Current).OrderByDescending(f => f.Date).FirstOrDefault();
            if (main == null || main.Id == metadata.nexusfile)
                return null;
            var installedFile = files.FirstOrDefault(f => f.Id == metadata.nexusfile);
            var since = installedFile?.Date ?? metadata.installed?.ToUniversalTime() ?? DateTime.MinValue;
            return main.Date > since ? main : null;
        }
    }
}
