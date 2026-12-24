using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using Microsoft.Win32.SafeHandles;

namespace IRacingBackup
{
    internal static class Native
    {
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        public static extern bool MoveFileEx(string from, string to, int flags);

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        public static extern bool GetDiskFreeSpaceEx(string dir, out ulong free, out ulong total, out ulong totalFree);

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        public static extern SafeFileHandle CreateFile(string name, uint access, uint share, IntPtr security,
            uint disposition, uint flags, IntPtr template);

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        public static extern uint GetFinalPathNameByHandle(SafeFileHandle file, StringBuilder path, uint length, uint flags);

        [DllImport("mpr.dll", CharSet = CharSet.Unicode)]
        public static extern int WNetGetConnection(string localName, StringBuilder remoteName, ref int length);
    }

    public static class Paths
    {
        /// <summary>
        /// Erweiterte Schreibweise. Nur damit erreicht Windows Ordner mit Leerzeichen am Ende
        /// und Pfade über 260 Zeichen. Der Pfad muss absolut sein.
        /// </summary>
        public static string Long(string path)
        {
            if (path.StartsWith(@"\\?\", StringComparison.Ordinal)) return path;
            if (path.StartsWith(@"\\", StringComparison.Ordinal)) return @"\\?\UNC\" + path.Substring(2);
            return @"\\?\" + path;
        }

        public static string Short(string path)
        {
            if (path.StartsWith(@"\\?\UNC\", StringComparison.OrdinalIgnoreCase)) return @"\\" + path.Substring(8);
            if (path.StartsWith(@"\\?\", StringComparison.Ordinal)) return path.Substring(4);
            return path;
        }

        /// <summary>Tatsächlicher Pfad hinter Verknüpfungen, oder null.</summary>
        public static string Final(string directory)
        {
            // 0x02000000 = FILE_FLAG_BACKUP_SEMANTICS, nötig zum Öffnen von Ordnern
            using (SafeFileHandle handle = Native.CreateFile(Long(directory), 0, 7, IntPtr.Zero, 3, 0x02000000, IntPtr.Zero))
            {
                if (handle.IsInvalid) return null;
                var buffer = new StringBuilder(32768);
                uint length = Native.GetFinalPathNameByHandle(handle, buffer, (uint)buffer.Capacity, 0);
                return length == 0 || length >= buffer.Capacity ? null : Short(buffer.ToString());
            }
        }

        public static bool IsSameOrInside(string path, string parent)
        {
            string p = path.TrimEnd('\\') + "\\";
            return p.StartsWith(parent.TrimEnd('\\') + "\\", StringComparison.OrdinalIgnoreCase);
        }

        /// <summary>Wie Final, aber auch für Pfade, die (noch) nicht existieren.</summary>
        public static string FinalOfExistingParent(string path)
        {
            string rest = "";
            string current = path.TrimEnd('\\');
            while (!string.IsNullOrEmpty(current))
            {
                string probe = current.EndsWith(":", StringComparison.Ordinal) ? current + "\\" : current;
                if (Directory.Exists(Long(probe)))
                {
                    string final = Final(probe);
                    return final == null ? path : final.TrimEnd('\\') + rest;
                }
                int cut = current.LastIndexOf('\\');
                if (cut <= 1) break;
                rest = current.Substring(cut) + rest;
                current = current.Substring(0, cut);
            }
            return path;
        }

        /// <summary>Z:\Ordner -> \\NAS\Freigabe\Ordner. Netzlaufwerke fehlen in Programmen mit Administratorrechten.</summary>
        public static string ToUnc(string path)
        {
            if (path == null || path.Length < 2 || path[1] != ':') return path;
            var buffer = new StringBuilder(1024);
            int length = buffer.Capacity;
            return Native.WNetGetConnection(path.Substring(0, 2), buffer, ref length) == 0
                ? buffer + path.Substring(2) : path;
        }
    }

    /// <summary>
    /// Muster für relative Pfade, ohne Gross-/Kleinschreibung. «*» gilt innerhalb eines Ordners, «**» über Ordner hinweg,
    /// «**\X» trifft X auf jeder Ebene. Trifft ein Ausschluss einen Ordner, entfällt der ganze Inhalt.
    /// </summary>
    public sealed class PathPattern
    {
        private readonly Regex _regex;

        public PathPattern(string pattern)
        {
            var sb = new StringBuilder("^");
            int i = 0;
            while (i < pattern.Length)
            {
                if (string.CompareOrdinal(pattern, i, @"**\", 0, 3) == 0) { sb.Append(@"(?:.*\\)?"); i += 3; }
                else if (string.CompareOrdinal(pattern, i, "**", 0, 2) == 0) { sb.Append(".*"); i += 2; }
                else if (pattern[i] == '*') { sb.Append(@"[^\\]*"); i++; }
                else { sb.Append(Regex.Escape(pattern[i].ToString())); i++; }
            }
            _regex = new Regex(sb.Append("$").ToString(), RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.Singleline);
        }

        public bool Matches(string relative) { return _regex.IsMatch(relative); }

        public static PathPattern[] Parse(string[] patterns)
        {
            return patterns == null ? new PathPattern[0] : patterns.Select(p => new PathPattern(p)).ToArray();
        }
    }

    /// <summary>
    /// Löst die Platzhalter des Katalogs auf. Dokumente dürfen dabei auch in OneDrive oder auf D: liegen,
    /// und jeder Speicherort lässt sich durch einen selbst gewählten Ordner ersetzen.
    /// </summary>
    public sealed class PathResolver
    {
        private readonly Dictionary<string, string> _roots;
        private readonly Dictionary<string, string> _located = new Dictionary<string, string>();
        private Dictionary<string, string> _custom = new Dictionary<string, string>();

        public PathResolver(Dictionary<string, string> roots) { _roots = roots; }

        /// <summary>Vorlage -> selbst gewählter Ordner. Unterordner der Vorlage folgen mit.</summary>
        public Dictionary<string, string> Custom
        {
            get { return _custom; }
            set { _custom = value ?? new Dictionary<string, string>(); }
        }

        public static PathResolver ForCurrentUser()
        {
            return new PathResolver(new Dictionary<string, string>
            {
                { "Documents", Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments) },
                { "Roaming", Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData) },
                { "Local", Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData) },
                { "Profile", Environment.GetFolderPath(Environment.SpecialFolder.UserProfile) },
                { "Public", Environment.GetEnvironmentVariable("PUBLIC") ?? @"C:\Users\Public" },
                { "Choose", Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), @"iRbackup\-") },
                { "ProgramFiles", Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles) },
                { "ProgramFilesX86", Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86) },
                { "ProgramData", Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData) }
            });
        }

        /// <summary>Gefundene Programmordner vergessen, damit sie neu gesucht werden.</summary>
        public void Refresh() { lock (_located) _located.Clear(); }

        private string RootOf(string name)
        {
            string root;
            if (_roots.TryGetValue(name, out root)) return root;
            lock (_located)
            {
                if (!_located.TryGetValue(name, out root))
                    _located[name] = root = InstalledApps.LocateFolder(Catalog.Apps.First(a => a.InstallRoot == name));
                return root;
            }
        }

        public string Resolve(string template)
        {
            string changed = _custom.Keys.Where(k => template.Equals(k, StringComparison.OrdinalIgnoreCase)
                || template.StartsWith(k + "\\", StringComparison.OrdinalIgnoreCase)).OrderByDescending(k => k.Length).FirstOrDefault();
            if (changed != null) return _custom[changed].TrimEnd('\\') + template.Substring(changed.Length);
            return Default(template);
        }

        /// <summary>Für dieses Programm ist kein Ordner bekannt, und es wurde noch keiner gewählt.</summary>
        public bool IsUnset(string template) { return template.StartsWith("{Choose}", StringComparison.Ordinal) && !_custom.ContainsKey(template); }

        /// <summary>Der Ordner ohne eigene Wahl.</summary>
        public string Default(string template)
        {
            int end = template.IndexOf('}');
            string root = RootOf(template.Substring(1, end - 1));
            if (string.IsNullOrEmpty(root)) throw new UserException(L.T("Windows kennt den Ordner für {0} nicht.", "Windows does not know the folder for {0}.", template.Replace('{', '«').Replace('}', '»')));
            return root.TrimEnd('\\') + template.Substring(end + 1);
        }

        /// <summary>Die äussersten Orte eines Programms; nur sie lassen sich einzeln umstellen.</summary>
        public static List<string> TemplatesOf(AppDefinition app)
        {
            List<string> all = app.Parts.SelectMany(p => p.Locations).Select(l => l.Template).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
            // «{Documents}» allein ist kein Programmordner, sondern gehört allen.
            all.RemoveAll(t => t.IndexOf('\\') < 0 && t != "{" + app.InstallRoot + "}");
            return all.Where(t => !all.Any(o => o.Length < t.Length && t.StartsWith(o + "\\", StringComparison.OrdinalIgnoreCase))).ToList();
        }

        /// <returns>Grund, weshalb der Ordner nicht als Speicherort taugt, oder null.</returns>
        public static string WhyUnsuitable(string folder)
        {
            string full = folder.TrimEnd('\\');
            string profile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            var broad = new List<string>
            {
                profile, Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData),
                Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86),
                Environment.GetFolderPath(Environment.SpecialFolder.Windows), Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory)
            };
            bool root = full.Length <= 2 || string.Equals(full, (Path.GetPathRoot(full) ?? "").TrimEnd('\\'), StringComparison.OrdinalIgnoreCase);
            return root || broad.Any(b => Paths.IsSameOrInside(b, full)) || Paths.IsSameOrInside(full, broad[7])
                ? L.T("Dieser Ordner ist zu allgemein. Bitte den Ordner des Programms wählen.", "This folder is too general. Please choose the program's own folder.") : null;
        }
    }

    public sealed class ScannedFile
    {
        public string Source;
        public string Relative;
        public long Size;
        public DateTime ModifiedUtc;
        public bool ReadOnly;
    }

    public static class Scanner
    {
        public static List<ScannedFile> Scan(string root, SourceLocation location, List<Problem> problems, CancellationToken cancel)
        {
            var files = new List<ScannedFile>();
            if (!Directory.Exists(Paths.Long(root)))
            {
                string reason = WhyUnreachable(root);
                if (reason != null) problems.Add(new Problem(root, reason));
                return files;
            }
            var include = location.Include == null ? null : PathPattern.Parse(location.Include);
            Walk(root, "", Paths.Final(root) ?? root, include, PathPattern.Parse(location.Exclude), location.TopOnly, files, problems, cancel);
            return files;
        }

        /// <summary>null, wenn der Ordner schlicht nicht existiert. Directory.Exists unterscheidet das nicht von «nicht erreichbar».</summary>
        private static string WhyUnreachable(string root)
        {
            if (!Directory.Exists(Path.GetPathRoot(root))) return L.T("Laufwerk oder Netzwerkfreigabe nicht erreichbar.", "Drive or network share not reachable.");
            try { File.GetAttributes(Paths.Long(root)); return L.T("Ordner nicht lesbar.", "Folder not readable."); }
            catch (FileNotFoundException) { return null; }
            catch (DirectoryNotFoundException) { return null; }
            catch (IOException ex) { return L.T("Ordner nicht lesbar: ", "Folder not readable: ") + ex.Message; }
            catch (UnauthorizedAccessException ex) { return L.T("Ordner nicht lesbar: ", "Folder not readable: ") + ex.Message; }
        }

        private static void Walk(string dir, string relativeDir, string realDir, PathPattern[] include, PathPattern[] exclude,
            bool topOnly, List<ScannedFile> files, List<Problem> problems, CancellationToken cancel)
        {
            FileSystemInfo[] entries;
            try { entries = new DirectoryInfo(Paths.Long(dir)).GetFileSystemInfos(); }
            catch (Exception ex)
            {
                if (!(ex is IOException || ex is UnauthorizedAccessException)) throw;
                problems.Add(new Problem(dir, L.T("Ordner nicht lesbar: ", "Folder not readable: ") + ex.Message));
                return;
            }

            foreach (FileSystemInfo entry in entries)
            {
                cancel.ThrowIfCancellationRequested();
                string name = entry.Name;
                string relative = relativeDir.Length == 0 ? name : relativeDir + "\\" + name;
                string full = dir + "\\" + name;
                if (exclude.Any(p => p.Matches(relative))) continue;

                if ((entry.Attributes & FileAttributes.Directory) != 0)
                {
                    if (topOnly) continue;
                    string real = realDir.TrimEnd('\\') + "\\" + name;
                    if ((entry.Attributes & FileAttributes.ReparsePoint) != 0)
                    {
                        real = Paths.Final(full);
                        if (real == null) { problems.Add(new Problem(full, L.T("Verknüpfter Ordner ist nicht erreichbar.", "Linked folder is not reachable."))); continue; }
                        if (Paths.IsSameOrInside(realDir, real))
                        {
                            problems.Add(new Problem(full, L.T("Verknüpfung zeigt auf einen übergeordneten Ordner und wurde ausgelassen.", "Link points to a parent folder and was skipped.")));
                            continue;
                        }
                    }
                    Walk(full, relative, real, include, exclude, topOnly, files, problems, cancel);
                }
                else if (include == null || include.Any(p => p.Matches(relative)))
                {
                    var file = (FileInfo)entry;
                    files.Add(new ScannedFile
                    {
                        Source = full, Relative = relative, Size = file.Length, ModifiedUtc = file.LastWriteTimeUtc,
                        ReadOnly = (file.Attributes & FileAttributes.ReadOnly) != 0
                    });
                }
            }
        }
    }
}
