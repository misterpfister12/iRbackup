using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;

namespace IRacingBackup
{
    /// <summary>
    /// Vergleicht den Katalog mit dem, was auf diesem PC wirklich liegt. Der Bericht enthält Ordner- und Dateinamen,
    /// aber keine Inhalte; Benutzer- und Computername werden ersetzt.
    /// </summary>
    public static class Inspector
    {
        private const int MaxLines = 60;

        public static string[] DefaultRoots()
        {
            string profile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            string local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            return new[]
            {
                Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments),
                Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
                local, Path.Combine(local, "Programs"), Path.Combine(profile, @"AppData\LocalLow"),
                Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData),
                Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),
                Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86)
            };
        }

        public static string Report(BackupEngine engine, IEnumerable<string> searchRoots, CancellationToken cancel)
        {
            var text = new StringBuilder();
            text.AppendLine(L.T("iRbackup – Prüfbericht", "iRbackup – Inspection report"));
            text.AppendLine("Version " + AppInfo.Version + L.T(", Speicherorte Stand ", ", locations as of ") + Catalog.Date + L.T(", erstellt ", ", created ") + DateTime.Now.ToString("dd.MM.yyyy HH:mm"));
            text.AppendLine(L.T("Enthält Ordner- und Dateinamen, keine Dateiinhalte.", "Contains folder and file names, no file contents."));
            text.AppendLine(Liveries(engine));
            List<string> roots = searchRoots.Where(r => !string.IsNullOrEmpty(r)).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
            foreach (AppDefinition app in engine.Apps)
            {
                cancel.ThrowIfCancellationRequested();
                Describe(text, engine, app, roots, cancel);
            }
            return Mask(text.ToString());
        }

        /// <summary>Zeigt, ob der ID-Filter greift: wie viele Dateien tragen die eigene ID, wie viele fremde, wie viele keine?</summary>
        private static string Liveries(BackupEngine engine)
        {
            string own = OwnerId.Detect(engine.Resolver);
            LiveryStats all = engine.InspectLiveries(new string[0]), filtered = engine.InspectLiveries(new[] { own ?? "0" });
            int named = own == null ? 0 : engine.CountLiveries(own);
            return "Liveries: " + L.T("erkannte iRacing-ID {0}; {1} Dateien, davon {2} eigene, {3} frei benannte, {4} fremde ({5} von Teams)",
                "detected iRacing ID {0}; {1} files, {2} own, {3} without ID, {4} of others ({5} of teams)",
                own ?? L.T("keine", "none"), all.Own, named, filtered.Own - named, filtered.Foreign, filtered.ForeignTeams);
        }

        private static void Describe(StringBuilder text, BackupEngine engine, AppDefinition app, List<string> roots, CancellationToken cancel)
        {
            InstalledApp installed = InstalledApps.Find(app.UninstallPattern);
            if (installed == null && !app.Parts.SelectMany(p => p.Locations).Any(l => Directory.Exists(Paths.Long(engine.Resolver.Resolve(l.Template))))
                && !roots.SelectMany(ChildFolders).Any(d => Regex.IsMatch(Path.GetFileName(d), app.SearchPattern, RegexOptions.IgnoreCase))) return;
            text.AppendLine().AppendLine("==== " + app.Name + " ====");
            text.AppendLine(L.T("Installiert: ", "Installed: ") + (installed == null ? (InstalledApps.IsInstalled(app, engine.Resolver) ? L.T("ja, ohne Eintrag in Windows, Version ", "yes, without an entry in Windows, version ") + InstalledApps.VersionOf(app, engine.Resolver) : L.T("nicht gefunden", "not found"))
                : installed.Name + ", Version " + InstalledApps.VersionOf(app, engine.Resolver) + L.T(", Ordner ", ", folder ") + (installed.Folder.Length == 0 ? L.T("unbekannt", "unknown") : installed.Folder)));

            var pattern = new Regex(app.SearchPattern, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
            text.AppendLine(L.T("Laufende Prozesse: ", "Running processes: ") + Join(ProcessNames(pattern).Select(n =>
                n + (app.Processes.Any(p => InstalledApps.IsProcess(p, n)) ? "" : L.T(" (nicht im Katalog)", " (not in catalog)")))));

            var problems = new List<Problem>();
            var covered = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var locations = new List<string>();
            foreach (BackupPart part in app.Parts)
                foreach (SourceLocation location in part.Locations)
                {
                    string root = engine.Resolver.Resolve(location.Template);
                    List<ScannedFile> files = Scanner.Scan(root, location, problems, cancel);
                    foreach (ScannedFile file in files) covered.Add(file.Source);
                    // «Dokumente» als Ganzes gehört nicht dem Programm und wird nicht aufgelistet.
                    if (!location.TopOnly || location.Template.IndexOf('\\') >= 0) locations.Add(root);
                    text.AppendLine("  [" + part.Id + "/" + location.Id + "] " + root + ": "
                        + (!Directory.Exists(Paths.Long(root)) ? L.T("fehlt", "missing") : files.Count + L.T(" Dateien, ", " files, ") + Format.Size(files.Sum(f => f.Size))));
                }

            // Nur die äussersten Ordner auflisten; die übrigen liegen darin.
            List<string> outer = locations.Distinct(StringComparer.OrdinalIgnoreCase)
                .Where(l => !locations.Any(o => !string.Equals(o, l, StringComparison.OrdinalIgnoreCase) && Paths.IsSameOrInside(l, o))).ToList();
            foreach (string root in outer.Where(r => Directory.Exists(Paths.Long(r))))
            {
                text.AppendLine(L.T("  Inhalt von ", "  Contents of ") + root);
                List<ScannedFile> all = Scanner.Scan(root, new SourceLocation(), problems, cancel);
                var groups = all.GroupBy(f => f.Relative.IndexOf('\\') < 0 ? f.Relative : f.Relative.Substring(0, f.Relative.IndexOf('\\')) + "\\")
                    .OrderBy(g => !g.Key.EndsWith("\\")).ThenBy(g => g.Key, StringComparer.OrdinalIgnoreCase).ToList();
                foreach (var group in groups.Take(MaxLines))
                {
                    List<ScannedFile> missing = group.Where(f => !covered.Contains(f.Source)).ToList();
                    text.AppendLine("    " + group.Key + "  " + group.Count() + L.T(" Dateien, ", " files, ") + Format.Size(group.Sum(f => f.Size))
                        + (missing.Count == 0 ? "" : L.T("  -> nicht erfasst: ", "  -> not covered: ") + missing.Count + " (" + Join(missing
                            .GroupBy(f => Path.GetExtension(f.Relative).ToLowerInvariant()).OrderByDescending(e => e.Count()).Take(6)
                            .Select(e => e.Count() + "x " + (e.Key.Length == 0 ? L.T("ohne Endung", "no extension") : e.Key))) + ")"));
                }
                if (groups.Count > MaxLines) text.AppendLine("    … " + (groups.Count - MaxLines) + L.T(" weitere", " more"));
            }

            text.AppendLine(L.T("  Weitere passende Ordner:", "  Other matching folders:"));
            List<string> others = FindFolders(roots, pattern).Where(f => !outer.Any(o => Paths.IsSameOrInside(f, o))).ToList();
            foreach (string folder in others.Take(MaxLines)) text.AppendLine("    " + folder + ": " + Join(ChildNames(folder).Take(25)));
            if (others.Count == 0) text.AppendLine("    " + L.T("keine", "none"));
            foreach (Problem problem in problems.GroupBy(p => p.Path).Select(g => g.First()).Take(MaxLines))
                text.AppendLine("  Problem: " + problem.Path + ": " + problem.Message);
        }

        private static string Join(IEnumerable<string> values)
        {
            string joined = string.Join(", ", values);
            return joined.Length == 0 ? L.T("keine", "none") : joined;
        }

        private static List<string> ProcessNames(Regex pattern)
        {
            var names = new SortedSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (Process process in Process.GetProcesses())
                using (process)
                    if (pattern.IsMatch(process.ProcessName)) names.Add(process.ProcessName);
            return names.ToList();
        }

        /// <summary>Sucht in den üblichen Ordnern und eine Ebene darunter (z. B. Hersteller\Programm).</summary>
        private static IEnumerable<string> FindFolders(IEnumerable<string> roots, Regex pattern)
        {
            var found = new SortedSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (string root in roots)
                foreach (string first in ChildFolders(root))
                    if (pattern.IsMatch(Path.GetFileName(first))) found.Add(first);
                    else foreach (string second in ChildFolders(first).Where(d => pattern.IsMatch(Path.GetFileName(d)))) found.Add(second);
            return found;
        }

        private static string[] ChildFolders(string folder)
        {
            try { return Directory.GetDirectories(folder); }
            catch (IOException) { return new string[0]; }
            catch (UnauthorizedAccessException) { return new string[0]; }
        }

        private static IEnumerable<string> ChildNames(string folder)
        {
            try
            {
                // Ordner zuerst: Sie sagen mehr als Hunderte Programmdateien.
                return new DirectoryInfo(folder).GetFileSystemInfos().OrderBy(e => (e.Attributes & FileAttributes.Directory) == 0)
                    .Select(e => e.Name + ((e.Attributes & FileAttributes.Directory) != 0 ? "\\" : "")).ToList();
            }
            catch (IOException) { return new[] { L.T("nicht lesbar", "not readable") }; }
            catch (UnauthorizedAccessException) { return new[] { L.T("nicht lesbar", "not readable") }; }
        }

        private static string Mask(string text)
        {
            text = ReplaceAll(text, Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "%USERPROFILE%");
            text = ReplaceAll(text, Environment.MachineName, "<PC>");
            return Environment.UserName.Length < 3 ? text : ReplaceAll(text, Environment.UserName, "<Benutzer>");
        }

        private static string ReplaceAll(string text, string value, string by)
        {
            return string.IsNullOrEmpty(value) ? text : Regex.Replace(text, Regex.Escape(value), by, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        }
    }
}
