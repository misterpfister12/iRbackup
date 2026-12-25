using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;

namespace IRacingBackup
{
    /// <summary>
    /// Sucht Benutzername oder E-Mail in lesbaren Einstellungsdateien. Kennwörter, Schlüssel und Tokens werden nie ausgelesen,
    /// ebenso wenig verschlüsselte Browser-Daten oder die Windows-Anmeldeinformationen.
    /// </summary>
    public static class LoginHints
    {
        private const string Key = @"(?:[a-z0-9]+[_.-])?(?:e-?mail(?:_?address)?|preferred_?username|user_?(?:name|e?mail)|login(?:_?(?:name|e?mail|user))?|account_?(?:name|e?mail)|user_?login)";
        private const string Value = @"([^""'<>,;{}\[\]\r\n=\\/]{3,80})";
        private static readonly Regex[] Rules =
        {
            new Regex(@"(?<![a-z0-9_])[""']?" + Key + @"[""']?\s*[:=]\s*[""']?" + Value, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant),
            new Regex(@"<setting\s+name=""" + Key + @"""[^>]*>\s*<value>" + Value + "</value>", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant),
            new Regex(@"^\[(?:Twitch|Restream)\][^\[]*?^Name=" + Value, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.Multiline), // OBS
            new Regex(@"^ChannelName=" + Value, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.Multiline), // OBS, YouTube
            new Regex(@"<" + Key + ">" + Value + "</", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)
        };
        private static readonly string[] Empty = { "true", "false", "null", "none", "undefined", "default", "string", "user", "username", "email" };

        public static List<string> In(string content)
        {
            return Rules.SelectMany(r => r.Matches(content).Cast<Match>()).Select(m => m.Groups[1].Value.Trim())
                .Where(v => v.Length >= 3 && !Empty.Contains(v.ToLowerInvariant()) && !Regex.IsMatch(v, @"^[\d.\s:-]+$|^[0-9a-fA-F-]{32,}$"))
                .Distinct(StringComparer.OrdinalIgnoreCase).Take(3).ToList();
        }

        public static List<string> Of(AppDefinition app, PathResolver resolver)
        {
            var found = new List<string>();
            foreach (SourceLocation source in app.LoginFiles ?? new SourceLocation[0])
                foreach (ScannedFile file in Scanner.Scan(resolver.Resolve(source.Template), source, new List<Problem>(), CancellationToken.None))
                {
                    if (file.Size > 2 * 1024 * 1024) continue;
                    try
                    {
                        using (var stream = new FileStream(Paths.Long(file.Source), FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                        using (var reader = new StreamReader(stream, Encoding.UTF8, true)) found.AddRange(In(reader.ReadToEnd()));
                    }
                    catch (IOException) { } // nur ein Hinweis, kein Grund für eine Fehlermeldung
                    catch (UnauthorizedAccessException) { }
                }
            return found.Distinct(StringComparer.OrdinalIgnoreCase).Take(3).ToList();
        }
    }

    /// <summary>Textdatei neben dem Backup: Welche Programme waren in welcher Version installiert, und mit welchem Konto?</summary>
    public static class SoftwareList
    {
        public static string FileFor(string zipPath)
        {
            return zipPath.Substring(0, zipPath.LastIndexOf('.')) + L.T("_Programme.txt", "_Programs.txt");
        }

        /// <summary>Begründung statt eines blossen «nein».</summary>
        private static string WhyNot(List<PartScan> parts, PathResolver resolver)
        {
            if (parts[0].App.NoBackupNeeded) return L.T("Keine Sicherung nötig (nur Installation und Login erfasst)", "No backup needed (only installation and login recorded)");
            if (parts.Any(p => p.Files > 0)) return L.T("Keine Sicherung nötig (nicht angekreuzt)", "No backup needed (not ticked)");
            return parts.SelectMany(p => p.Part.Locations).All(l => resolver.IsUnset(l.Template))
                ? L.T("Keine Sicherung möglich (Speicherort noch nicht bekannt)", "No backup possible (storage location not known yet)")
                : L.T("Keine Sicherung nötig (keine Einstellungen gefunden)", "No backup needed (no settings found)");
        }

        /// <param name="saved">Teile, die im Backup enthalten sind.</param>
        /// <param name="logins">false: Login-Namen weglassen, weil die Liste offen neben einem verschlüsselten Backup liegt.</param>
        public static string Build(BackupEngine engine, ICollection<string> saved, IEnumerable<InstalledApp> installed,
            IEnumerable<PartScan> scans, string zipName, bool logins)
        {
            var text = new StringBuilder();
            text.AppendLine(L.T("iRbackup – Installierte Programme", "iRbackup – Installed programs"));
            text.AppendLine(L.T("Stand: ", "As of: ") + DateTime.Now.ToString("yyyy-MM-dd HH:mm") + ",  " + L.T("Computer: ", "Computer: ") + Environment.MachineName);
            text.AppendLine(L.T("Gehört zu: ", "Belongs to: ") + zipName);
            text.AppendLine();
            text.AppendLine(L.T("Vor dem Wiederherstellen sollten die Programme in denselben Versionen installiert sein wie hier aufgeführt.",
                "Before restoring, install the programs in the same versions as listed here."));
            text.AppendLine(!logins ? L.T("Login-Namen stehen nur im verschlüsselten Backup.", "Login names are only stored inside the encrypted backup.") : L.T("Login-Hinweise stammen aus lesbaren Einstellungsdateien und können veraltet sein. Kennwörter stehen hier nie.",
                "Login hints come from readable settings files and may be outdated. Passwords are never listed here."));

            text.AppendLine().AppendLine(L.T("==== SIMRACING UND ZUBEHÖR ====", "==== SIM RACING AND ACCESSORIES ===="));
            foreach (IGrouping<AppDefinition, PartScan> group in scans.GroupBy(p => p.App))
            {
                AppDefinition app = group.Key;
                PartScan first = group.First();
                text.AppendLine().AppendLine(app.Name);
                text.AppendLine("    Version:   " + (first.Version.Length > 0 ? first.Version : first.Installed ? L.T("unbekannt", "unknown")
                    : L.T("nicht installiert, nur Einstellungen gefunden", "not installed, only settings found")));
                List<string> parts = app.Parts.Where(p => saved.Contains(p.Id)).Select(p => p.Title.ToString()).ToList();
                text.AppendLine(L.T("    Gesichert: ", "    Saved:     ") + (parts.Count == 0 ? WhyNot(group.ToList(), engine.Resolver) : string.Join(", ", parts)));
                if (!logins) continue;
                List<string> names = LoginHints.Of(app, engine.Resolver);
                if (app.Id == "iracing")
                {
                    string id = OwnerId.Detect(engine.Resolver);
                    if (id != null) names.Insert(0, L.T("iRacing-ID ", "iRacing ID ") + id);
                }
                if (names.Count > 0) text.AppendLine("    Login:     " + string.Join(", ", names));
            }

            text.AppendLine().AppendLine(L.T("==== ALLE INSTALLIERTEN PROGRAMME ====", "==== ALL INSTALLED PROGRAMS ====")).AppendLine();
            List<InstalledApp> all = installed.Where(a => !a.Hidden).GroupBy(a => a.Name + "|" + a.Version, StringComparer.OrdinalIgnoreCase).Select(g => g.First())
                .OrderBy(a => a.Name, StringComparer.CurrentCultureIgnoreCase).ToList();
            foreach (InstalledApp app in all)
                text.AppendLine(app.Name.PadRight(60) + "  " + app.Version.PadRight(22) + "  " + app.Publisher);
            text.AppendLine().AppendLine(L.T("Apps aus dem Microsoft Store sind nicht aufgeführt.", "Apps from the Microsoft Store are not listed."));
            return text.ToString();
        }
    }
}
