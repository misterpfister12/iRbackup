using System;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace IRacingBackup.Tests
{
    /// <summary>Erzeugt die Bilder für die README: das echte Fenster mit erfundenen Daten in einem Wegwerf-Ordner.</summary>
    public static class UiShots
    {
        private static T Field<T>(object form, string name) { return (T)form.GetType().GetField(name, BindingFlags.NonPublic | BindingFlags.Instance).GetValue(form); }

        /// <param name="args">Zielordner für die Bilder, danach die Sprache (de oder en).</param>
        [STAThread]
        public static void Main(string[] args)
        {
            Application.EnableVisualStyles();
            L.Use(args[1]);
            using (var s = new Sandbox())
            {
                s.Put(@"Documents\iRacing\app.ini", new string('a', 34000)); s.Put(@"Documents\iRacing\replay\r.rpy", new string('r', 9000000));
                s.Put(@"Documents\iRacing\setups\bmwm4gt3\spa.sto", new string('s', 4000)); s.Put(@"Documents\iRacing\lapfiles\x.blap", new string('b', 9000));
                for (int i = 0; i < 4; i++) s.Put(@"Documents\iRacing\paint\car" + i + @"\car_123456.tga", new string('l', 400000));
                s.Put(@"Documents\RaceLabApps\layout.json", new string('l', 80000)); s.Put(@"Local\Britton_IT_Ltd\user.config", new string('c', 9000));
                s.Put(@"SimHub\PluginsData\p.json", new string('p', 700000)); s.Put(@"SimHub\SimHubWPF.exe", new string('e', 5000000));
                s.Put(@"Roaming\Elgato\StreamDeck\ProfilesV3\p.json", new string('p', 60000));
                string[] names = { "GT3 – soft", "GT3 – Nordschleife", "Formula", "Oval" };
                for (int i = 0; i < names.Length; i++) s.Put(@"Local\Simucube\Tuner\profiles\" + (i + 1) + ".json", "{\"name\":\"" + names[i] + "\"}" + new string(' ', 800));
                foreach (string car in new[] { "BMW M4 GT3", "Porsche 992 Cup" }) s.Put(@"Local\Fanatec\FanaLab\settings\" + car + ".pws", new string('x', 1500));
                string settings = s.Root + @"\settings.json";
                new AppSettings { BackupFolder = s.Target, Language = args[1] }.Save(settings);

                var form = new MainForm(s.Backup, settings, null);
                form.Shown += async (sender, e) =>
                {
                    await form.Ready;
                    form.GetType().GetField("_checkedFolder", BindingFlags.NonPublic | BindingFlags.Instance).SetValue(form, @"D:\Backups\iRbackup"); // nicht prüfen
                    Field<TextBox>(form, "_folder").Text = @"D:\Backups\iRbackup";
                    // Versionen dieses PCs gehören nicht ins Bild.
                    ListView apps = Field<ListView>(form, "_apps");
                    foreach (ListViewItem item in apps.Items.Cast<ListViewItem>().ToList())
                        if (Directory.Exists(s.Root) && item.SubItems[3].Text == "–") item.Remove(); else item.SubItems[2].Text = "";
                    Save(form, args[0] + "\\backup.png");
                    Field<TabControl>(form, "_tabs").SelectedIndex = 2;
                    await Task.Delay(600);
                    foreach (ListViewItem item in Field<ListView>(form, "_profiles").Items) item.Checked = item.Text.StartsWith("GT3");
                    Save(form, args[0] + "\\profiles.png");
                    form.Close();
                };
                Application.Run(form);
            }
        }

        private static void Save(Form form, string file)
        {
            form.Refresh();
            using (var image = new Bitmap(form.Width, form.Height))
            {
                form.DrawToBitmap(image, new Rectangle(Point.Empty, form.Size));
                image.Save(file);
            }
        }
    }
}
