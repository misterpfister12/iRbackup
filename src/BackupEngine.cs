using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Web.Script.Serialization;

namespace IRacingBackup
{
    public sealed class ArchiveItem
    {
        public string PartId;
        public string LocationId;
        public ScannedFile File;
    }

    public sealed class BackupResult
    {
        public string ZipPath;
        public int FileCount;
        public long ZipSize;
        public List<Problem> Problems;
    }

    public enum TargetState { Ok, Missing, Invalid }

    public sealed class TargetCheck
    {
        public TargetState State;
        public string Message;
    }

    public sealed class BackupEngine
    {
        public const string FilePrefix = "iRbackup_";
        /// <summary>Dateianfang bis Version 1.2.</summary>
        public const string OldFilePrefix = "iRacing-Backup_";
        public const string SafetySuffix = "_vor-Wiederherstellung";
        private const string PartialSuffix = ".unvollständig";

        private readonly AppDefinition[] _apps;
        private readonly PathResolver _resolver;

        public BackupEngine(AppDefinition[] apps, PathResolver resolver) { _apps = apps; _resolver = resolver; }

        /// <summary>Eigene iRacing- und Team-IDs für den Livery-Filter; leer = alle Liveries sichern.</summary>
        public string[] LiveryIds = new string[0];

        /// <summary>Gesetzt: Backups und Sicherheitskopien werden verschlüsselt.</summary>
        public string Password;
        /// <summary>Programmliste mit Login-Namen, kommt nur in verschlüsselte Backups.</summary>
        public string SoftwareList;

        public AppDefinition[] Apps { get { return _apps; } }
        public PathResolver Resolver { get { return _resolver; } }

        /// <summary>Prüft den Backup-Ordner. Missing heisst: gültig, müsste aber erst angelegt werden.</summary>
        public TargetCheck CheckTarget(string folder)
        {
            if (string.IsNullOrWhiteSpace(folder)) return Invalid(L.T("Bitte einen Backup-Ordner wählen.", "Please choose a backup folder."));
            string full;
            try
            {
                bool absolute = folder.StartsWith(@"\\", StringComparison.Ordinal)
                    || (folder.Length >= 3 && folder[1] == ':' && (folder[2] == '\\' || folder[2] == '/'));
                if (!absolute) return Invalid(L.T(@"Bitte einen vollständigen Pfad angeben, z. B. D:\Backups.", @"Please enter a full path, e.g. D:\Backups."));
                full = Path.GetFullPath(folder);
            }
            catch (Exception ex)
            {
                if (!(ex is ArgumentException || ex is NotSupportedException || ex is PathTooLongException)) throw;
                return Invalid(L.T("Der Pfad ist ungültig: ", "The path is invalid: ") + ex.Message);
            }

            string real = Paths.FinalOfExistingParent(full);
            foreach (AppDefinition app in _apps)
                foreach (SourceLocation location in app.Parts.SelectMany(p => p.Locations).Where(l => !l.TopOnly))
                {
                    string source = _resolver.Resolve(location.Template);
                    if (Paths.IsSameOrInside(full, source) || Paths.IsSameOrInside(real, Paths.FinalOfExistingParent(source)))
                        return Invalid(L.T("Dieser Ordner gehört zu den Daten von {0} und würde sich selbst mitsichern. Bitte einen anderen wählen.",
                            "This folder belongs to the data of {0} and would back up itself. Please choose another one.", app.Name));
                }

            if (!Directory.Exists(full))
            {
                string root = Path.GetPathRoot(full);
                if (!Directory.Exists(root)) return Invalid(L.T("Laufwerk oder Netzwerkfreigabe nicht erreichbar: ", "Drive or network share not reachable: ") + root);
                return new TargetCheck { State = TargetState.Missing, Message = L.T("Der Ordner existiert noch nicht.", "The folder does not exist yet.") };
            }
            try
            {
                string probe = Path.Combine(full, "~schreibtest-" + Guid.NewGuid().ToString("N"));
                using (new FileStream(probe, FileMode.CreateNew, FileAccess.Write, FileShare.None, 1, FileOptions.DeleteOnClose)) { }
            }
            catch (Exception ex)
            {
                if (!(ex is IOException || ex is UnauthorizedAccessException)) throw;
                return Invalid(L.T("Im Backup-Ordner kann nicht geschrieben werden: ", "Cannot write to the backup folder: ") + ex.Message);
            }
            return new TargetCheck { State = TargetState.Ok };
        }

        private static TargetCheck Invalid(string message)
        {
            return new TargetCheck { State = TargetState.Invalid, Message = message };
        }

        public bool Exists(BackupPart part)
        {
            return part.Locations.Any(l => Directory.Exists(Paths.Long(_resolver.Resolve(l.Template))));
        }

        public List<ArchiveItem> Collect(IEnumerable<string> partIds, List<Problem> problems, CancellationToken cancel)
        {
            var items = new List<ArchiveItem>();
            foreach (string id in partIds)
            {
                BackupPart part = Catalog.FindPart(_apps, id);
                string[] own = part.FilterByIRacingId ? LiveryIds : new string[0];
                foreach (SourceLocation location in part.Locations)
                    items.AddRange(Scanner.Scan(_resolver.Resolve(location.Template), location, problems, cancel)
                        .Where(f => LiveryFilter.IsOwn(f.Relative, own))
                        .Select(f => new ArchiveItem { PartId = part.Id, LocationId = location.Id, File = f }));
            }
            return items;
        }

        public LiveryStats InspectLiveries(string[] ids)
        {
            BackupPart part = Catalog.FindPart(_apps, Catalog.LiveriesId);
            List<ScannedFile> all = part.Locations.SelectMany(l =>
                Scanner.Scan(_resolver.Resolve(l.Template), l, new List<Problem>(), CancellationToken.None)).ToList();
            List<ScannedFile> own = all.Where(f => LiveryFilter.IsOwn(f.Relative, ids)).ToList();
            return new LiveryStats
            {
                Own = own.Count, Foreign = all.Count - own.Count,
                ForeignTeams = all.Except(own).Count(f => f.Relative.IndexOf("_team_", StringComparison.OrdinalIgnoreCase) >= 0), Size = own.Sum(f => f.Size),
                MissingIds = ids.Where(id => own.All(f => LiveryFilter.IdOf(f.Relative) != id)).ToArray()
            };
        }

        /// <summary>Anzahl Liveries, deren Dateiname diese ID trägt.</summary>
        public int CountLiveries(string id)
        {
            return Catalog.FindPart(_apps, Catalog.LiveriesId).Locations.SelectMany(l =>
                Scanner.Scan(_resolver.Resolve(l.Template), l, new List<Problem>(), CancellationToken.None)).Count(f => LiveryFilter.IdOf(f.Relative) == id);
        }

        public BackupResult Create(IList<string> partIds, string folder, IProgress<ProgressInfo> progress, CancellationToken cancel)
        {
            return Create(partIds, folder, null, null, progress, cancel);
        }

        /// <param name="expected">Orte («Teil/Ort»), die früher Dateien enthielten. Sind sie jetzt leer, wird das gemeldet.</param>
        /// <param name="notes">Hinweise, die ins Ergebnis gehören, z. B. laufende Programme.</param>
        public BackupResult Create(IList<string> partIds, string folder, ICollection<string> expected, IEnumerable<Problem> notes,
            IProgress<ProgressInfo> progress, CancellationToken cancel)
        {
            Report(progress, 0, 0, L.T("Dateien werden gesucht …", "Looking for files …"));
            var problems = new List<Problem>(notes ?? new Problem[0]);
            var items = new List<ArchiveItem>();
            foreach (string id in partIds)
            {
                int before = problems.Count;
                List<ArchiveItem> found = Collect(new[] { id }, problems, cancel);
                items.AddRange(found);
                if (Catalog.FindPart(_apps, id).FilterByIRacingId)
                    foreach (string missing in LiveryIds.Where(i => found.All(f => LiveryFilter.IdOf(f.File.Relative) != i)))
                        problems.Add(new Problem(L.T("Liveries mit der iRacing-ID ", "Liveries with iRacing ID ") + missing, L.T("Keine Datei gefunden. Bitte die ID prüfen.", "No file found. Please check the ID.")));
                if (problems.Count > before) continue;

                AppDefinition app = Catalog.FindAppOfPart(_apps, id);
                BackupPart part = Catalog.FindPart(_apps, id);
                if (found.Count == 0)
                    problems.Add(new Problem(part == app.MainPart ? app.Name : app.Name + " – " + part.Title, L.T("Keine Dateien gefunden, nichts gesichert.", "No files found, nothing backed up.")));
                else if (expected != null)
                    foreach (SourceLocation location in part.Locations)
                        if (expected.Contains(id + "/" + location.Id) && found.All(i => i.LocationId != location.Id))
                            problems.Add(new Problem(_resolver.Resolve(location.Template), L.T("Enthielt beim Start des Tools noch Dateien, jetzt keine mehr.", "Contained files when the tool started, but none now.")));
            }
            if (items.Count == 0)
                throw new UserException(L.T("In der Auswahl wurden keine Dateien gefunden.\r\n\r\n", "No files were found in the selection.\r\n\r\n") + string.Join("\r\n", problems.Take(10)));
            return Write(items, problems, folder, false, progress, cancel);
        }

        /// <summary>Schreibt das Archiv unter vorläufigem Namen, liest es zur Kontrolle zurück und benennt es erst dann um.</summary>
        public BackupResult Write(IList<ArchiveItem> items, List<Problem> problems, string folder, bool safety,
            IProgress<ProgressInfo> progress, CancellationToken cancel)
        {
            long total = items.Sum(i => i.File.Size);
            ulong free, all, allFree;
            if (Native.GetDiskFreeSpaceEx(folder.TrimEnd('\\') + "\\", out free, out all, out allFree) && free < (ulong)total + 10485760UL)
                throw new UserException(L.T("Zu wenig Speicherplatz im Backup-Ordner: {0} nötig, {1} frei.", "Not enough space in the backup folder: {0} needed, {1} free.",
                    Format.Size(total), Format.Size((long)Math.Min(free, long.MaxValue))));

            string baseName = FilePrefix + DateTime.Now.ToString("yyyy-MM-dd_HH-mm-ss", CultureInfo.InvariantCulture)
                + (safety ? SafetySuffix : "");
            string password = Password, extension = password == null ? ".zip" : Vault.Extension;
            string final = Path.Combine(folder, baseName + extension);
            for (int n = 2; File.Exists(final); n++) final = Path.Combine(folder, baseName + "_" + n + extension);
            string partial = final + PartialSuffix;

            var manifest = new Manifest
            {
                Format = Manifest.CurrentFormat, ToolVersion = AppInfo.Version, CatalogDate = Catalog.Date,
                CreatedUtc = DateTime.UtcNow.ToString("o", CultureInfo.InvariantCulture),
                Computer = Environment.MachineName, IsSafetyBackup = safety, Problems = problems
            };
            foreach (AppDefinition app in _apps.Where(a => items.Any(i => a.Parts.Any(p => p.Id == i.PartId))))
                manifest.Apps.Add(new ManifestApp { Id = app.Id, Name = app.Name, Version = InstalledApps.VersionOf(app, _resolver) });

            try
            {
                long done = 0;
                using (var stream = new FileStream(partial, FileMode.CreateNew, FileAccess.ReadWrite, FileShare.None))
                using (EncryptingStream vault = password == null ? null : new EncryptingStream(stream, password))
                {
                    using (var zip = new ZipArchive((Stream)vault ?? stream, ZipArchiveMode.Create, true, Encoding.UTF8))
                    {
                        var stamps = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                        foreach (ArchiveItem item in items)
                        {
                            cancel.ThrowIfCancellationRequested();
                            Report(progress, done, total * 2, L.T("Sichern: ", "Backing up: ") + item.File.Relative);
                            ManifestFile entry = Add(zip, item, stamps, problems, cancel);
                            if (entry != null) manifest.Files.Add(entry);
                            done += item.File.Size;
                        }
                        DropInconsistentDatabases(items, manifest, stamps, problems);
                        if (manifest.Files.Count == 0) throw new UserException(L.T("Keine einzige Datei konnte gelesen werden.", "Not a single file could be read."));
                        using (var writer = new StreamWriter(zip.CreateEntry(Manifest.EntryName).Open(), new UTF8Encoding(false)))
                            writer.Write(Json.Serialize(manifest));
                        if (vault != null && !safety && SoftwareList != null)
                            using (var writer = new StreamWriter(zip.CreateEntry(Manifest.ListName).Open(), new UTF8Encoding(true)))
                                writer.Write(SoftwareList);
                    }
                    if (vault != null) vault.Finish();
                    stream.Flush(true); // erst melden, wenn alles wirklich auf dem Datenträger liegt
                }

                using (var archive = BackupArchive.Open(partial, password))
                    foreach (ManifestFile file in archive.Manifest.Files)
                    {
                        cancel.ThrowIfCancellationRequested();
                        Report(progress, done, total * 2, L.T("Prüfen: ", "Verifying: ") + file.Path);
                        string actual;
                        try { actual = archive.CopyTo(file, Stream.Null); }
                        catch (InvalidDataException) { actual = null; }
                        if (actual != file.Sha256)
                            throw new UserException(L.T("Die Kontrolle des Backups ist fehlgeschlagen bei: {0}\r\nDas Backup wurde verworfen. Bitte den Zieldatenträger prüfen.",
                                "Verification of the backup failed at: {0}\r\nThe backup was discarded. Please check the target drive.", file.Path));
                        done += file.Size;
                    }
                File.Move(partial, final);
            }
            catch
            {
                TryDelete(partial);
                throw;
            }
            return new BackupResult { ZipPath = final, FileCount = manifest.Files.Count, ZipSize = new FileInfo(final).Length, Problems = problems };
        }

        /// <summary>Grösse und Änderungszeit. Gleich vor und nach dem Lesen heisst: Die Kopie ist in sich stimmig.</summary>
        private static string Stamp(string path)
        {
            var info = new FileInfo(Paths.Long(path));
            return info.Exists ? info.Length + "/" + info.LastWriteTimeUtc.Ticks : "fehlt";
        }

        private const int InMemoryLimit = 32 * 1024 * 1024;

        private static ManifestFile Add(ZipArchive zip, ArchiveItem item, Dictionary<string, string> stamps, List<Problem> problems, CancellationToken cancel)
        {
            string path = item.File.Source;
            try
            {
                // Kleine Dateien zuerst ganz lesen: So lässt sich bei gleichzeitiger Änderung ein neuer Versuch machen.
                for (int attempt = 1; ; attempt++)
                {
                    string before = Stamp(path);
                    using (FileStream source = OpenSource(path))
                    {
                        if (source.Length > InMemoryLimit)
                        {
                            ManifestFile large = WriteEntry(zip, item, source, cancel);
                            if (Stamp(path) != before) break;
                            stamps[path] = before;
                            return large;
                        }
                        var content = new MemoryStream();
                        try { source.CopyTo(content); }
                        catch (IOException ex) { throw new SourceReadException(ex); }
                        if (Stamp(path) == before)
                        {
                            content.Position = 0;
                            stamps[path] = before;
                            return WriteEntry(zip, item, content, cancel);
                        }
                    }
                    if (attempt == 3) break;
                    cancel.WaitHandle.WaitOne(200);
                    cancel.ThrowIfCancellationRequested();
                }
                problems.Add(new Problem(path, L.T("Nicht gesichert: Die Datei wurde währenddessen verändert.", "Not backed up: the file was changed in the meantime.")));
            }
            catch (SourceReadException ex) { problems.Add(new Problem(path, L.T("Nicht gesichert: ", "Not backed up: ") + ex.InnerException.Message)); }
            return null;
        }

        private static FileStream OpenSource(string path)
        {
            try { return new FileStream(Paths.Long(path), FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, 131072); }
            catch (IOException ex) { throw new SourceReadException(ex); }
            catch (UnauthorizedAccessException ex) { throw new SourceReadException(ex); }
        }

        /// <summary>
        /// Eine Datenbank ist nur zusammen mit ihren -wal/-shm-Dateien brauchbar.
        /// Passt ein Teil nicht mehr zum anderen, zählt die ganze Gruppe als nicht gesichert.
        /// </summary>
        private static void DropInconsistentDatabases(IList<ArchiveItem> items, Manifest manifest, Dictionary<string, string> stamps, List<Problem> problems)
        {
            foreach (var group in items.GroupBy(i => RestoreEngine.DatabaseOf(i.File.Source), StringComparer.OrdinalIgnoreCase).Where(g => g.Count() > 1))
            {
                if (group.All(i => stamps.ContainsKey(i.File.Source) && stamps[i.File.Source] == Stamp(i.File.Source))) continue;
                foreach (ArchiveItem item in group)
                    manifest.Files.RemoveAll(f => f.Part == item.PartId && f.Location == item.LocationId && f.Path == item.File.Relative);
                problems.Add(new Problem(group.Key, L.T("Nicht gesichert: Die Datenbank wurde währenddessen verändert.", "Not backed up: the database was changed in the meantime.")));
            }
        }

        private sealed class SourceReadException : Exception
        {
            public SourceReadException(Exception inner) : base(inner.Message, inner) { }
        }

        private static ManifestFile WriteEntry(ZipArchive zip, ArchiveItem item, Stream source, CancellationToken cancel)
        {
            ZipArchiveEntry entry = zip.CreateEntry(Manifest.EntryFor(item.PartId, item.LocationId, item.File.Relative));
            DateTime local = item.File.ModifiedUtc.ToLocalTime();
            if (local.Year >= 1980 && local.Year <= 2107) entry.LastWriteTime = local;
            long size = 0;
            using (SHA256 sha = SHA256.Create())
            using (Stream target = entry.Open())
            {
                var buffer = new byte[131072];
                while (true)
                {
                    cancel.ThrowIfCancellationRequested();
                    int read;
                    // Lesefehler der Quelle betreffen nur diese Datei, Schreibfehler im Ziel das ganze Backup.
                    try { read = source.Read(buffer, 0, buffer.Length); }
                    catch (IOException ex) { throw new SourceReadException(ex); }
                    if (read == 0) break;
                    sha.TransformBlock(buffer, 0, read, null, 0);
                    target.Write(buffer, 0, read);
                    size += read;
                }
                sha.TransformFinalBlock(buffer, 0, 0);
                return new ManifestFile
                {
                    Part = item.PartId, Location = item.LocationId, Path = item.File.Relative, Size = size,
                    ModifiedUtc = item.File.ModifiedUtc.ToString("o", CultureInfo.InvariantCulture),
                    ReadOnly = item.File.ReadOnly, Sha256 = Format.Hex(sha.Hash)
                };
            }
        }

        internal static void Report(IProgress<ProgressInfo> progress, long done, long total, string text)
        {
            if (progress != null) progress.Report(new ProgressInfo { Done = done, Total = total, Text = text });
        }

        internal static void TryDelete(string path)
        {
            try { File.Delete(path); }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }
    }

    public static class AppInfo
    {
        public const string Name = "iRbackup";
        public const string Version = "1.3.0";
        /// <summary>Zusatz in der Fusszeile, solange das Tool noch kaum erprobt ist.</summary>
        public const string Stage = "Preview";
    }

    public static class Json
    {
        private static JavaScriptSerializer New() { return new JavaScriptSerializer { MaxJsonLength = int.MaxValue }; }
        public static string Serialize(object value) { return New().Serialize(value); }
        public static T Deserialize<T>(string json) { return New().Deserialize<T>(json); }
    }

    public static class Format
    {
        public static string Size(long bytes)
        {
            if (bytes < 1024) return bytes + " B";
            string[] units = { "KB", "MB", "GB", "TB" };
            double value = bytes / 1024.0;
            int unit = 0;
            while (value >= 1000 && unit < units.Length - 1) { value /= 1024; unit++; }
            return value.ToString(value < 10 ? "0.0" : "0", CultureInfo.GetCultureInfo("de-CH")) + " " + units[unit];
        }

        public static string Hex(byte[] bytes) { return BitConverter.ToString(bytes).Replace("-", "").ToLowerInvariant(); }
    }
}
