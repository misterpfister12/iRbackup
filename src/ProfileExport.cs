using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;

namespace IRacingBackup
{
    /// <summary>Ein einzelnes Profil, z. B. für eine Lenkradbasis.</summary>
    public sealed class ProfileFile
    {
        public AppDefinition App;
        /// <summary>Name aus der Datei, falls er dort lesbar steht, sonst der Dateiname.</summary>
        public string Name;
        public ScannedFile File;
    }

    public sealed class ExportResult
    {
        public int FileCount;
        public List<Problem> Problems = new List<Problem>();
    }

    /// <summary>Kopiert einzelne Profile in einen Ordner, damit man sie weitergeben kann.</summary>
    public static class ProfileExport
    {
        private static readonly Regex NameInFile = new Regex(@"""(?:profile_?name|name)""\s*:\s*""([^""\\\r\n]{1,80})""|^(?:profile_?name|name)\s*=\s*""?([^""\r\n]{1,80})",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.Multiline);

        public static List<ProfileFile> List(AppDefinition[] apps, PathResolver resolver, CancellationToken cancel)
        {
            var found = new List<ProfileFile>();
            foreach (AppDefinition app in apps)
                foreach (SourceLocation source in app.Profiles ?? new SourceLocation[0])
                    found.AddRange(Scanner.Scan(resolver.Resolve(source.Template), source, new List<Problem>(), cancel)
                        .Select(f => new ProfileFile { App = app, File = f, Name = NameOf(f) })
                        .OrderBy(p => p.Name, StringComparer.CurrentCultureIgnoreCase));
            return found;
        }

        private static string NameOf(ScannedFile file)
        {
            string fallback = Path.GetFileNameWithoutExtension(file.Relative);
            if (file.Size > 1024 * 1024) return fallback;
            try
            {
                using (var reader = new StreamReader(new FileStream(Paths.Long(file.Source), FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete)))
                {
                    Match match = NameInFile.Match(reader.ReadToEnd());
                    string name = (match.Groups[1].Value + match.Groups[2].Value).Trim();
                    return name.Length == 0 ? fallback : name;
                }
            }
            catch (IOException) { return fallback; }
            catch (UnauthorizedAccessException) { return fallback; }
        }

        /// <summary>Legt je Programm einen Unterordner an. Vorhandene Dateien bleiben; die neue bekommt dann eine Nummer.</summary>
        public static ExportResult Export(IEnumerable<ProfileFile> profiles, string folder, CancellationToken cancel)
        {
            var result = new ExportResult();
            foreach (ProfileFile profile in profiles)
            {
                cancel.ThrowIfCancellationRequested();
                try
                {
                    string target = Path.Combine(folder, string.Join("_", profile.App.Name.Split(Path.GetInvalidFileNameChars())).Trim(), profile.File.Relative);
                    string parent = Path.GetDirectoryName(target), name = Path.GetFileNameWithoutExtension(target), extension = Path.GetExtension(target);
                    Directory.CreateDirectory(Paths.Long(parent));
                    for (int n = 2; File.Exists(Paths.Long(target)); n++) target = parent + "\\" + name + " (" + n + ")" + extension;
                    File.Copy(Paths.Long(profile.File.Source), Paths.Long(target), false);
                    result.FileCount++;
                }
                catch (IOException ex) { result.Problems.Add(new Problem(profile.File.Source, ex.Message)); }
                catch (UnauthorizedAccessException ex) { result.Problems.Add(new Problem(profile.File.Source, ex.Message)); }
            }
            return result;
        }
    }
}
