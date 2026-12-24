using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using Microsoft.Win32;

namespace IRacingBackup
{
    public sealed class InstalledApp
    {
        public string Name;
        public string Version;
        public string Publisher;
        /// <summary>Installationsordner oder leer.</summary>
        public string Folder;
        /// <summary>Treiberteile und Ähnliches, die Windows unter «Installierte Apps» nicht zeigt.</summary>
        public bool Hidden;
    }

    /// <summary>Was laut Windows installiert ist. Die Registrierung wird einmal gelesen und bis Refresh behalten.</summary>
    public static class InstalledApps
    {
        private static readonly object Gate = new object();
        private static List<InstalledApp> _all;

        public static void Refresh() { lock (Gate) _all = null; }

        public static List<InstalledApp> All()
        {
            lock (Gate) return _all ?? (_all = Read());
        }

        private static List<InstalledApp> Read()
        {
            var apps = new List<InstalledApp>();
            foreach (RegistryHive hive in new[] { RegistryHive.LocalMachine, RegistryHive.CurrentUser })
                foreach (RegistryView view in new[] { RegistryView.Registry64, RegistryView.Registry32 })
                    using (RegistryKey root = RegistryKey.OpenBaseKey(hive, view))
                    using (RegistryKey list = root.OpenSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall"))
                    {
                        if (list == null) continue;
                        foreach (string id in list.GetSubKeyNames())
                            using (RegistryKey key = list.OpenSubKey(id))
                            {
                                string name = key == null ? null : key.GetValue("DisplayName") as string;
                                if (string.IsNullOrWhiteSpace(name)) continue;
                                object component = key.GetValue("SystemComponent");
                                apps.Add(new InstalledApp
                                {
                                    Name = name.Trim(), Version = (key.GetValue("DisplayVersion") as string ?? "").Trim(),
                                    Publisher = (key.GetValue("Publisher") as string ?? "").Trim(), Folder = FolderOf(key),
                                    Hidden = (component is int && (int)component == 1) || key.GetValue("ParentKeyName") != null
                                });
                            }
                    }
            // HKCU zeigt in beiden Ansichten dasselbe.
            return apps.GroupBy(a => a.Name + "|" + a.Version + "|" + a.Folder, StringComparer.OrdinalIgnoreCase).Select(g => g.First()).ToList();
        }

        /// <summary>Viele Installationen nennen den Ordner nicht. Dann verraten ihn das Symbol oder das Deinstallationsprogramm.</summary>
        private static string FolderOf(RegistryKey key)
        {
            string folder = (key.GetValue("InstallLocation") as string ?? "").Trim().Trim('"').TrimEnd('\\');
            if (folder.Length > 2) return folder;
            foreach (string value in new[] { "DisplayIcon", "UninstallString" })
            {
                Match match = Regex.Match(key.GetValue(value) as string ?? "", @"^\s*""?([A-Za-z]:\\[^""<>|]+?\.(?:exe|ico))", RegexOptions.IgnoreCase);
                if (!match.Success) continue;
                string dir = Path.GetDirectoryName(match.Groups[1].Value);
                string windows = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
                if (dir != null && !Paths.IsSameOrInside(dir, windows) && dir.IndexOf(@"\Package Cache\", StringComparison.OrdinalIgnoreCase) < 0
                    && dir.IndexOf(@"\InstallShield Installation Information\", StringComparison.OrdinalIgnoreCase) < 0) return dir;
            }
            return "";
        }

        public static List<InstalledApp> FindAll(string namePattern)
        {
            var regex = new Regex(namePattern, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
            return All().Where(a => regex.IsMatch(a.Name)).OrderBy(a => a.Hidden)
                .ThenByDescending(a => SortKey(a.Version), StringComparer.Ordinal).ToList(); // alte Einträge bleiben nach Updates manchmal stehen
        }

        public static InstalledApp Find(string namePattern) { return FindAll(namePattern).FirstOrDefault(); }

        /// <summary>
        /// Programmordner für Programme, die ihre Einstellungen dort ablegen, auch auf anderen Laufwerken.
        /// Ein Ordner zählt nur, wenn die Programmdatei darin liegt.
        /// </summary>
        public static string LocateFolder(AppDefinition app)
        {
            var candidates = new List<string>(FindAll(app.UninstallPattern).Select(a => a.Folder));
            foreach (RegistryHive hive in new[] { RegistryHive.LocalMachine, RegistryHive.CurrentUser })
                using (RegistryKey root = RegistryKey.OpenBaseKey(hive, RegistryView.Registry64))
                using (RegistryKey key = root.OpenSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\App Paths\" + app.InstallExe))
                {
                    string exe = key == null ? null : key.GetValue(null) as string;
                    if (!string.IsNullOrEmpty(exe)) candidates.Add(ParentOf(exe.Trim('"')));
                }
            candidates.Add(RunningFolder(app.InstallExe));

            string x86 = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86);
            string standard = Path.Combine(x86, app.InstallFolder);
            candidates.Add(standard);
            candidates.Add(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), app.InstallFolder));
            foreach (DriveInfo drive in DriveInfo.GetDrives().Where(d => d.DriveType == DriveType.Fixed && d.IsReady))
                foreach (string parent in new[] { "", "Program Files (x86)", "Program Files", "Programme", "Programs", "Games", "Tools", "SimRacing" })
                    candidates.Add(Path.Combine(drive.Name, parent, app.InstallFolder));

            return candidates.FirstOrDefault(c => !string.IsNullOrEmpty(c) && File.Exists(c + "\\" + app.InstallExe)) ?? standard;
        }

        private static string ParentOf(string file)
        {
            int cut = file.LastIndexOf('\\');
            return cut < 3 ? "" : file.Substring(0, cut);
        }

        private static string RunningFolder(string exe)
        {
            foreach (Process process in Process.GetProcessesByName(Path.GetFileNameWithoutExtension(exe)))
                using (process)
                {
                    try { return ParentOf(process.MainModule.FileName); }
                    catch (System.ComponentModel.Win32Exception) { } // läuft mit höheren Rechten
                    catch (InvalidOperationException) { }
                }
            return "";
        }

        /// <summary>Registrierung, Programmdatei oder bekannter Ort: Eines davon genügt.</summary>
        public static bool IsInstalled(AppDefinition app, PathResolver resolver)
        {
            return Find(app.UninstallPattern) != null
                || (app.InstallRoot != null && File.Exists(resolver.Resolve("{" + app.InstallRoot + "}") + "\\" + app.InstallExe))
                || (app.InstalledAt ?? new string[0]).Select(resolver.Resolve).Any(p => File.Exists(p) || Directory.Exists(p));
        }

        /// <summary>
        /// Bevorzugt die Angabe von Windows. Manche Programmdateien tragen nämlich immer «1.0.0.0», z. B. SimHub.
        /// Nur wo der Katalog es ausdrücklich nennt, geht die Datei vor.
        /// </summary>
        public static string VersionOf(AppDefinition app, PathResolver resolver)
        {
            InstalledApp installed = Find(app.UninstallPattern);
            string folder = app.InstallRoot != null ? resolver.Resolve("{" + app.InstallRoot + "}") : installed == null ? "" : installed.Folder;
            string version = app.VersionFile == null || folder.Length == 0 ? null : FileVersion(folder + "\\" + app.VersionFile);
            if (version == null && app.VersionNames != null)
                version = Scanner.Scan(resolver.Resolve(app.VersionNames.Template), app.VersionNames, new List<Problem>(), System.Threading.CancellationToken.None)
                    .Select(f => Regex.Match(f.Relative, @"\d[\w.-]*(?=\.exe$)", RegexOptions.IgnoreCase).Value).Where(v => v.Length > 0).OrderByDescending(SortKey, StringComparer.Ordinal).FirstOrDefault();
            if (version == null && installed != null && installed.Version.Length > 0) version = installed.Version;
            if (version == null && app.InstallExe != null && folder.Length > 0) version = FileVersion(folder + "\\" + app.InstallExe);
            if (version == null) version = (app.InstalledAt ?? new string[0]).Select(resolver.Resolve).Select(FileVersion).FirstOrDefault(v => v != null);
            return version ?? "";
        }

        /// <summary>«1.0.0.0» ist die Vorgabe der Entwicklungsumgebung und sagt nichts aus.</summary>
        public static bool IsPlaceholder(string version) { return string.IsNullOrWhiteSpace(version) || version.Trim() == "1.0.0.0" || version.Trim() == "0.0.0.0"; }

        private static string FileVersion(string file)
        {
            if (!File.Exists(file)) return null;
            string version = FileVersionInfo.GetVersionInfo(file).FileVersion;
            return IsPlaceholder(version) ? null : version.Trim();
        }

        /// <summary>Macht «10.2» grösser als «9.13».</summary>
        internal static string SortKey(string version) { return Regex.Replace(version, @"\d+", m => m.Value.PadLeft(16, '0')); }

        /// <param name="pattern">Prozessname; ein Stern am Ende steht für wechselnde Versionsnummern.</param>
        public static bool IsProcess(string pattern, string name)
        {
            return pattern.EndsWith("*", StringComparison.Ordinal) ? name.StartsWith(pattern.Substring(0, pattern.Length - 1), StringComparison.OrdinalIgnoreCase)
                : string.Equals(name, pattern, StringComparison.OrdinalIgnoreCase);
        }

        public static List<string> Running(IEnumerable<AppDefinition> apps)
        {
            var processes = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (Process process in Process.GetProcesses()) using (process) processes.Add(process.ProcessName);
            return apps.Where(a => a.Processes.Any(p => processes.Any(n => IsProcess(p, n)))).Select(a => a.Name).ToList();
        }
    }

    /// <summary>Ergebnis der Suche für einen Teil eines Programms.</summary>
    public sealed class PartScan
    {
        public AppDefinition App;
        public BackupPart Part;
        /// <summary>Laut Windows installiert oder Programmdatei gefunden.</summary>
        public bool Installed;
        public string Version;
        public int Files;
        public long Size;
        /// <summary>Orte («Teil/Ort») mit Dateien.</summary>
        public List<string> Locations;
    }

    public static class Detector
    {
        /// <summary>Durchsucht alle Programme gleichzeitig. Ein Programm gilt als gefunden, wenn es installiert ist oder Dateien hat.</summary>
        public static List<PartScan> Scan(BackupEngine engine, System.Threading.CancellationToken cancel)
        {
            return engine.Apps.AsParallel().AsOrdered().WithDegreeOfParallelism(Math.Max(2, Math.Min(8, Environment.ProcessorCount)))
                .Select(app => ScanApp(engine, app, cancel)).ToList()
                .Where(parts => parts.Any(p => p.Installed || p.Files > 0)).SelectMany(parts => parts).ToList();
        }

        private static List<PartScan> ScanApp(BackupEngine engine, AppDefinition app, System.Threading.CancellationToken cancel)
        {
            bool installed = InstalledApps.IsInstalled(app, engine.Resolver);
            string version = InstalledApps.VersionOf(app, engine.Resolver);
            return app.Parts.Select(part =>
            {
                List<ArchiveItem> items = engine.Collect(new[] { part.Id }, new List<Problem>(), cancel);
                return new PartScan
                {
                    App = app, Part = part, Installed = installed, Version = version, Files = items.Count, Size = items.Sum(i => i.File.Size),
                    Locations = items.Select(i => i.PartId + "/" + i.LocationId).Distinct().ToList()
                };
            }).ToList();
        }
    }
}
