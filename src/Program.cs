using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Linq;
using System.Security.Principal;
using System.Text;
using System.Windows.Forms;

namespace IRacingBackup
{
    /// <summary>Übergabe an den Neustart mit Administratorrechten.</summary>
    public sealed class StartOptions
    {
        public string Zip;
        public string Folder;
        public string Sid;
        public List<string> Parts = new List<string>();

        public static StartOptions Parse(string[] args)
        {
            var options = new StartOptions();
            for (int i = 0; i + 1 < args.Length; i += 2)
                switch (args[i])
                {
                    case "--restore": options.Zip = args[i + 1]; break;
                    case "--folder": options.Folder = args[i + 1]; break;
                    case "--sid": options.Sid = args[i + 1]; break;
                    case "--parts": options.Parts = args[i + 1].Split(',').ToList(); break;
                }
            return options.Zip == null ? null : options;
        }
    }

    public static class Program
    {
        [STAThread]
        public static void Main(string[] args)
        {
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
            Application.ThreadException += (s, e) => MessageBox.Show(
                L.T("Unerwarteter Fehler:\r\n\r\n", "Unexpected error:\r\n\r\n") + e.Exception, AppInfo.Name, MessageBoxButtons.OK, MessageBoxIcon.Error);

            AppSettings.TakeOver(System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "iRacing Backup", "settings.json"), AppSettings.DefaultFile);
            L.Use(AppSettings.Load(AppSettings.DefaultFile).Language);
            StartOptions options = StartOptions.Parse(args);
            if (options != null && options.Sid != CurrentSid())
            {
                MessageBox.Show(L.T("Die Administratorrechte gehören zu einem anderen Windows-Benutzer. Die Daten würden im falschen Profil landen, "
                    + "deshalb wurde nichts verändert.\r\n\r\nBitte am eigenen Konto mit Administratorrechten anmelden.",
                    "The administrator rights belong to a different Windows user. The data would end up in the wrong profile, "
                    + "so nothing was changed.\r\n\r\nPlease sign in to your own account with administrator rights."),
                    AppInfo.Name, MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }
            var engine = new BackupEngine(Catalog.Apps, PathResolver.ForCurrentUser());
            MainForm previous = null;
            do
            {
                // Beim Sprachwechsel baut sich das Fenster neu auf und übernimmt Lage und Suchergebnis.
                var form = new MainForm(engine, AppSettings.DefaultFile, options, previous);
                if (previous != null) previous.Dispose();
                Application.Run(previous = form);
            } while (previous.LanguageChanged);
        }

        public static string CurrentSid()
        {
            using (WindowsIdentity identity = WindowsIdentity.GetCurrent()) return identity.User.Value;
        }

        public static bool IsAdmin()
        {
            using (WindowsIdentity identity = WindowsIdentity.GetCurrent())
                return new WindowsPrincipal(identity).IsInRole(WindowsBuiltInRole.Administrator);
        }

        /// <returns>false, wenn der Benutzer die Windows-Abfrage ablehnt.</returns>
        public static bool RestartElevated(string zip, string folder, IEnumerable<string> parts)
        {
            string[] args =
            {
                "--restore", Paths.ToUnc(zip), "--folder", Paths.ToUnc(folder), "--sid", CurrentSid(), "--parts", string.Join(",", parts)
            };
            try
            {
                Process.Start(new ProcessStartInfo(Paths.ToUnc(Application.ExecutablePath), string.Join(" ", args.Select(Quote)))
                    { UseShellExecute = true, Verb = "runas" });
                return true;
            }
            catch (Win32Exception ex)
            {
                if (ex.NativeErrorCode == 1223) return false;
                throw;
            }
        }

        /// <summary>Ein Backslash direkt vor dem schliessenden Anführungszeichen muss verdoppelt werden.</summary>
        internal static string Quote(string value)
        {
            var sb = new StringBuilder("\"").Append(value);
            for (int i = value.Length - 1; i >= 0 && value[i] == '\\'; i--) sb.Append('\\');
            return sb.Append('"').ToString();
        }
    }
}
