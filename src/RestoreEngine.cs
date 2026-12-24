using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Threading;

namespace IRacingBackup
{
    /// <summary>Ein geöffnetes Backup. Prüfsummen vergleicht der Aufrufer, denn ZipArchive prüft sie nicht selbst.</summary>
    public sealed class BackupArchive : IDisposable
    {
        private readonly ZipArchive _zip;
        private readonly Dictionary<string, ZipArchiveEntry> _entries;

        public string Path { get; private set; }
        public Manifest Manifest { get; private set; }

        private BackupArchive(string path, ZipArchive zip, Manifest manifest)
        {
            Path = path;
            _zip = zip;
            Manifest = manifest;
            _entries = new Dictionary<string, ZipArchiveEntry>(StringComparer.Ordinal);
            foreach (ZipArchiveEntry entry in zip.Entries) _entries[entry.FullName] = entry;
        }

        /// <param name="password">null, wenn (noch) keines bekannt ist. Bei verschlüsselten Backups folgt dann eine PasswordException.</param>
        public static BackupArchive Open(string path, string password = null)
        {
            Stream stream = null;
            ZipArchive zip = null;
            try
            {
                stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
                if (Vault.IsEncrypted(stream)) stream = new DecryptingStream(stream, password);
                zip = new ZipArchive(stream, ZipArchiveMode.Read, false, Encoding.UTF8);
                ZipArchiveEntry entry = zip.GetEntry(Manifest.EntryName);
                if (entry == null) throw new UserException(L.T("Diese ZIP-Datei wurde nicht mit {0} erstellt.", "This ZIP file was not created with {0}.", AppInfo.Name));
                Manifest manifest;
                using (var reader = new StreamReader(entry.Open(), Encoding.UTF8)) manifest = Json.Deserialize<Manifest>(reader.ReadToEnd());
                if (manifest == null || manifest.Files == null || manifest.Apps == null || manifest.Format < 1)
                    throw new UserException(L.T("Das Inhaltsverzeichnis des Backups ist beschädigt.", "The table of contents of this backup is damaged."));
                if (manifest.Format > Manifest.CurrentFormat)
                    throw new UserException(L.T("Dieses Backup stammt von einer neueren Version von {0}. Bitte die neuste EXE verwenden.",
                        "This backup was made with a newer version of {0}. Please use the latest EXE.", AppInfo.Name));
                if (manifest.Apps.Any(a => a == null || a.Id == null || a.Name == null)
                    || manifest.Files.Any(f => f == null || f.Part == null || f.Location == null || f.Path == null || f.Sha256 == null))
                    throw new UserException(L.T("Das Inhaltsverzeichnis des Backups ist beschädigt.", "The table of contents of this backup is damaged."));
                return new BackupArchive(path, zip, manifest);
            }
            catch (Exception ex)
            {
                if (zip != null) zip.Dispose();
                if (stream != null) stream.Dispose();
                if (ex is UserException) throw;
                if (ex is InvalidDataException || ex is ArgumentException || ex is InvalidOperationException || ex is FormatException)
                    throw new UserException(L.T("Das Backup ist beschädigt oder keine gültige ZIP-Datei.", "The backup is damaged or not a valid ZIP file."), ex);
                if (ex is IOException || ex is UnauthorizedAccessException)
                    throw new UserException(L.T("Das Backup kann nicht gelesen werden: ", "The backup cannot be read: ") + ex.Message, ex);
                throw;
            }
        }

        /// <summary>Die mitgesicherte Programmliste oder null. Nur verschlüsselte Backups enthalten eine.</summary>
        public string ReadSoftwareList()
        {
            ZipArchiveEntry entry;
            if (!_entries.TryGetValue(Manifest.ListName, out entry)) return null;
            using (var reader = new StreamReader(entry.Open(), Encoding.UTF8)) return reader.ReadToEnd();
        }

        /// <summary>Kopiert den Inhalt und liefert die SHA-256-Prüfsumme des Gelesenen.</summary>
        public string CopyTo(ManifestFile file, Stream target)
        {
            ZipArchiveEntry entry;
            if (!_entries.TryGetValue(Manifest.EntryFor(file.Part, file.Location, file.Path), out entry))
                throw new InvalidDataException(L.T("Die Datei fehlt im Backup.", "The file is missing from the backup."));
            using (SHA256 sha = SHA256.Create())
            using (Stream source = entry.Open())
            {
                var buffer = new byte[131072];
                int read;
                while ((read = source.Read(buffer, 0, buffer.Length)) > 0)
                {
                    sha.TransformBlock(buffer, 0, read, null, 0);
                    target.Write(buffer, 0, read);
                }
                sha.TransformFinalBlock(buffer, 0, 0);
                return Format.Hex(sha.Hash);
            }
        }

        public void Dispose() { _zip.Dispose(); }
    }

    public sealed class RestoreItem
    {
        public ManifestFile File;
        public string Root;
        public string Target;
    }

    public sealed class RestoreResult
    {
        public int FileCount;
        /// <summary>null, wenn nichts überschrieben wurde.</summary>
        public string SafetyBackup;
        public List<Problem> Problems;
    }

    public sealed class RestoreEngine
    {
        private readonly BackupEngine _backup;

        public RestoreEngine(BackupEngine backup) { _backup = backup; }

        /// <summary>Zielpfade kommen nur aus dem Katalog. Ein manipuliertes Backup kann nicht ausserhalb schreiben.</summary>
        public List<RestoreItem> Plan(Manifest manifest, ICollection<string> partIds)
        {
            var items = new List<RestoreItem>();
            foreach (ManifestFile file in manifest.Files.Where(f => partIds.Contains(f.Part)))
            {
                BackupPart part = Catalog.FindPart(_backup.Apps, file.Part);
                SourceLocation location = part == null ? null : part.Locations.FirstOrDefault(l => l.Id == file.Location);
                if (location == null)
                    throw new UserException(L.T("Dieses Backup enthält Daten, die diese Version nicht kennt ({0}). Bitte die neuste EXE verwenden.",
                        "This backup contains data unknown to this version ({0}). Please use the latest EXE.", file.Part + "/" + file.Location));
                // Exclude bleibt hier aussen vor, damit ein später ergänzter Ausschluss alte Backups nicht unlesbar macht.
                if (!IsSafeRelative(file.Path) || (location.Include != null && !PathPattern.Parse(location.Include).Any(p => p.Matches(file.Path))))
                    throw new UserException(L.T("Das Backup enthält einen unzulässigen Pfad und wird nicht wiederhergestellt: ", "The backup contains an illegal path and will not be restored: ") + file.Path);
                if (_backup.Resolver.IsUnset(location.Template))
                    throw new UserException(L.T("Für {0} ist noch kein Ordner festgelegt. Bitte ihn zuerst im Register «Sichern» über «Ordner …» wählen.",
                        "No folder is set for {0} yet. Please choose it first on the \"Backup\" tab using \"Folders …\".", Catalog.FindAppOfPart(_backup.Apps, file.Part).Name));
                string root = _backup.Resolver.Resolve(location.Template);
                items.Add(new RestoreItem { File = file, Root = root, Target = root + "\\" + file.Path });
            }
            return items;
        }

        /// <summary>
        /// Vergleicht die Versionen im Backup mit den installierten. Einstellungen einer anderen Version
        /// versteht ein Programm unter Umständen nicht.
        /// </summary>
        /// <param name="installed">Liefert die installierte Version, "" = installiert, aber Version unbekannt, null = nicht installiert.</param>
        public static List<string> VersionNotes(Manifest manifest, IEnumerable<AppDefinition> apps, Func<AppDefinition, string> installed)
        {
            var notes = new List<string>();
            foreach (AppDefinition app in apps)
            {
                ManifestApp saved = manifest.Apps.FirstOrDefault(a => a.Id == app.Id);
                string before = saved == null || InstalledApps.IsPlaceholder(saved.Version) ? null : saved.Version;
                string now = installed(app);
                if (now == null)
                    notes.Add(app.Name + ": " + (before == null ? L.T("nicht installiert", "not installed")
                        : L.T("nicht installiert, im Backup {0}", "not installed, backup has {0}", before)));
                else if (before != null && now.Length > 0 && now != before)
                    notes.Add(app.Name + ": " + L.T("installiert {0}, im Backup {1}", "installed {0}, backup has {1}", now, before));
            }
            return notes;
        }

        internal static bool IsSafeRelative(string path)
        {
            if (string.IsNullOrEmpty(path)) return false;
            if (path.IndexOfAny(new[] { '/', ':', '*', '?', '"', '<', '>', '|' }) >= 0 || path.Any(c => c < 32)) return false;
            return path.Split('\\').All(s => s.Length > 0 && s != "." && s != "..");
        }

        private static string ExistingParent(string file)
        {
            string dir = file.Substring(0, file.LastIndexOf('\\'));
            while (!Directory.Exists(Paths.Long(dir)) && dir.LastIndexOf('\\') > 2) dir = dir.Substring(0, dir.LastIndexOf('\\'));
            return dir;
        }

        /// <summary>true, wenn mindestens ein Ziel nur mit Administratorrechten beschreibbar ist. Ändert nichts.</summary>
        public static bool NeedsElevation(IEnumerable<RestoreItem> items)
        {
            List<RestoreItem> list = items.ToList();
            foreach (string dir in list.Select(i => ExistingParent(i.Target)).Distinct(StringComparer.OrdinalIgnoreCase))
            {
                try
                {
                    using (new FileStream(Paths.Long(dir + "\\~schreibtest-" + Guid.NewGuid().ToString("N")), FileMode.CreateNew,
                        FileAccess.Write, FileShare.None, 1, FileOptions.DeleteOnClose)) { }
                }
                catch (UnauthorizedAccessException) { return true; }
                catch (IOException) { }
            }
            foreach (RestoreItem item in list)
            {
                string target = Paths.Long(item.Target);
                if (!File.Exists(target) || (File.GetAttributes(target) & FileAttributes.ReadOnly) != 0) continue;
                try { using (new FileStream(target, FileMode.Open, FileAccess.Write, FileShare.ReadWrite | FileShare.Delete)) { } }
                catch (UnauthorizedAccessException) { return true; }
                catch (IOException) { }
            }
            return false;
        }

        /// <param name="beforeWrite">Wird nach der Sicherheitskopie aufgerufen; ab hier ist Abbrechen nicht mehr möglich.</param>
        public RestoreResult Restore(BackupArchive archive, IList<RestoreItem> items, string safetyFolder,
            IProgress<ProgressInfo> progress, Action beforeWrite, CancellationToken cancel)
        {
            if (items.Count == 0) throw new UserException(L.T("In der Auswahl sind keine Dateien enthalten.", "The selection contains no files."));
            var result = new RestoreResult { Problems = new List<Problem>() };
            HashSet<string> targets = new HashSet<string>(items.Select(i => i.Target), StringComparer.OrdinalIgnoreCase);

            // Alles sichern, was gleich überschrieben oder entfernt wird.
            List<List<RestoreItem>> groups = items.GroupBy(i => DatabaseOf(i.Target), StringComparer.OrdinalIgnoreCase).Select(g => g.ToList()).ToList();
            var existing = new List<ArchiveItem>();
            foreach (List<RestoreItem> group in groups)
            {
                foreach (RestoreItem item in group) AddExisting(existing, item, "");
                RestoreItem database = Database(group);
                foreach (string suffix in StaleSidecars(database, targets)) AddExisting(existing, database, suffix);
            }
            if (existing.Count > 0)
            {
                var problems = new List<Problem>();
                BackupResult safety = _backup.Write(existing, problems, safetyFolder, true, progress, cancel);
                if (problems.Count > 0)
                {
                    BackupEngine.TryDelete(safety.ZipPath);
                    throw new UserException(L.T("Der aktuelle Stand liess sich nicht vollständig sichern, deshalb wurde nichts verändert.\r\n\r\n", "The current state could not be saved completely, so nothing was changed.\r\n\r\n")
                        + string.Join("\r\n", problems.Take(10)));
                }
                result.SafetyBackup = safety.ZipPath;
            }

            cancel.ThrowIfCancellationRequested();
            if (beforeWrite != null) beforeWrite();

            long total = items.Sum(i => i.File.Size), done = 0;
            foreach (List<RestoreItem> group in groups)
            {
                BackupEngine.Report(progress, done, total, L.T("Wiederherstellen: ", "Restoring: ") + group[0].File.Path);
                try
                {
                    WriteGroup(archive, group, StaleSidecars(Database(group), targets));
                    result.FileCount += group.Count;
                }
                catch (Exception ex)
                {
                    if (!(ex is IOException || ex is UnauthorizedAccessException || ex is InvalidDataException || ex is Win32Exception)) throw;
                    foreach (RestoreItem item in group) result.Problems.Add(new Problem(item.Target, L.T("Nicht wiederhergestellt: ", "Not restored: ") + ex.Message));
                }
                done += group.Sum(i => i.File.Size);
            }
            return result;
        }

        private static readonly string[] SidecarSuffixes = { "-wal", "-shm" };

        /// <summary>Pfad der SQLite-Datenbank, zu der eine -wal/-shm-Datei gehört; sonst der Pfad selbst.</summary>
        internal static string DatabaseOf(string path)
        {
            string suffix = SidecarSuffixes.FirstOrDefault(s => path.EndsWith(s, StringComparison.OrdinalIgnoreCase));
            return suffix == null ? path : path.Substring(0, path.Length - suffix.Length);
        }

        private static RestoreItem Database(List<RestoreItem> group)
        {
            return group.FirstOrDefault(i => DatabaseOf(i.Target) == i.Target);
        }

        /// <summary>
        /// -wal/-shm-Dateien auf dem PC, die nicht im Backup sind. Sie gehören zum alten Stand
        /// und würden die zurückgespielte Datenbank beschädigen.
        /// </summary>
        private static List<string> StaleSidecars(RestoreItem database, HashSet<string> targets)
        {
            if (database == null) return new List<string>();
            return SidecarSuffixes.Where(s => !targets.Contains(database.Target + s) && File.Exists(Paths.Long(database.Target + s))).ToList();
        }

        private static void AddExisting(List<ArchiveItem> list, RestoreItem item, string suffix)
        {
            var info = new FileInfo(Paths.Long(item.Target + suffix));
            if (!info.Exists) return;
            list.Add(new ArchiveItem
            {
                PartId = item.File.Part, LocationId = item.File.Location,
                File = new ScannedFile
                {
                    Source = item.Target + suffix, Relative = item.File.Path + suffix, Size = info.Length,
                    ModifiedUtc = info.LastWriteTimeUtc, ReadOnly = info.IsReadOnly
                }
            });
        }

        /// <summary>
        /// Schreibt und prüft zuerst alles daneben. Eine einzelne Datei wird dann in einem Schritt ersetzt.
        /// Eine Datenbank mit Begleitdateien wird als Ganzes getauscht oder bei einem Fehler als Ganzes zurückgestellt.
        /// </summary>
        private static void WriteGroup(BackupArchive archive, List<RestoreItem> group, List<string> stale)
        {
            var temps = new List<string>();
            try
            {
                foreach (RestoreItem item in group) temps.Add(WriteTemp(archive, item));
                if (group.Count == 1 && stale.Count == 0) Replace(temps[0], Paths.Long(group[0].Target));
                else Swap(group, temps, stale);
            }
            finally { foreach (string temp in temps) BackupEngine.TryDelete(temp); }

            foreach (RestoreItem item in group.Where(i => i.File.ReadOnly))
                File.SetAttributes(Paths.Long(item.Target), File.GetAttributes(Paths.Long(item.Target)) | FileAttributes.ReadOnly);
        }

        private static string TempName(string target)
        {
            return target.Substring(0, target.LastIndexOf('\\')) + "\\~irb-" + Guid.NewGuid().ToString("N") + ".tmp";
        }

        private static string WriteTemp(BackupArchive archive, RestoreItem item)
        {
            string target = Paths.Long(item.Target);
            Directory.CreateDirectory(target.Substring(0, target.LastIndexOf('\\')));
            string temp = TempName(target);
            try
            {
                using (var stream = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                {
                    if (archive.CopyTo(item.File, stream) != item.File.Sha256)
                        throw new InvalidDataException(L.T("Die Datei im Backup ist beschädigt.", "The file in the backup is damaged."));
                    stream.Flush(true);
                }
                DateTime modified;
                if (DateTime.TryParse(item.File.ModifiedUtc, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out modified)
                    && modified.Year > 1601)
                    File.SetLastWriteTimeUtc(temp, modified.ToUniversalTime());
                return temp;
            }
            catch
            {
                BackupEngine.TryDelete(temp);
                throw;
            }
        }

        private static void Replace(string temp, string target)
        {
            bool wasReadOnly = false;
            if (File.Exists(target))
            {
                FileAttributes attributes = File.GetAttributes(target);
                wasReadOnly = (attributes & FileAttributes.ReadOnly) != 0;
                if (wasReadOnly) File.SetAttributes(target, attributes & ~FileAttributes.ReadOnly);
            }
            try { Move(temp, target); }
            catch (Win32Exception)
            {
                if (wasReadOnly) File.SetAttributes(target, File.GetAttributes(target) | FileAttributes.ReadOnly);
                throw;
            }
        }

        private static void Swap(List<RestoreItem> group, List<string> temps, List<string> stale)
        {
            List<string> targets = group.Select(i => Paths.Long(i.Target)).ToList();
            string database = Paths.Long(DatabaseOf(group[0].Target));
            var aside = new List<KeyValuePair<string, string>>();
            var placed = new List<string>();
            try
            {
                foreach (string old in targets.Where(File.Exists).Concat(stale.Select(s => database + s)))
                {
                    string parked = TempName(old);
                    Move(old, parked);
                    aside.Add(new KeyValuePair<string, string>(old, parked));
                }
                for (int i = 0; i < temps.Count; i++)
                {
                    Move(temps[i], targets[i]);
                    placed.Add(targets[i]);
                }
            }
            catch (Win32Exception)
            {
                foreach (string file in placed) BackupEngine.TryDelete(file);
                foreach (var pair in aside) Move(pair.Value, pair.Key);
                throw;
            }
            foreach (var pair in aside)
            {
                File.SetAttributes(pair.Value, FileAttributes.Normal);
                BackupEngine.TryDelete(pair.Value);
            }
        }

        private static void Move(string from, string to)
        {
            // 1 = ersetzen, 8 = erst nach dem Schreiben zurückkehren
            if (!Native.MoveFileEx(from, to, 1 | 8)) throw new Win32Exception(Marshal.GetLastWin32Error());
        }
    }
}
