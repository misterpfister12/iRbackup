using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.IO;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Web.Script.Serialization;

namespace IRacingBackup
{
    /// <summary>Liegt im Benutzerprofil, damit eine neue EXE den Pfad und die Auswahl übernimmt.</summary>
    public sealed class AppSettings
    {
        public string BackupFolder { get; set; }
        /// <summary>Teil-ID -> angekreuzt. Fehlt eine ID, gilt die Vorgabe des Katalogs.</summary>
        public Dictionary<string, bool> BackupSelection { get; set; }
        public Dictionary<string, bool> RestoreSelection { get; set; }
        /// <summary>Selbst gewählte Ordner: Vorlage aus dem Katalog -> Pfad. Siehe PathResolver.Custom.</summary>
        public Dictionary<string, string> CustomFolders { get; set; }
        /// <summary>«de», «en» oder leer für die Sprache von Windows.</summary>
        public string Language { get; set; }
        /// <summary>Wie eingegeben, z. B. «123456, 9001».</summary>
        public string LiveryIds { get; set; }

        public bool Encrypt { get; set; }
        /// <summary>Nur auf Wunsch gespeichert, mit dem Windows-Konto verschlüsselt. Zugriff über Password.</summary>
        public string ProtectedPassword { get; set; }

        /// <summary>Gemerktes Backup-Passwort oder null.</summary>
        [ScriptIgnore]
        public string Password
        {
            get
            {
                if (string.IsNullOrEmpty(ProtectedPassword)) return null;
                try { return Encoding.UTF8.GetString(ProtectedData.Unprotect(Convert.FromBase64String(ProtectedPassword), null, DataProtectionScope.CurrentUser)); }
                catch (CryptographicException) { return null; } // z. B. Einstellungen von einem anderen PC
                catch (FormatException) { return null; }
            }
            set
            {
                ProtectedPassword = value == null ? null
                    : Convert.ToBase64String(ProtectedData.Protect(Encoding.UTF8.GetBytes(value), null, DataProtectionScope.CurrentUser));
            }
        }

        /// <summary>Die Datei war vorhanden, aber unlesbar. Der Backup-Ordner ist dann leer und muss neu gewählt werden.</summary>
        [ScriptIgnore]
        public bool LoadFailed { get; private set; }

        public AppSettings()
        {
            BackupFolder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "iRbackup");
            BackupSelection = new Dictionary<string, bool>();
            RestoreSelection = new Dictionary<string, bool>();
            LiveryIds = "";
            CustomFolders = new Dictionary<string, string>();
            Language = "";
        }

        public static string DefaultFile
        {
            get
            {
                return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "iRbackup", "settings.json");
            }
        }

        /// <summary>Bis Version 1.2 hiess das Tool «iRacing Backup». Dessen Einstellungen gelten weiter.</summary>
        public static void TakeOver(string oldFile, string newFile)
        {
            try
            {
                if (File.Exists(newFile) || !File.Exists(oldFile)) return;
                Directory.CreateDirectory(Path.GetDirectoryName(newFile));
                File.Copy(oldFile, newFile);
            }
            catch (IOException) { } // dann eben mit den Vorgaben
            catch (UnauthorizedAccessException) { }
        }

        public static AppSettings Load(string file)
        {
            if (!File.Exists(file)) return new AppSettings();
            try
            {
                AppSettings loaded = Json.Deserialize<AppSettings>(File.ReadAllText(file));
                if (loaded != null)
                {
                    if (loaded.BackupFolder == null) loaded.BackupFolder = "";
                    if (loaded.BackupSelection == null) loaded.BackupSelection = new Dictionary<string, bool>();
                    if (loaded.RestoreSelection == null) loaded.RestoreSelection = new Dictionary<string, bool>();
                    if (loaded.CustomFolders == null) loaded.CustomFolders = new Dictionary<string, string>();
                    return loaded;
                }
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
            catch (ArgumentException) { }
            catch (InvalidOperationException) { }
            catch (FormatException) { }
            return new AppSettings { BackupFolder = "", LoadFailed = true };
        }

        public void Save(string file)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(file));
            string temp = file + ".neu";
            File.WriteAllText(temp, Json.Serialize(this));
            if (!Native.MoveFileEx(temp, file, 1 | 8)) throw new IOException(new Win32Exception(Marshal.GetLastWin32Error()).Message);
        }

        public static bool IsSelected(Dictionary<string, bool> selection, string partId, bool fallback)
        {
            bool value;
            return selection.TryGetValue(partId, out value) ? value : fallback;
        }
    }
}
