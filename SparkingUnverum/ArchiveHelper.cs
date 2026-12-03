using System;
using System.IO;
using System.Linq;
using SharpCompress.Archives;
using SharpCompress.Common;
using SharpCompress.Readers;

namespace SparkingUnverum
{
    public static class ArchiveHelper
    {
        // Files GameBanana sometimes serves without an archive around them
        private static readonly string[] LooseExtensions = { ".pak", ".utoc", ".ucas", ".sig", ".json", ".lua", ".dll", ".txt" };

        // Extracts zip, rar and 7z archives into destination, returns false if nothing was extracted.
        // progress: bytes written of all the files, and the file being extracted
        public static bool Extract(string archivePath, string destination, IProgress<DownloadProgress> progress = null)
        {
            Directory.CreateDirectory(destination);
            if (LooseExtensions.Contains(Path.GetExtension(archivePath).ToLowerInvariant()))
            {
                File.Copy(archivePath, Path.Combine(destination, Path.GetFileName(archivePath)), true);
                return true;
            }
            var options = new ExtractionOptions()
            {
                ExtractFullPath = true,
                Overwrite = true
            };
            var count = 0;
            long total = 0, done = 0, lastReport = -1;
            var current = string.Empty;
            // The bar moves inside each file too: Anime Accurate Aura has one 1 GB file and the window sat on it for
            // minutes without moving. At most a report per MB so the window keeps up
            void Report(long inFile, bool force = false)
            {
                var now = done + inFile;
                if (progress == null || (!force && now - lastReport < 1024 * 1024))
                    return;
                lastReport = now;
                progress.Report(new DownloadProgress(total > 0 ? (float)Math.Min(1, (double)now / total) : 0, now, total, current));
            }
            var readerOptions = new ReaderOptions { Progress = new SyncProgress<ProgressReport>(r => Report(r.BytesTransferred)) };
            using (var archive = ArchiveFactory.OpenArchive(archivePath, readerOptions))
            {
                total = archive.Entries.Where(x => !x.IsDirectory).Sum(x => Math.Max(0, x.Size));
                // Solid archives (most 7z) keep their files in one compressed block: opening a file on its own decompresses
                // the block again from the start. Anime Accurate Aura (1.8 GB) took a minute per small file after the big
                // one and seemed frozen. They are read once from start to end
                if (archive.IsSolid || archive.Type == ArchiveType.SevenZip)
                {
                    using var reader = archive.ExtractAllEntries();
                    while (reader.MoveToNextEntry())
                    {
                        if (reader.Entry.IsDirectory)
                            continue;
                        current = Path.GetFileName(reader.Entry.Key);
                        Report(0, true);
                        reader.WriteEntryToDirectory(destination, options);
                        done += Math.Max(0, reader.Entry.Size);
                        count++;
                    }
                }
                else
                {
                    // Zip and rar entries don't report progress while they are written, they are copied here
                    foreach (var entry in archive.Entries.Where(x => !x.IsDirectory))
                    {
                        current = Path.GetFileName(entry.Key);
                        Report(0, true);
                        WriteEntry(entry, destination, options, Report);
                        done += Math.Max(0, entry.Size);
                        count++;
                    }
                }
                Report(0, true);
            }
            return count > 0;
        }

        // Writes one entry under destination like WriteToDirectory does, reporting the bytes written
        private static void WriteEntry(IArchiveEntry entry, string destination, ExtractionOptions options, Action<long, bool> report)
        {
            var root = Path.GetFullPath(destination);
            if (!root.EndsWith(Path.DirectorySeparatorChar))
                root += Path.DirectorySeparatorChar;
            var target = Path.GetFullPath(Path.Combine(root, entry.Key.Replace('\\', '/').TrimStart('/')));
            // An entry like ../../x would land outside the mod folder
            if (!target.StartsWith(root, StringComparison.OrdinalIgnoreCase))
                throw new ExtractionException("Entry is trying to write a file outside of the destination directory: " + entry.Key);
            Directory.CreateDirectory(Path.GetDirectoryName(target));
            using (var input = entry.OpenEntryStream())
            using (var output = new FileStream(target, FileMode.Create, FileAccess.Write, FileShare.None, 1024 * 1024))
            {
                var buffer = new byte[1024 * 1024];
                long written = 0;
                int read;
                while ((read = input.Read(buffer, 0, buffer.Length)) > 0)
                {
                    output.Write(buffer, 0, read);
                    written += read;
                    report(written, false);
                }
            }
            if (options.PreserveFileTime && entry.LastModifiedTime is DateTime modified)
                File.SetLastWriteTime(target, modified);
        }

        // Calls back on the same thread, Progress<T> would post every report to the thread pool
        private sealed class SyncProgress<T> : IProgress<T>
        {
            private readonly Action<T> action;
            public SyncProgress(Action<T> action) => this.action = action;
            public void Report(T value) => action(value);
        }

        // Mod content, used to tell it apart from settings the game wrote when the install date is unknown
        private static readonly string[] ContentExtensions = { ".pak", ".utoc", ".ucas", ".sig", ".uasset", ".uexp", ".ubulk", ".dll", ".asi", ".exe",
            ".uplugin", ".usm", ".awb", ".bk2", ".bmp", ".mp4", ".lua", ".png", ".jpg", ".jpeg" };

        // Moves the files of a mod aside before replacing it with a new version, returns where they are
        public static string SetAside(string modFolder)
        {
            var kept = Path.Combine(Global.DownloadsPath, "kept_" + Guid.NewGuid().ToString("N"));
            if (!Directory.Exists(modFolder))
                return kept;
            var options = new EnumerationOptions { RecurseSubdirectories = true, AttributesToSkip = FileAttributes.ReparsePoint, IgnoreInaccessible = true };
            foreach (var file in Directory.GetFiles(modFolder, "*", options))
            {
                if (Path.GetFileName(file).Equals("mod.json", StringComparison.OrdinalIgnoreCase) && Path.GetDirectoryName(file) == modFolder)
                    continue;
                var target = Path.Combine(kept, Path.GetRelativePath(modFolder, file));
                Directory.CreateDirectory(Path.GetDirectoryName(target));
                File.Move(file, target);
            }
            foreach (var dir in Directory.GetDirectories(modFolder))
                Directory.Delete(dir, true);
            return kept;
        }

        // After installing the new version, puts back the files the game or the user created or edited after the
        // previous install (settings, caches...). If the new version has its own copy, the old one goes to Backups.
        // Old mod files are discarded. Returns how many files were kept
        public static int RestoreUserFiles(string modFolder, string kept, DateTime? installed)
        {
            if (!Directory.Exists(kept))
                return 0;
            var restored = 0;
            var backupRoot = Path.Combine(Global.BackupsPath, DateTime.Now.ToString("yyyy-MM-dd_HH-mm-ss"), Path.GetFileName(modFolder));
            foreach (var file in Directory.GetFiles(kept, "*", SearchOption.AllDirectories))
            {
                var userFile = installed != null
                    ? File.GetLastWriteTimeUtc(file) > DateTime.SpecifyKind(installed.Value, DateTimeKind.Utc).AddMinutes(1)
                    : !ContentExtensions.Contains(Path.GetExtension(file).ToLowerInvariant());
                if (!userFile)
                    continue;
                var relative = Path.GetRelativePath(kept, file);
                var target = Path.Combine(modFolder, relative);
                if (!File.Exists(target))
                {
                    Directory.CreateDirectory(Path.GetDirectoryName(target));
                    File.Move(file, target);
                    restored++;
                }
                else
                {
                    var backup = Path.Combine(backupRoot, relative);
                    Directory.CreateDirectory(Path.GetDirectoryName(backup));
                    File.Move(file, backup, true);
                    Global.logger.WriteLine(Loc.T("Update.UserFileBackedUp", relative, backup), LoggerType.Info);
                }
            }
            Directory.Delete(kept, true);
            if (restored > 0)
                Global.logger.WriteLine(Loc.T("Update.UserFilesKept", restored, Path.GetFileName(modFolder)), LoggerType.Info);
            return restored;
        }

        // Same bytes in both files
        public static bool SameContent(string a, string b)
        {
            var infoA = new FileInfo(a);
            var infoB = new FileInfo(b);
            if (infoA.Length != infoB.Length)
                return false;
            using var streamA = infoA.OpenRead();
            using var streamB = infoB.OpenRead();
            var bufferA = new byte[81920];
            var bufferB = new byte[81920];
            int read;
            while ((read = streamA.Read(bufferA, 0, bufferA.Length)) > 0)
            {
                var readB = 0;
                while (readB < read)
                {
                    var n = streamB.Read(bufferB, readB, read - readB);
                    if (n == 0)
                        return false;
                    readB += n;
                }
                if (!bufferA.AsSpan(0, read).SequenceEqual(bufferB.AsSpan(0, read)))
                    return false;
            }
            return true;
        }

        public static void CopyDirectory(string source, string destination)
        {
            Directory.CreateDirectory(destination);
            foreach (var file in Directory.GetFiles(source))
                File.Copy(file, Path.Combine(destination, Path.GetFileName(file)), true);
            foreach (var dir in Directory.GetDirectories(source))
                CopyDirectory(dir, Path.Combine(destination, Path.GetFileName(dir)));
        }

        public static string SafeFolderName(string name)
        {
            var clean = string.Concat((name ?? string.Empty).Split(Path.GetInvalidFileNameChars())).Trim().TrimEnd('.');
            return string.IsNullOrWhiteSpace(clean) ? "Mod" : clean;
        }
    }
}
