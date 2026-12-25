using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Reflection;
using System.Threading;

namespace IRacingBackup.Tests
{
    /// <summary>Jeder Test arbeitet in einem eigenen Wegwerf-Ordner. Echte Programmordner werden nie berührt.</summary>
    public sealed class Sandbox : IDisposable
    {
        public readonly string Root = Path.Combine(Path.GetTempPath(), "irb-test-" + Guid.NewGuid().ToString("N").Substring(0, 8));
        public readonly BackupEngine Backup;
        public readonly RestoreEngine Restore;
        public string Target { get { return Root + @"\ziel"; } }

        public Sandbox()
        {
            var roots = new Dictionary<string, string>();
            foreach (string name in new[] { "Documents", "Roaming", "Local", "Profile", "Public", "Choose", "ProgramData", "ProgramFiles", "ProgramFilesX86" }.Concat(Catalog.Apps.Where(a => a.InstallRoot != null).Select(a => a.InstallRoot))) roots[name] = Root + "\\" + name;
            Backup = new BackupEngine(Catalog.Apps, new PathResolver(roots));
            Restore = new RestoreEngine(Backup);
            Directory.CreateDirectory(Target);
        }

        public string Put(string relative, string content)
        {
            string path = Root + "\\" + relative;
            Directory.CreateDirectory(Paths.Long(path.Substring(0, path.LastIndexOf('\\'))));
            File.WriteAllText(Paths.Long(path), content);
            return path;
        }

        public string Get(string relative)
        {
            string path = Paths.Long(Root + "\\" + relative);
            return File.Exists(path) ? File.ReadAllText(path) : null;
        }

        public BackupResult Save(params string[] parts) { return Backup.Create(parts, Target, null, CancellationToken.None); }

        public RestoreResult Load(string zip, params string[] parts)
        {
            using (BackupArchive archive = BackupArchive.Open(zip))
                return Restore.Restore(archive, Restore.Plan(archive.Manifest, parts), Target, null, null, CancellationToken.None);
        }

        public void Dispose()
        {
            foreach (string f in Directory.GetFiles(Paths.Long(Root), "*", SearchOption.AllDirectories)) File.SetAttributes(f, FileAttributes.Normal);
            Directory.Delete(Paths.Long(Root), true);
        }
    }

    public static class Tests
    {
        private static void Equal(object expected, object actual)
        {
            if (!Equals(expected, actual)) throw new Exception("erwartet <" + (expected ?? "null") + ">, erhalten <" + (actual ?? "null") + ">");
        }

        private static string Throws(Action action)
        {
            try { action(); }
            catch (UserException ex) { return ex.Message; }
            throw new Exception("UserException erwartet");
        }

        private static List<string> Entries(string zip)
        {
            using (ZipArchive z = ZipFile.OpenRead(zip)) return z.Entries.Select(e => e.FullName).ToList();
        }

        private static void Rewrite(string zip, string entry, string content)
        {
            using (ZipArchive z = ZipFile.Open(zip, ZipArchiveMode.Update))
            {
                z.GetEntry(entry).Delete();
                using (var w = new StreamWriter(z.CreateEntry(entry).Open())) w.Write(content);
            }
        }

        private static string ManifestOf(string zip)
        {
            using (ZipArchive z = ZipFile.OpenRead(zip))
            using (var r = new StreamReader(z.GetEntry("manifest.json").Open())) return r.ReadToEnd();
        }

        public static void Ordner_mit_Leerzeichen_am_Ende_und_lange_Pfade()
        {
            using (var s = new Sandbox())
            {
                string space = @"Documents\iRacing\airosters\iRacing DTM Series \roster.json";
                string deep = @"Roaming\Elgato\StreamDeck\ProfilesV3\" + string.Join("\\", Enumerable.Repeat("ABCDEF01-2345-6789-ABCD-EF0123456789", 8)) + @"\manifest.json";
                s.Put(space, "dtm"); s.Put(deep, "tief");
                BackupResult r = s.Save("iracing", "streamdeck");
                Equal(0, r.Problems.Count); Equal(2, r.FileCount);
                s.Put(space, "x"); s.Put(deep, "x");
                RestoreResult back = s.Load(r.ZipPath, "iracing", "streamdeck");
                Equal(0, back.Problems.Count);
                Equal("dtm", s.Get(space)); Equal("tief", s.Get(deep));
            }
        }

        public static void Replays_und_Logs_nur_wenn_gewaehlt()
        {
            using (var s = new Sandbox())
            {
                s.Put(@"Documents\iRacing\app.ini", "a");
                s.Put(@"Documents\iRacing\replay\r.rpy", "r");
                s.Put(@"Documents\iRacing\logs\l.txt", "l");
                s.Put(@"Documents\iRacing\airosters\replay\s.json", "s");
                List<string> main = Entries(s.Save("iracing").ZipPath);
                Equal("iracing/documents/airosters/replay/s.json|iracing/documents/app.ini|manifest.json", string.Join("|", main));
                Equal(true, Entries(s.Save("iracing", "iracing.replays").ZipPath).Contains("iracing.replays/documents/r.rpy"));
            }
        }

        public static void Nur_gewaehlte_Programme_werden_wiederhergestellt()
        {
            using (var s = new Sandbox())
            {
                s.Put(@"Documents\iRacing\app.ini", "alt"); s.Put(@"Documents\RaceLabApps\l.json", "alt"); s.Put(@"Local\Britton_IT_Ltd\user.config", "alt");
                string zip = s.Save("iracing", "racelab", "crewchief").ZipPath;
                s.Put(@"Documents\iRacing\app.ini", "neu"); s.Put(@"Documents\RaceLabApps\l.json", "neu"); s.Put(@"Local\Britton_IT_Ltd\user.config", "neu");
                Equal(1, s.Load(zip, "racelab").FileCount);
                Equal("alt", s.Get(@"Documents\RaceLabApps\l.json"));
                Equal("neu", s.Get(@"Documents\iRacing\app.ini"));
                Equal("neu", s.Get(@"Local\Britton_IT_Ltd\user.config"));
            }
        }

        public static void Sicherheitskopie_macht_Wiederherstellung_rueckgaengig()
        {
            using (var s = new Sandbox())
            {
                s.Put(@"Documents\iRacing\app.ini", "alt");
                string zip = s.Save("iracing").ZipPath;
                s.Put(@"Documents\iRacing\app.ini", "neu"); s.Put(@"Documents\iRacing\setups\neu.sto", "bleibt");
                RestoreResult r = s.Load(zip, "iracing");
                Equal("alt", s.Get(@"Documents\iRacing\app.ini"));
                Equal("bleibt", s.Get(@"Documents\iRacing\setups\neu.sto"));
                s.Load(r.SafetyBackup, "iracing");
                Equal("neu", s.Get(@"Documents\iRacing\app.ini"));
            }
        }

        public static void Auf_leerem_PC_ohne_Sicherheitskopie()
        {
            using (var s = new Sandbox())
            {
                s.Put(@"Documents\iRacing\setups\mx5\a.sto", "x");
                string zip = s.Save("iracing.setups").ZipPath;
                Directory.Delete(s.Root + @"\Documents", true);
                Equal(null, s.Load(zip, "iracing.setups").SafetyBackup);
                Equal("x", s.Get(@"Documents\iRacing\setups\mx5\a.sto"));
            }
        }

        public static void Manipulierter_Pfad_wird_abgelehnt()
        {
            using (var s = new Sandbox())
            {
                s.Put(@"Documents\iRacing\app.ini", "a");
                string zip = s.Save("iracing").ZipPath;
                Rewrite(zip, "manifest.json", ManifestOf(zip).Replace("\"app.ini\"", "\"..\\\\..\\\\boese.txt\""));
                Equal(true, Throws(() => s.Load(zip, "iracing")).Contains("unzulässigen Pfad"));
                Equal(null, s.Get("boese.txt"));
                foreach (string bad in new[] { @"C:\x", @"\\srv\x", @"a\..\b", "a/b", "a:b", "", @"a\\b" }) Equal(false, RestoreEngine.IsSafeRelative(bad));
            }
        }

        public static void Beschaedigte_Datei_laesst_Ziel_unberuehrt()
        {
            using (var s = new Sandbox())
            {
                s.Put(@"Documents\iRacing\app.ini", "gut"); s.Put(@"Documents\iRacing\core.ini", "gut");
                string zip = s.Save("iracing").ZipPath;
                Rewrite(zip, "iracing/documents/app.ini", "kaputt");
                s.Put(@"Documents\iRacing\app.ini", "aktuell"); s.Put(@"Documents\iRacing\core.ini", "aktuell");
                RestoreResult r = s.Load(zip, "iracing");
                Equal(1, r.Problems.Count); Equal(1, r.FileCount);
                Equal("aktuell", s.Get(@"Documents\iRacing\app.ini"));
                Equal("gut", s.Get(@"Documents\iRacing\core.ini"));
                Equal(0, Directory.GetFiles(s.Root + @"\Documents\iRacing", "~irb*").Length);
            }
        }

        public static void Gesperrte_Datei_wird_gemeldet_Rest_gesichert()
        {
            using (var s = new Sandbox())
            {
                string locked = s.Put(@"Documents\iRacing\app.ini", "a"); s.Put(@"Documents\iRacing\core.ini", "c");
                using (new FileStream(locked, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
                {
                    BackupResult r = s.Save("iracing");
                    Equal(1, r.FileCount); Equal(1, r.Problems.Count); Equal(locked, r.Problems[0].Path);
                }
            }
        }

        public static void Gesperrtes_Ziel_bricht_ab_bevor_etwas_veraendert_wird()
        {
            using (var s = new Sandbox())
            {
                string locked = s.Put(@"Documents\iRacing\app.ini", "alt"); s.Put(@"Documents\iRacing\core.ini", "alt");
                string zip = s.Save("iracing").ZipPath;
                s.Put(@"Documents\iRacing\core.ini", "neu");
                using (new FileStream(locked, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
                    Equal(true, Throws(() => s.Load(zip, "iracing")).Contains("nichts verändert"));
                Equal(1, Directory.GetFiles(s.Target).Length); // keine lückenhafte Sicherheitskopie zurücklassen
                Equal("neu", s.Get(@"Documents\iRacing\core.ini"));
            }
        }

        public static void Schreibschutz_bleibt_erhalten()
        {
            using (var s = new Sandbox())
            {
                string file = s.Put(@"Documents\iRacing\app.ini", "alt");
                File.SetAttributes(file, FileAttributes.ReadOnly);
                string zip = s.Save("iracing").ZipPath;
                File.SetAttributes(file, FileAttributes.Normal); File.WriteAllText(file, "neu"); File.SetAttributes(file, FileAttributes.ReadOnly);
                Equal(0, s.Load(zip, "iracing").Problems.Count);
                Equal("alt", File.ReadAllText(file));
                Equal(true, new FileInfo(file).IsReadOnly);
            }
        }

        public static void Alte_Datenbank_Begleitdateien_werden_entfernt_und_gesichert()
        {
            using (var s = new Sandbox())
            {
                string db = @"ProgramData\SteelSeries\GG\apps\engine\db\database.db";
                s.Put(db, "alt");
                string zip = s.Save("steelseries").ZipPath;
                s.Put(db, "neu"); s.Put(db + "-wal", "wal");
                RestoreResult r = s.Load(zip, "steelseries");
                Equal("alt", s.Get(db)); Equal(null, s.Get(db + "-wal"));
                Equal(true, Entries(r.SafetyBackup).Contains("steelseries/gg/apps/engine/db/database.db-wal"));
            }
        }

        public static void Zielordner_wird_geprueft()
        {
            using (var s = new Sandbox())
            {
                Directory.CreateDirectory(s.Root + @"\Documents\iRacing");
                Directory.CreateDirectory(s.Root + @"\Documents\iRacing Backup");
                Equal(TargetState.Ok, s.Backup.CheckTarget(s.Target).State);
                Equal(TargetState.Ok, s.Backup.CheckTarget(s.Root + @"\Documents\iRacing Backup").State);
                Equal(TargetState.Missing, s.Backup.CheckTarget(s.Root + @"\neu\tief").State);
                Equal(TargetState.Invalid, s.Backup.CheckTarget(s.Root + @"\Documents\iRacing").State);
                Equal(TargetState.Invalid, s.Backup.CheckTarget(s.Root + @"\Documents\iRacing\paint\..\backup").State);
                foreach (string bad in new[] { "", "Backups", @"\Backups", "D:Backups", @"D:\a|b" }) Equal(TargetState.Invalid, s.Backup.CheckTarget(bad).State);
                string free = Enumerable.Range('A', 26).Select(c => (char)c + @":\").First(d => !Directory.Exists(d));
                Equal(true, s.Backup.CheckTarget(free + "Backups").Message.Contains("nicht erreichbar"));
            }
        }

        public static void Verknuepfte_Ordner_werden_mitgesichert_Kreise_ausgelassen()
        {
            using (var s = new Sandbox())
            {
                s.Put(@"extern\x.sto", "x"); s.Put(@"Documents\iRacing\app.ini", "a");
                Junction(s.Root + @"\Documents\iRacing\setups", s.Root + @"\extern");
                Junction(s.Root + @"\Documents\iRacing\kreis", s.Root + @"\Documents\iRacing");
                BackupResult r = s.Save("iracing", "iracing.setups");
                Directory.Delete(s.Root + @"\Documents\iRacing\setups"); Directory.Delete(s.Root + @"\Documents\iRacing\kreis");
                Equal(true, Entries(r.ZipPath).Contains("iracing.setups/documents/x.sto"));
                Equal(2, r.FileCount); Equal(1, r.Problems.Count);
            }
        }

        private static void Junction(string link, string target)
        {
            var p = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("cmd.exe", "/c mklink /J \"" + link + "\" \"" + target + "\"")
                { UseShellExecute = false, RedirectStandardOutput = true, CreateNoWindow = true });
            p.WaitForExit();
            Equal(0, p.ExitCode);
        }

        public static void Abbruch_hinterlaesst_keine_Datei()
        {
            using (var s = new Sandbox())
            {
                for (int i = 0; i < 20; i++) s.Put(@"Documents\iRacing\profiles\" + i + ".ini", new string('x', 5000));
                var cancel = new CancellationTokenSource();
                var progress = new Direct(p => { if (p.Done > 20000) cancel.Cancel(); });
                try { s.Backup.Create(new[] { "iracing" }, s.Target, progress, cancel.Token); throw new Exception("Abbruch erwartet"); }
                catch (OperationCanceledException) { }
                Equal(0, Directory.GetFiles(s.Target).Length);
            }
        }

        private sealed class Direct : IProgress<ProgressInfo>
        {
            private readonly Action<ProgressInfo> _action;
            public Direct(Action<ProgressInfo> action) { _action = action; }
            public void Report(ProgressInfo value) { _action(value); }
        }

        public static void Fremde_und_neuere_Backups_werden_erklaert()
        {
            using (var s = new Sandbox())
            {
                string text = s.Put("a.zip", "kein zip");
                Equal(true, Throws(() => BackupArchive.Open(text)).Contains("beschädigt"));
                string foreign = s.Root + @"\b.zip";
                using (ZipArchive z = ZipFile.Open(foreign, ZipArchiveMode.Create)) z.CreateEntry("x");
                Equal(true, Throws(() => BackupArchive.Open(foreign)).Contains("nicht mit"));
                s.Put(@"Documents\iRacing\app.ini", "a");
                string zip = s.Save("iracing").ZipPath;
                Rewrite(zip, "manifest.json", ManifestOf(zip).Replace("\"Format\":1", "\"Format\":2"));
                Equal(true, Throws(() => BackupArchive.Open(zip)).Contains("neueren Version"));
            }
        }

        public static void SimHub_Teile_ueberschneiden_sich_nicht()
        {
            using (var s = new Sandbox())
            {
                s.Put(@"SimHub\PluginsData\Common\a.json", "a"); s.Put(@"SimHub\SimHubWPF.exe", "e");
                s.Put(@"SimHub\Packages\PackagesInstalled.json", "p"); s.Put(@"SimHub\ShakeItBassShakers\p.json", "s");
                Equal("simhub/program/PluginsData/Common/a.json|simhub/program/ShakeItBassShakers/p.json|simhub.program/program/SimHubWPF.exe|manifest.json",
                    string.Join("|", Entries(s.Save("simhub", "simhub.program").ZipPath)));
            }
        }

        public static void Einstellungen_bleiben_erhalten_und_ueberstehen_Schaeden()
        {
            using (var s = new Sandbox())
            {
                string file = s.Root + @"\cfg\settings.json";
                var a = new AppSettings { BackupFolder = @"\\NAS\Rennen\Backups" };
                a.RestoreSelection["simhub"] = false;
                a.Save(file);
                AppSettings b = AppSettings.Load(file);
                Equal(@"\\NAS\Rennen\Backups", b.BackupFolder);
                Equal(false, AppSettings.IsSelected(b.RestoreSelection, "simhub", true));
                Equal(true, AppSettings.IsSelected(b.RestoreSelection, "iracing", true));
                File.WriteAllText(file, "{kaputt");
                // Nie still auf den Standardordner ausweichen: Der Benutzer muss neu wählen.
                Equal("", AppSettings.Load(file).BackupFolder);
                AppSettings.Load(file).Save(file);
                Equal("", AppSettings.Load(file).BackupFolder);
                Equal(new AppSettings().BackupFolder, AppSettings.Load(file + ".fehlt").BackupFolder);
            }
        }

        public static void Nicht_erreichbarer_Ordner_wird_gemeldet()
        {
            using (var s = new Sandbox())
            {
                string free = Enumerable.Range('A', 26).Select(c => (char)c + ":").First(d => !Directory.Exists(d + "\\"));
                var roots = new Dictionary<string, string> { { "Documents", free + @"\Dokumente" }, { "Local", s.Root + @"\Local" }, { "Roaming", s.Root + @"\Roaming" } };
                s.Put(@"Local\iRacing\_useSteam.txt", "1");
                BackupResult r = new BackupEngine(Catalog.Apps, new PathResolver(roots)).Create(new[] { "iracing" }, s.Target, null, CancellationToken.None);
                Equal(1, r.Problems.Count);
                Equal(true, r.Problems[0].Path.StartsWith(free));
            }
        }

        public static void Gewaehltes_Programm_ohne_Dateien_wird_gemeldet()
        {
            using (var s = new Sandbox())
            {
                s.Put(@"Documents\iRacing\app.ini", "a");
                BackupResult r = s.Save("iracing", "racelab");
                Equal(1, r.Problems.Count);
                Equal(true, r.Problems[0].Path.Contains("RaceLab"));
            }
        }

        public static void Datei_im_Umbau_wird_nicht_als_gesichert_gemeldet()
        {
            using (var s = new Sandbox())
            {
                s.Put(@"Documents\iRacing\core.ini", "c");
                string busy = s.Put(@"Documents\iRacing\app.ini", new string('a', 5000000));
                bool stop = false;
                var started = new ManualResetEvent(false);
                var writer = new Thread(() =>
                {
                    using (var f = new FileStream(busy, FileMode.Append, FileAccess.Write, FileShare.ReadWrite))
                        while (!Volatile.Read(ref stop)) { f.WriteByte(65); f.Flush(); started.Set(); }
                });
                writer.Start(); started.WaitOne();
                BackupResult r;
                try { r = s.Save("iracing"); } finally { Volatile.Write(ref stop, true); writer.Join(); }
                Equal(1, r.FileCount); Equal(1, r.Problems.Count); Equal(busy, r.Problems[0].Path);
            }
        }

        public static void Datenbank_und_Begleitdatei_nur_gemeinsam()
        {
            using (var s = new Sandbox())
            {
                string db = s.Put(@"ProgramData\SteelSeries\GG\db\database.db", "db"); s.Put(@"ProgramData\SteelSeries\GG\db\database.db-wal", "wal"); s.Put(@"ProgramData\SteelSeries\GG\x.json", "x");
                var progress = new Direct(p => { if (p.Text == @"Sichern: db\database.db-wal") File.WriteAllText(db, "inzwischen anders"); });
                BackupResult r = s.Backup.Create(new[] { "steelseries" }, s.Target, progress, CancellationToken.None);
                Equal(1, r.FileCount); Equal(1, r.Problems.Count);
            }
        }

        public static void Datenbank_bleibt_ganz_alt_wenn_Begleitdatei_blockiert()
        {
            using (var s = new Sandbox())
            {
                string db = @"ProgramData\SteelSeries\GG\db\database.db";
                s.Put(db, "alt");
                string zip = s.Save("steelseries").ZipPath;
                s.Put(db, "neu"); string wal = s.Put(db + "-wal", "wal");
                using (new FileStream(wal, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
                {
                    RestoreResult r = s.Load(zip, "steelseries");
                    Equal(1, r.Problems.Count); Equal(0, r.FileCount);
                }
                Equal("neu", s.Get(db)); Equal("wal", s.Get(db + "-wal"));
                Equal(2, Directory.GetFiles(s.Root + @"\ProgramData\SteelSeries\GG\db").Length);
            }
        }

        public static void Datenbank_mit_Begleitdatei_wird_gemeinsam_ersetzt()
        {
            using (var s = new Sandbox())
            {
                string db = @"ProgramData\SteelSeries\GG\db\database.db";
                s.Put(db, "alt"); s.Put(db + "-wal", "walt");
                string zip = s.Save("steelseries").ZipPath;
                s.Put(db, "neu"); s.Put(db + "-wal", "wneu"); s.Put(db + "-shm", "sneu");
                RestoreResult r = s.Load(zip, "steelseries");
                Equal(2, r.FileCount); Equal(0, r.Problems.Count);
                Equal("alt", s.Get(db)); Equal("walt", s.Get(db + "-wal")); Equal(null, s.Get(db + "-shm"));
                Equal(2, Directory.GetFiles(s.Root + @"\ProgramData\SteelSeries\GG\db").Length);
            }
        }

        public static void Programmdatei_unter_Einstellungen_wird_abgelehnt()
        {
            using (var s = new Sandbox())
            {
                s.Put(@"SimHub\PluginsData\p.json", "p");
                string zip = s.Save("simhub").ZipPath;
                Rewrite(zip, "manifest.json", ManifestOf(zip).Replace(@"PluginsData\\p.json", "SimHubWPF.exe"));
                Equal(true, Throws(() => s.Load(zip, "simhub")).Contains("unzulässigen Pfad"));
            }
        }

        public static void Leere_Eintraege_im_Inhaltsverzeichnis_werden_erklaert()
        {
            using (var s = new Sandbox())
            {
                s.Put(@"Documents\iRacing\app.ini", "a");
                string zip = s.Save("iracing").ZipPath;
                Rewrite(zip, "manifest.json", "{\"Format\":1,\"Apps\":[null],\"Files\":[null]}");
                Equal(true, Throws(() => BackupArchive.Open(zip)).Contains("beschädigt"));
            }
        }

        private const string Paint = @"Documents\iRacing\paint\";

        public static void Setups_Liveries_und_Laps_sind_eigene_Teile()
        {
            using (var s = new Sandbox())
            {
                s.Put(@"Documents\iRacing\app.ini", "a"); s.Put(@"Documents\iRacing\setups\bmwm4gt3\spa.sto", "s");
                s.Put(Paint + @"bmwm4gt3\car_123.tga", "l"); s.Put(@"Documents\iRacing\lapfiles\bmwm4gt3\spa.blap", "b"); s.Put(@"Documents\iRacing\lapfiles\bmwm4gt3\spa.olap", "o");
                Equal("iracing/documents/app.ini|manifest.json", string.Join("|", Entries(s.Save("iracing").ZipPath)));
                Equal("iracing.setups/documents/bmwm4gt3/spa.sto|iracing.liveries/documents/bmwm4gt3/car_123.tga|iracing.laps/documents/bmwm4gt3/spa.blap|iracing.laps/documents/bmwm4gt3/spa.olap|manifest.json",
                    string.Join("|", Entries(s.Save("iracing.setups", "iracing.liveries", "iracing.laps").ZipPath)));
                Equal(false, Catalog.FindPart(Catalog.Apps, "iracing.laps").DefaultOn);
            }
        }

        public static void Mit_ID_nur_eigene_Liveries()
        {
            using (var s = new Sandbox())
            {
                foreach (string own in new[] { @"m4\car_123.tga", @"m4\car_num_123.tga", @"m4\car_spec_123.mip", @"m4\car_decal_123.tga", @"m4\car_team_9001.tga", @"m4\car_num_team_9001.tga",
                    "helmet_123.tga", "suit_123.tga", @"m4\Mein Entwurf.tga", @"m4\car_entwurf_2.tga" }) s.Put(Paint + own, "eigen");
                foreach (string other in new[] { @"m4\car_1234.tga", @"m4\car_num_555.tga", @"m4\car_spec_555.mip", @"m4\car_team_77.tga", "HELMET_555.TGA", "suit_555.tga" }) s.Put(Paint + other, "fremd");
                Equal(16, s.Save("iracing.liveries").FileCount);
                s.Backup.LiveryIds = new[] { "123", "9001" };
                BackupResult r = s.Save("iracing.liveries");
                Equal(0, r.Problems.Count); Equal(10, r.FileCount);
                using (BackupArchive a = BackupArchive.Open(r.ZipPath)) Equal(false, a.Manifest.Files.Any(f => f.Path.Contains("555") || f.Path.Contains("1234") || f.Path.Contains("_77")));
            }
        }

        public static void Vertippte_ID_wird_gemeldet()
        {
            using (var s = new Sandbox())
            {
                s.Put(Paint + @"m4\car_123.tga", "x"); s.Put(Paint + @"m4\Mein Entwurf.tga", "x");
                s.Backup.LiveryIds = new[] { "132" };
                BackupResult r = s.Save("iracing.liveries");
                Equal(1, r.Problems.Count); Equal(true, r.Problems[0].Path.Contains("132"));
            }
        }

        public static void IDs_werden_aus_dem_Feld_gelesen()
        {
            string[] ids;
            Equal(true, LiveryFilter.TryParseIds(" 0123, 9001;123  77 ", out ids)); Equal("123|9001|77", string.Join("|", ids));
            Equal(true, LiveryFilter.TryParseIds("*", out ids)); Equal(0, ids.Length);
            foreach (string wrong in new[] { "", "  ", "abc", "12a", "-5", "0", "12345678901234", "* 5" }) Equal(false, LiveryFilter.TryParseIds(wrong, out ids));
        }

        private static void PutTelemetry(Sandbox s, string name, string yaml)
        {
            string path = s.Put(@"Documents\iRacing\telemetry\" + name, "");
            byte[] text = System.Text.Encoding.ASCII.GetBytes(yaml);
            using (var w = new BinaryWriter(File.Create(path)))
            {
                w.Write(new byte[16]); w.Write(text.Length); w.Write(144); w.Write(new byte[144 - 24]); w.Write(text);
            }
        }

        public static void Eigene_ID_wird_aus_Telemetrie_erkannt()
        {
            using (var s = new Sandbox())
            {
                Equal(null, OwnerId.Detect(s.Backup.Resolver));
                PutTelemetry(s, "a.ibt", "WeekendInfo:\n TrackID: 9\nDriverInfo:\n DriverCarIdx: 3\n DriverUserID: 4711\n Drivers:\n - CarIdx: 0\n   UserID: 99\n");
                s.Put(@"Documents\iRacing\telemetry\kaputt.ibt", new string('x', 500));
                Equal("4711", OwnerId.Detect(s.Backup.Resolver));
            }
        }

        public static void Eigene_ID_aus_Liveries_nur_wenn_eindeutig()
        {
            using (var s = new Sandbox())
            {
                s.Put(@"Documents\iRacing\paint\a\car_1.tga", ""); s.Put(@"Documents\iRacing\paint\a\car_2.tga", ""); s.Put(@"Documents\iRacing\paint\a\car_team_7.tga", "");
                Equal(null, OwnerId.Detect(s.Backup.Resolver));
                s.Put(@"Documents\iRacing\paint\b\car_1.tga", ""); s.Put(@"Documents\iRacing\paint\c\car_num_1.tga", "");
                Equal("1", OwnerId.Detect(s.Backup.Resolver));
            }
        }

        public static void SimHub_wird_nicht_mit_dem_USB_Treiber_verwechselt()
        {
            string pattern = Catalog.Apps.First(a => a.Id == "simhub").UninstallPattern;
            Equal(false, System.Text.RegularExpressions.Regex.IsMatch("SimHub USBD480 1.4.0.0 Screen driver", pattern));
            Equal(true, System.Text.RegularExpressions.Regex.IsMatch("SimHub version 9.11.2", pattern));
        }

        public static void Eigener_Ordner_gilt_fuer_Sichern_und_Wiederherstellen()
        {
            using (var s = new Sandbox())
            {
                s.Put(@"Anderswo\iRacing\app.ini", "alt"); s.Put(@"Anderswo\iRacing\setups\m4\spa.sto", "alt"); s.Put(@"Documents\iRacing\app.ini", "falsch");
                s.Backup.Resolver.Custom = new Dictionary<string, string> { { @"{Documents}\iRacing", s.Root + @"\Anderswo\iRacing" } };
                string zip = s.Save("iracing", "iracing.setups").ZipPath;
                s.Put(@"Anderswo\iRacing\app.ini", "neu"); s.Put(@"Anderswo\iRacing\setups\m4\spa.sto", "neu");
                s.Load(zip, "iracing", "iracing.setups");
                Equal("alt", s.Get(@"Anderswo\iRacing\app.ini")); Equal("alt", s.Get(@"Anderswo\iRacing\setups\m4\spa.sto"));
                Equal("falsch", s.Get(@"Documents\iRacing\app.ini"));
                Equal(@"{Documents}\iRacing|{Local}\iRacing|{Roaming}\iracing-electron", string.Join("|", PathResolver.TemplatesOf(Catalog.Apps[0])));
            }
        }

        public static void Zu_allgemeine_Ordner_werden_abgelehnt()
        {
            foreach (string folder in new[] { @"C:\", @"D:\", @"C:\Users", @"C:\Windows\System32", Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments) })
                Equal(true, PathResolver.WhyUnsuitable(folder) != null);
            Equal(null, PathResolver.WhyUnsuitable(@"D:\Sim\SimHub"));
        }

        public static void Programm_ohne_bekannten_Ordner_braucht_erst_eine_Wahl()
        {
            using (var s = new Sandbox())
            {
                s.Put(@"Presets\gt3.json", "alt");
                s.Backup.Resolver.Custom = new Dictionary<string, string> { { @"{Choose}\SimPro Manager", s.Root + @"\Presets" } };
                string zip = s.Save("simpro").ZipPath;
                s.Backup.Resolver.Custom = null;
                Equal(true, Throws(() => s.Load(zip, "simpro")).Contains("SimPro Manager"));
                s.Backup.Resolver.Custom = new Dictionary<string, string> { { @"{Choose}\SimPro Manager", s.Root + @"\Neu" } };
                s.Load(zip, "simpro");
                Equal("alt", s.Get(@"Neu\gt3.json"));
            }
        }

        public static void Einzeldateien_in_Dokumente_sperren_den_Ordner_nicht()
        {
            using (var s = new Sandbox())
            {
                Equal(TargetState.Missing, s.Backup.CheckTarget(s.Root + @"\Documents\iRacing Backup").State);
                s.Put(@"Documents\irFFB.ini", "i"); s.Put(@"Documents\privat.txt", "p"); s.Put(@"Documents\sub\irFFB.ini", "x");
                Equal("irffb/documents/irFFB.ini|manifest.json", string.Join("|", Entries(s.Save("irffb").ZipPath)));
                Equal(false, Inspector.Report(s.Backup, new string[0], CancellationToken.None).Contains("privat.txt"));
            }
        }

        public static void Luecken_aus_den_Pruefberichten_sind_geschlossen()
        {
            using (var s = new Sandbox())
            {
                foreach (string f in new[] { "config.json", "key_bindings.json", "key_bindings2.json", "vr.json", "user-preferences_v5.json", "race_events.json", "user-preferences_v5.json.tmp-1" })
                    s.Put(@"Roaming\RacelabApps\" + f, "x");
                s.Put(@"Documents\iRacing\app.ini", "a"); s.Put(@"Documents\iRacing\iRacingSim64DX11__12h.dmp", "d"); s.Put(@"Roaming\Elgato\StreamDeck\NodeJS\n.exe", "n"); s.Put(@"Roaming\Elgato\StreamDeck\ProfilesV3\p.json", "p");
                List<string> names = Entries(s.Save("racelab", "iracing", "streamdeck").ZipPath);
                Equal(1 + 5 + 1 + 1, names.Count);
                Equal(true, Entries(s.Save("iracing.logs").ZipPath).Contains("iracing.logs/crash/iRacingSim64DX11__12h.dmp"));
            }
        }

        public static void Delta_nimmt_aus_dem_Benutzerordner_nur_seine_Datei()
        {
            using (var s = new Sandbox())
            {
                s.Put(@"Profile\.coachdavedelta.settings.json", "{}"); s.Put(@"Profile\.ssh\id", "geheim"); s.Put(@"Profile\notiz.json", "privat");
                Equal("delta/profile/.coachdavedelta.settings.json|manifest.json", string.Join("|", Entries(s.Save("delta").ZipPath)));
                s.Put(@"Roaming\TradingPaints Downloader\new_config.xml", "<a/>");
                Equal(true, Entries(s.Save("tradingpaints").ZipPath).Contains("tradingpaints/roaming/new_config.xml"));
            }
        }

        public static void Abweichende_Versionen_werden_genannt()
        {
            var manifest = new Manifest();
            foreach (string id in new[] { "racelab", "crewchief", "simhub", "obs" }) manifest.Apps.Add(new ManifestApp { Id = id, Name = id, Version = "2.0" });
            var now = new Dictionary<string, string> { { "racelab", "2.0" }, { "crewchief", "1.9" }, { "simhub", null }, { "obs", "" } };
            List<string> notes = RestoreEngine.VersionNotes(manifest, Catalog.Apps.Where(a => now.ContainsKey(a.Id)), a => now[a.Id]);
            Equal("CrewChief: installiert 1.9, im Backup 2.0|SimHub: nicht installiert, im Backup 2.0", string.Join("|", notes));
        }

        public static void Login_Hinweis_ohne_Kennwort()
        {
            Equal("max@example.org", string.Join("|", LoginHints.In("{\"email\":\"max@example.org\",\"password\":\"geheim1\",\"token\":\"abc123\",\"userName\":\"\"}")));
            Equal("Rennmax", string.Join("|", LoginHints.In("<setting name=\"iracing_username\" serializeAs=\"String\">\r\n<value>Rennmax</value></setting><setting name=\"user_password\"><value>geheim</value>")));
            Equal("maxtv", string.Join("|", LoginHints.In("[Output]\nName=Profil1\n[Twitch]\nToken=geheim\nName=maxtv\n[Audio]\nName=x\n")));
            Equal("", string.Join("|", LoginHints.In("{\"username\":true,\"login\":null,\"path\":\"C:\\\\x\",\"emailPassword\":\"geheim\",\"loginToken\":\"geheim\"}")));
        }

        public static void Programmliste_nennt_Versionen_und_gesicherte_Teile()
        {
            using (var s = new Sandbox())
            {
                s.Put(@"Documents\iRacing\app.ini", "a"); s.Put(@"Documents\iRacing\paint\a\car_4711.tga", "t");
                BackupResult r = s.Save("iracing");
                var installed = new[] { new InstalledApp { Name = "Beispiel", Version = "3.4", Publisher = "Firma", Folder = "" }, new InstalledApp { Name = "Treiberteil", Version = "1", Publisher = "", Hidden = true } };
                string text = SoftwareList.Build(s.Backup, new[] { "iracing" }, installed, Detector.Scan(s.Backup, CancellationToken.None), Path.GetFileName(r.ZipPath), true);
                Equal(true, text.Contains("iRacing-ID 4711")); Equal(true, text.Contains("Beispiel") && text.Contains("3.4") && text.Contains("Firma"));
                Equal(false, text.Contains("Treiberteil")); Equal(true, text.Contains(Path.GetFileName(r.ZipPath)));
                Equal(true, SoftwareList.FileFor(r.ZipPath).EndsWith("_Programme.txt"));
            }
        }

        public static void Englisch_ist_vollstaendig()
        {
            foreach (AppDefinition app in Catalog.Apps)
                foreach (Text text in app.Parts.Select(p => p.Title).Concat(app.RestoreHint == null ? new Text[0] : new[] { app.RestoreHint }))
                    Equal(false, string.IsNullOrWhiteSpace(text.English) || text.English.Any(c => "äöüÄÖÜß«»".IndexOf(c) >= 0));
            try
            {
                L.Use("en");
                using (var s = new Sandbox()) Equal("Please choose a backup folder.", s.Backup.CheckTarget("").Message);
            }
            finally { L.Use("de"); }
        }

        public static void Backup_der_Version_1_0_bleibt_lesbar()
        {
            using (var s = new Sandbox())
            {
                // Damals lagen Setups und Liveries noch im Hauptteil.
                s.Put(@"Documents\iRacing\app.ini", "alt");
                string zip = s.Save("iracing").ZipPath;
                Rewrite(zip, "manifest.json", ManifestOf(zip).Replace("\"app.ini\"", @"""setups\\m4\\spa.sto"""));
                using (ZipArchive z = ZipFile.Open(zip, ZipArchiveMode.Update))
                    using (var w = new StreamWriter(z.CreateEntry("iracing/documents/setups/m4/spa.sto").Open())) w.Write("alt");
                RestoreResult r = s.Load(zip, "iracing");
                Equal(0, r.Problems.Count); Equal("alt", s.Get(@"Documents\iRacing\setups\m4\spa.sto"));
            }
        }

        public static void Pruefbericht_zeigt_Luecken_aber_keine_Inhalte()
        {
            using (var s = new Sandbox())
            {
                s.Put(@"Roaming\RacelabApps\user-preferences_v5.json", "GEHEIM"); s.Put(@"Roaming\RacelabApps\neuer-ordner\layout.json", "GEHEIM");
                s.Put(@"Local\RaceLab Updater\x.json", "GEHEIM");
                string text = Inspector.Report(s.Backup, new[] { s.Root + @"\Roaming", s.Root + @"\Local" }, CancellationToken.None);
                Equal(false, text.Contains("GEHEIM"));
                Equal(false, text.IndexOf(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), StringComparison.OrdinalIgnoreCase) >= 0);
                Equal(false, text.IndexOf(Environment.MachineName, StringComparison.OrdinalIgnoreCase) >= 0);
                Equal(true, text.Contains("user-preferences_v5.json")); Equal(true, text.Contains("neuer-ordner")); Equal(true, text.Contains("RaceLab Updater"));
                Equal(true, text.Contains("nicht erfasst"));
            }
        }

        private static readonly byte[] Sample = Enumerable.Range(0, 200000).Select(i => (byte)(i * 7 + i / 251)).ToArray();

        private static byte[] Encrypted(byte[] data)
        {
            var file = new MemoryStream();
            using (var vault = new EncryptingStream(file, "Test-Passwort")) { vault.Write(data, 0, data.Length); vault.Finish(); }
            return file.ToArray();
        }

        private static byte[] Decrypted(byte[] file, string password)
        {
            using (var stream = new DecryptingStream(new MemoryStream(file), password)) using (var copy = new MemoryStream()) { stream.CopyTo(copy); return copy.ToArray(); }
        }

        private static bool Fails<T>(Action action) where T : Exception
        {
            try { action(); return false; }
            catch (T) { return true; }
        }

        public static void Verschluesselung_hin_und_zurueck()
        {
            foreach (int size in new[] { 0, 1, 65535, 65536, 65537, 131072, 200000 })
            {
                byte[] data = Sample.Take(size).ToArray();
                Equal(true, Decrypted(Encrypted(data), "Test-Passwort").SequenceEqual(data));
            }
            using (var stream = new DecryptingStream(new MemoryStream(Encrypted(Sample)), "Test-Passwort"))
            {
                Equal(200000L, stream.Length);
                stream.Seek(-10, SeekOrigin.End); Equal((int)Sample[199990], stream.ReadByte());
                stream.Position = 65536; Equal((int)Sample[65536], stream.ReadByte());
            }
            Equal(false, Encrypted(Sample).SequenceEqual(Encrypted(Sample))); // jedes Mal neues Salz
        }

        public static void Verschluesselung_erkennt_Veraenderungen()
        {
            byte[] good = Encrypted(Sample);
            int head = 61, record = 65600; // Kopf und voller Block laut docs/encryption.md
            Equal(true, Fails<PasswordException>(() => Decrypted(good, "falsch")));
            Equal(true, Fails<PasswordException>(() => Decrypted(good, null)));
            foreach (int at in new[] { head, head + 5000, head + record - 1, head + record + 20, good.Length - 1 })
            {
                byte[] bad = (byte[])good.Clone(); bad[at] ^= 1;
                Equal(true, Fails<InvalidDataException>(() => Decrypted(bad, "Test-Passwort")));
            }
            Equal(true, Fails<InvalidDataException>(() => Decrypted(good.Take(head + 2 * record).ToArray(), "Test-Passwort"))); // Ende fehlt
            Equal(true, Fails<InvalidDataException>(() => Decrypted(good.Take(good.Length - 16).ToArray(), "Test-Passwort")));
            Equal(true, Fails<InvalidDataException>(() => Decrypted(good.Take(head).ToArray(), "Test-Passwort")));
            byte[] swapped = good.Take(head).Concat(good.Skip(head + record).Take(record)).Concat(good.Skip(head).Take(record)).Concat(good.Skip(head + 2 * record)).ToArray();
            Equal(true, Fails<InvalidDataException>(() => Decrypted(swapped, "Test-Passwort")));
        }

        /// <summary>Entschlüsselt nur nach der Beschreibung in docs/encryption.md, ohne den Code des Tools.</summary>
        public static void Dateiformat_entspricht_der_Beschreibung()
        {
            byte[] f = Encrypted(Sample.Take(100).ToArray());
            byte[] master, encryption, mac;
            using (var kdf = new System.Security.Cryptography.Rfc2898DeriveBytes("Test-Passwort", f.Skip(13).Take(16).ToArray(), BitConverter.ToInt32(f, 9), System.Security.Cryptography.HashAlgorithmName.SHA256)) master = kdf.GetBytes(32);
            using (var h = new System.Security.Cryptography.HMACSHA256(master))
            {
                encryption = h.ComputeHash(System.Text.Encoding.ASCII.GetBytes("iRbackup encryption"));
                mac = h.ComputeHash(System.Text.Encoding.ASCII.GetBytes("iRbackup authentication"));
            }
            byte[] body = f.Skip(61).ToArray();
            using (var h = new System.Security.Cryptography.HMACSHA256(mac))
            {
                Equal(true, h.ComputeHash(BitConverter.GetBytes(-1L).Concat(new byte[] { 0 }).Concat(f.Take(29)).ToArray()).SequenceEqual(f.Skip(29).Take(32)));
                Equal(true, h.ComputeHash(BitConverter.GetBytes(0L).Concat(new byte[] { 1 }).Concat(body.Take(body.Length - 32)).ToArray()).SequenceEqual(body.Skip(body.Length - 32)));
            }
            using (var aes = System.Security.Cryptography.Aes.Create())
            using (var d = aes.CreateDecryptor(encryption, body.Take(16).ToArray()))
                Equal(true, d.TransformFinalBlock(body, 16, body.Length - 48).SequenceEqual(Sample.Take(100)));
        }

        public static void Verschluesseltes_Backup_verraet_nichts_und_laesst_sich_wiederherstellen()
        {
            using (var s = new Sandbox())
            {
                s.Put(@"Documents\iRacing\app.ini", "STRENG-GEHEIM"); s.Put(@"Documents\iRacing\setups\m4\mein-setup.sto", "x");
                s.Backup.Password = "Test-Passwort"; s.Backup.SoftwareList = "LISTE-MIT-LOGIN";
                string file = s.Save("iracing", "iracing.setups").ZipPath;
                Equal(".irbackup", Path.GetExtension(file));
                Equal(1, Directory.GetFiles(s.Target).Length); // keine unverschlüsselten Reste
                string raw = System.Text.Encoding.ASCII.GetString(File.ReadAllBytes(file));
                foreach (string word in new[] { "GEHEIM", "app.ini", "mein-setup", "manifest", "LISTE", "iracing/" }) Equal(false, raw.Contains(word));
                Equal(true, Fails<PasswordException>(() => BackupArchive.Open(file).Dispose()));
                Equal(true, Fails<PasswordException>(() => BackupArchive.Open(file, "test-passwort").Dispose()));
                s.Put(@"Documents\iRacing\app.ini", "neu");
                RestoreResult r;
                using (BackupArchive archive = BackupArchive.Open(file, "Test-Passwort"))
                {
                    Equal("LISTE-MIT-LOGIN", archive.ReadSoftwareList());
                    r = s.Restore.Restore(archive, s.Restore.Plan(archive.Manifest, new[] { "iracing" }), s.Target, null, null, CancellationToken.None);
                }
                Equal(0, r.Problems.Count); Equal("STRENG-GEHEIM", s.Get(@"Documents\iRacing\app.ini"));
                Equal(".irbackup", Path.GetExtension(r.SafetyBackup)); // auch die Sicherheitskopie ist verschlüsselt
                using (BackupArchive archive = BackupArchive.Open(r.SafetyBackup, "Test-Passwort")) Equal(null, archive.ReadSoftwareList());
            }
        }

        public static void Passwort_wird_nur_geschuetzt_gespeichert()
        {
            using (var s = new Sandbox())
            {
                string file = s.Root + @"\e.json";
                new AppSettings { Encrypt = true, Password = "Test-Passwort" }.Save(file);
                Equal(false, File.ReadAllText(file).Contains("Test-Passwort"));
                AppSettings loaded = AppSettings.Load(file);
                Equal(true, loaded.Encrypt); Equal("Test-Passwort", loaded.Password);
                loaded.Password = null; loaded.Save(file);
                Equal(null, AppSettings.Load(file).Password);
                Equal(null, new AppSettings { ProtectedPassword = "AAAA" }.Password);
            }
        }

        public static void Einstellungen_des_alten_Namens_gelten_weiter()
        {
            using (var s = new Sandbox())
            {
                new AppSettings { BackupFolder = @"D:\Meine" }.Save(s.Root + @"\alt.json");
                AppSettings.TakeOver(s.Root + @"\alt.json", s.Root + @"\neu\settings.json");
                Equal(@"D:\Meine", AppSettings.Load(s.Root + @"\neu\settings.json").BackupFolder);
                new AppSettings { BackupFolder = @"E:\x" }.Save(s.Root + @"\alt.json");
                AppSettings.TakeOver(s.Root + @"\alt.json", s.Root + @"\neu\settings.json"); // Neues nie überschreiben
                Equal(@"D:\Meine", AppSettings.Load(s.Root + @"\neu\settings.json").BackupFolder);
            }
        }

        public static void Profile_werden_einzeln_exportiert()
        {
            using (var s = new Sandbox())
            {
                s.Put(@"Local\Simucube\Tuner\profiles\1.json", "{\"id\":1,\"name\":\"GT3 weich\"}"); s.Put(@"Local\Fanatec\FanaLab\settings\gt4\bmw.pws", "bin");
                List<ProfileFile> all = ProfileExport.List(s.Backup.Apps, s.Backup.Resolver, CancellationToken.None);
                Equal("GT3 weich|bmw", string.Join("|", all.Select(p => p.Name)));
                string target = s.Root + @"\export";
                ExportResult r = ProfileExport.Export(all.Take(1), target, CancellationToken.None);
                Equal(0, r.Problems.Count); Equal(1, r.FileCount); Equal(true, s.Get(@"export\Simucube Tuner\1.json").Contains("GT3 weich"));
                Equal(1, Directory.GetFiles(target, "*", SearchOption.AllDirectories).Length);
                s.Put(@"export\Simucube Tuner\1.json", "vorhanden");
                ProfileExport.Export(all, target, CancellationToken.None);
                Equal("vorhanden", s.Get(@"export\Simucube Tuner\1.json")); Equal(true, s.Get(@"export\Simucube Tuner\1 (2).json") != null);
                Equal("bin", s.Get(@"export\Fanatec App _ FanaLab\gt4\bmw.pws"));
            }
        }

        public static void Versionen_ohne_Aussage_gelten_als_unbekannt()
        {
            Equal(true, InstalledApps.IsPlaceholder("1.0.0.0")); Equal(true, InstalledApps.IsPlaceholder("")); Equal(false, InstalledApps.IsPlaceholder("1.0.0.1"));
            Equal(true, string.CompareOrdinal(InstalledApps.SortKey("10.2"), InstalledApps.SortKey("9.13")) > 0);
            Equal(true, InstalledApps.IsProcess("garage61-agent*", "Garage61-Agent-2026-ab")); Equal(false, InstalledApps.IsProcess("obs64", "obs64x"));
        }

        public static void Programmliste_begruendet_und_verschweigt_Logins_auf_Wunsch()
        {
            using (var s = new Sandbox())
            {
                s.Put(@"Roaming\obs-studio\basic\profiles\a\basic.ini", "[Twitch]\nName=testfahrer\n");
                List<PartScan> scan = Detector.Scan(s.Backup, CancellationToken.None);
                string open = SoftwareList.Build(s.Backup, new string[0], new InstalledApp[0], scan, "x", true), closed = SoftwareList.Build(s.Backup, new string[0], new InstalledApp[0], scan, "x", false);
                Equal(true, open.Contains("testfahrer")); Equal(false, closed.Contains("testfahrer"));
                Equal(true, open.Contains("Keine Sicherung nötig (nicht angekreuzt)")); Equal(false, open.Contains("Gesichert: nein"));
            }
        }

        public static void Online_Dienste_nur_mit_Installation_und_Login()
        {
            using (var s = new Sandbox())
            {
                s.Put(@"Documents\VrsOne\settings.json", "{\"username\":\"testfahrer\",\"token\":\"GEHEIM\"}"); s.Put(@"Roaming\garage61-install\config", "email=test@example.invalid\n");
                foreach (AppDefinition app in Catalog.Apps.Where(a => a.NoBackupNeeded)) Equal(false, app.Parts.Any(p => p.DefaultOn));
                Equal("delta,garage61,itelemetry,tradingpaints,vrs", string.Join(",", Catalog.Apps.Where(a => a.NoBackupNeeded).Select(a => a.Id).OrderBy(i => i, StringComparer.Ordinal)));
                List<PartScan> scan = Detector.Scan(s.Backup, CancellationToken.None);
                string text = SoftwareList.Build(s.Backup, new string[0], new InstalledApp[0], scan, "x", true);
                Equal(true, text.Contains("nur Installation und Login erfasst")); Equal(false, text.Contains("GEHEIM"));
                Equal(true, text.Contains("testfahrer")); Equal(true, text.Contains("test@example.invalid"));
                // Von Hand angekreuzt und aus alten Backups geht es weiterhin.
                string zip = s.Save("vrs").ZipPath; s.Put(@"Documents\VrsOne\settings.json", "neu");
                s.Load(zip, "vrs"); Equal(true, s.Get(@"Documents\VrsOne\settings.json").Contains("testfahrer"));
            }
        }

        public static void Katalog_hat_eindeutige_IDs()
        {
            List<BackupPart> parts = Catalog.Apps.SelectMany(a => a.Parts).ToList();
            Equal(parts.Count, parts.Select(p => p.Id).Distinct().Count());
            foreach (BackupPart p in parts) Equal(p.Locations.Length, p.Locations.Select(l => l.Id).Distinct().Count());
            foreach (AppDefinition a in Catalog.Apps) Equal(a.Id, a.MainPart.Id);
        }

        public static int Main(string[] args)
        {
            int failed = 0;
            foreach (MethodInfo test in typeof(Tests).GetMethods(BindingFlags.Public | BindingFlags.Static).Where(m => m.Name != "Main"))
            {
                try { test.Invoke(null, null); Console.WriteLine("OK      " + test.Name); }
                catch (TargetInvocationException ex) { failed++; Console.WriteLine("FEHLER  " + test.Name + ": " + ex.InnerException); }
            }
            Console.WriteLine(failed == 0 ? "Alle Tests bestanden." : failed + " Test(s) fehlgeschlagen.");
            return failed;
        }
    }
}
