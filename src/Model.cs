using System;
using System.Collections.Generic;
using System.Linq;

namespace IRacingBackup
{
    /// <summary>Ein Ordner, aus dem gesichert wird. Id nie ändern: Sie steht in alten Backups.</summary>
    public sealed class SourceLocation
    {
        public string Id;
        /// <summary>Pfad mit Platzhalter am Anfang, z. B. {Documents}\iRacing.</summary>
        public string Template;
        /// <summary>Nur diese Dateien sichern; null = alle. Siehe PathPattern.</summary>
        public string[] Include;
        public string[] Exclude;

        /// <summary>Einzelne Dateien direkt in einem gemeinsamen Ordner wie «Dokumente». Unterordner gehören nicht dazu.</summary>
        public bool TopOnly { get { return Include != null && Include.All(p => p.IndexOf('\\') < 0 && !p.Contains("**")); } }
    }

    /// <summary>Eine ankreuzbare Zeile. Der erste Teil eines Programms ist der Hauptteil.</summary>
    public sealed class BackupPart
    {
        public string Id;
        public Text Title;
        public bool DefaultOn;
        public SourceLocation[] Locations;
        /// <summary>Dateien anderer Fahrer nach iRacing-ID aussortieren, siehe LiveryFilter.</summary>
        public bool FilterByIRacingId;
    }

    public sealed class AppDefinition
    {
        public string Id;
        public string Name;
        /// <summary>true, sobald die Ordner an einer echten Installation geprüft wurden.</summary>
        public bool Verified;
        /// <summary>Online-Dienste, deren Daten im Konto liegen: Installation und Login genügen. Sichern bleibt möglich, ist aber nicht vorgewählt.</summary>
        public bool NoBackupNeeded;
        /// <summary>Prozessnamen ohne .exe, die vor Sicherung und Wiederherstellung beendet sein sollen.</summary>
        public string[] Processes;
        /// <summary>Regex auf den Anzeigenamen unter «Installierte Apps».</summary>
        public string UninstallPattern;
        /// <summary>Regex, mit der der Prüfbericht weitere Ordner und Prozesse des Programms findet.</summary>
        public string SearchPattern;
        /// <summary>Datei im Installationsordner, deren Version aussagekräftiger ist als die der Installation.</summary>
        public string VersionFile;
        /// <summary>Für Programme, die sich selbst erneuern: Dateien, deren Name die laufende Version enthält.</summary>
        public SourceLocation VersionNames;
        /// <summary>Programmdateien oder -ordner für Programme, die Windows nicht als installiert kennt.</summary>
        public string[] InstalledAt;
        /// <summary>
        /// Nur für Programme, die Einstellungen im Programmordner ablegen: Platzhaltername, Programmdatei und üblicher Ordnername.
        /// Der Ordner wird auch an anderen Orten gesucht, siehe InstalledApps.LocateFolder.
        /// </summary>
        public string InstallRoot;
        public string InstallExe;
        public string InstallFolder;
        /// <summary>Dateien, in denen Benutzername oder E-Mail stehen kann.</summary>
        public SourceLocation[] LoginFiles;
        /// <summary>Einzelne Profile, die man anderen weitergeben kann.</summary>
        public SourceLocation[] Profiles;
        public Text RestoreHint;
        public BackupPart[] Parts;

        public BackupPart MainPart { get { return Parts[0]; } }
    }

    public sealed class Problem
    {
        public string Path { get; set; }
        public string Message { get; set; }

        public Problem() { }
        public Problem(string path, string message) { Path = path; Message = message; }
        public override string ToString() { return Path + "\r\n    " + Message; }
    }

    public sealed class ProgressInfo
    {
        public long Done;
        public long Total;
        public string Text;
    }

    /// <summary>Fehler mit einer Meldung, die so dem Benutzer gezeigt werden kann.</summary>
    public class UserException : Exception
    {
        public UserException(string message) : base(message) { }
        public UserException(string message, Exception inner) : base(message, inner) { }
    }

    // ---- Inhalt von manifest.json (Eigenschaften, damit der Serializer sie liest) ----

    public sealed class ManifestApp
    {
        public string Id { get; set; }
        public string Name { get; set; }
        public string Version { get; set; }
    }

    public sealed class ManifestFile
    {
        public string Part { get; set; }
        public string Location { get; set; }
        public string Path { get; set; }
        public long Size { get; set; }
        public string ModifiedUtc { get; set; }
        public bool ReadOnly { get; set; }
        public string Sha256 { get; set; }
    }

    public sealed class Manifest
    {
        public const int CurrentFormat = 1;
        public const string EntryName = "manifest.json";
        public const string ListName = "programs.txt";

        public int Format { get; set; }
        public string ToolVersion { get; set; }
        public string CatalogDate { get; set; }
        public string CreatedUtc { get; set; }
        public string Computer { get; set; }
        public bool IsSafetyBackup { get; set; }
        public List<ManifestApp> Apps { get; set; }
        public List<ManifestFile> Files { get; set; }
        public List<Problem> Problems { get; set; }

        public Manifest()
        {
            Apps = new List<ManifestApp>();
            Files = new List<ManifestFile>();
            Problems = new List<Problem>();
        }

        public static string EntryFor(string part, string location, string relative)
        {
            return part + "/" + location + "/" + relative.Replace('\\', '/');
        }
    }
}
