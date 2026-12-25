using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace IRacingBackup
{
    public sealed class MainForm : Form
    {
        /// <summary>Eine ankreuzbare Zeile in einer der beiden Programmlisten.</summary>
        private sealed class Row
        {
            public string PartId;
            public string Text;
            public string Status;
            public string Version;
            /// <summary>Nur beim Wiederherstellen: die jetzt installierte Version.</summary>
            public string Now;
            public long Size;
            public bool Enabled;
        }

        private sealed class BackupFile
        {
            public string Path;
            public long Size;
            public Manifest Manifest;
            public string Error;
            public DateTime ModifiedUtc;
            /// <summary>Verschlüsselt, und das Passwort ist noch nicht bekannt.</summary>
            public bool Locked;
            /// <summary>Passwort, mit dem sich das Backup öffnen liess; null bei unverschlüsselten.</summary>
            public string Password;
        }

        private readonly BackupEngine _engine;
        private readonly RestoreEngine _restore;
        private readonly string _settingsFile;
        private readonly StartOptions _options;
        private readonly AppSettings _settings;

        private readonly TextBox _folder = new TextBox();
        private readonly Button _browse = MakeButton(L.T("Ändern …", "Change …"));
        private readonly Label _folderState = new Label { AutoSize = true };
        private readonly TabControl _tabs = new TabControl { Dock = DockStyle.Fill };
        private readonly ListView _apps = MakeList(true);
        private readonly Label _total = new Label { AutoSize = true, Anchor = AnchorStyles.Left };
        private readonly TextBox _ids = new TextBox { Width = 170, Anchor = AnchorStyles.Left, MaxLength = 200 };
        private readonly Label _idsLabel = new Label { Text = L.T("Eigene iRacing-ID für Liveries:", "Your iRacing ID for liveries:"), AutoSize = true, Anchor = AnchorStyles.Left, Margin = new Padding(0, 0, 8, 0) };
        private readonly Label _idsState = new Label { AutoSize = true, Anchor = AnchorStyles.Left, Margin = new Padding(8, 0, 0, 0) };
        private readonly System.Windows.Forms.Timer _idsDelay = new System.Windows.Forms.Timer { Interval = 500 };
        private readonly CheckBox _encrypt = new CheckBox { Text = L.T("Backup mit Passwort verschlüsseln", "Encrypt backup with a password"), AutoSize = true, Anchor = AnchorStyles.Left, Margin = new Padding(3, 0, 8, 0) };
        private readonly Label _encryptState = new Label { AutoSize = true, Anchor = AnchorStyles.Left, ForeColor = SystemColors.GrayText, Margin = new Padding(0) };
        private readonly LinkLabel _changePassword = new LinkLabel { Text = L.T("Passwort ändern …", "Change password …"), AutoSize = true, Anchor = AnchorStyles.Left, Margin = new Padding(8, 0, 0, 0) };
        private readonly LinkLabel _reportLink = new LinkLabel { Text = L.T("Prüfbericht erstellen …", "Create report …"), AutoSize = true, Anchor = AnchorStyles.Right };
        private readonly Button _backupButton = MakeButton(L.T("Backup erstellen", "Create backup"));
        private readonly ListView _backups = MakeList(false);
        private readonly ListView _contents = MakeList(true);
        private readonly Button _openFile = MakeButton(L.T("Andere Datei öffnen …", "Open other file …"));
        private readonly Button _restoreButton = MakeButton(L.T("Ausgewählte wiederherstellen", "Restore selected"));
        private readonly Button _listButton = MakeButton(L.T("Programmliste …", "Program list …"));
        private readonly Label _step2 = Caption("");
        private readonly ListView _profiles = MakeList(true);
        private readonly Button _profileFolders = MakeButton(L.T("Ordner …", "Folders …"));
        private readonly Button _exportButton = MakeButton(L.T("Ausgewählte exportieren …", "Export selected …"));
        private readonly Label _profileState = new Label { AutoSize = true, Anchor = AnchorStyles.Left };
        private readonly ProgressBar _progress = new ProgressBar { Dock = DockStyle.Fill, Maximum = 1000 };
        private readonly Label _status = new Label { AutoSize = false, Dock = DockStyle.Fill, AutoEllipsis = true, TextAlign = ContentAlignment.MiddleLeft };
        private readonly Button _cancelButton = MakeButton(L.T("Abbrechen", "Cancel"));

        private readonly Button _detect = MakeButton(L.T("Neu erkennen", "Detect again"));
        private readonly Button _folders = MakeButton(L.T("Ordner …", "Folders …"));
        private readonly Label _found = Caption(L.T("Was soll gesichert werden?", "What should be backed up?"));
        private readonly ToolTip _tips = new ToolTip();
        private readonly LinkLabel _german = LanguageLink("DE", !L.English);
        private readonly LinkLabel _english = LanguageLink("EN", L.English);

        private List<PartScan> _scan;
        private bool _loaded;
        private readonly int _startTab;

        /// <summary>Das Fenster wurde nur geschlossen, um in der anderen Sprache neu zu erscheinen.</summary>
        public bool LanguageChanged { get; private set; }

        /// <summary>Passwort für neue Backups, solange das Fenster offen ist. Gemerkt wird es nur auf Wunsch.</summary>
        private string _password;
        /// <summary>Verschlüsselte Backups, die in dieser Sitzung geöffnet wurden.</summary>
        private readonly Dictionary<string, BackupFile> _unlocked = new Dictionary<string, BackupFile>(StringComparer.OrdinalIgnoreCase);
        private bool _unlocking;

        private CancellationTokenSource _cancel;
        private bool _filling;
        private int _listing;
        private string _checkedFolder;
        private bool _closeAfterRun;
        /// <summary>Orte («Teil/Ort»), in denen beim Start Dateien lagen.</summary>
        private readonly HashSet<string> _seen = new HashSet<string>();

        /// <summary>Abgeschlossen, sobald Programme und Backups erstmals geladen sind.</summary>
        public Task Ready { get; private set; }

        public MainForm(BackupEngine engine, string settingsFile, StartOptions options) : this(engine, settingsFile, options, null) { }

        /// <param name="previous">Das Fenster in der anderen Sprache; Einstellungen, Suchergebnis und Lage gehen über.</param>
        public MainForm(BackupEngine engine, string settingsFile, StartOptions options, MainForm previous)
        {
            _engine = engine;
            _restore = new RestoreEngine(engine);
            _settingsFile = settingsFile;
            _options = options;
            _settings = previous == null ? AppSettings.Load(settingsFile) : previous._settings;
            _engine.Resolver.Custom = _settings.CustomFolders;
            if (options != null && !string.IsNullOrEmpty(options.Folder)) _settings.BackupFolder = options.Folder;
            _password = previous == null ? _settings.Password : previous._password;
            if (previous != null) foreach (var pair in previous._unlocked) _unlocked[pair.Key] = pair.Value;
            BuildLayout();
            _encrypt.Checked = _settings.Encrypt;
            ShowEncryption();
            _folder.Text = _settings.BackupFolder;
            _ids.Text = _settings.LiveryIds ?? "";
            WireEvents();
            SetBusy(false);
            if (previous == null) return;
            _scan = previous._scan;
            _startTab = previous._tabs.SelectedIndex;
            StartPosition = FormStartPosition.Manual;
            Bounds = previous.WindowState == FormWindowState.Normal ? previous.Bounds : previous.RestoreBounds;
            if (previous.WindowState == FormWindowState.Maximized) WindowState = FormWindowState.Maximized;
        }

        // ---------------------------------------------------------------- Aufbau

        private static Button MakeButton(string text)
        {
            return new Button { Text = text, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, Padding = new Padding(10, 3, 10, 3), Margin = new Padding(8, 0, 0, 0) };
        }

        private static ListView MakeList(bool checkBoxes)
        {
            return new ListView
            {
                View = View.Details, FullRowSelect = true, HideSelection = false, MultiSelect = false, CheckBoxes = checkBoxes,
                Dock = DockStyle.Fill, HeaderStyle = ColumnHeaderStyle.Nonclickable, Margin = new Padding(0, 4, 0, 8)
            };
        }

        private static TableLayoutPanel Grid(int columns, params RowStyle[] rows)
        {
            var grid = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = columns, RowCount = rows.Length, Margin = new Padding(0) };
            foreach (RowStyle row in rows) grid.RowStyles.Add(row);
            return grid;
        }

        private static RowStyle Auto() { return new RowStyle(SizeType.AutoSize); }
        private static RowStyle Fill(float share) { return new RowStyle(SizeType.Percent, share); }

        private void BuildLayout()
        {
            SuspendLayout();
            AutoScaleDimensions = new SizeF(96F, 96F);
            AutoScaleMode = AutoScaleMode.Dpi;
            Font = SystemFonts.MessageBoxFont;
            Text = AppInfo.Name + (_options != null ? " (Administrator)" : "");
            ClientSize = new Size(800, 630);
            MinimumSize = new Size(720, 540);
            StartPosition = FormStartPosition.CenterScreen;
            try { Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath); }
            catch (ArgumentException) { } // Start von einer Netzwerkfreigabe: dann eben das Standardsymbol

            TableLayoutPanel root = Grid(1, Auto(), Fill(100), Auto());
            root.Padding = new Padding(16, 14, 16, 10);

            TableLayoutPanel folder = Grid(3, Auto(), Auto());
            folder.AutoSize = true;
            folder.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            folder.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            folder.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            _folder.Anchor = AnchorStyles.Left | AnchorStyles.Right;
            _folder.AccessibleName = L.T("Backup-Ordner", "Backup folder");
            folder.Controls.Add(new Label { Text = L.T("Backup-Ordner:", "Backup folder:"), AutoSize = true, Anchor = AnchorStyles.Left, Margin = new Padding(0, 0, 8, 0) }, 0, 0);
            folder.Controls.Add(_folder, 1, 0);
            folder.Controls.Add(_browse, 2, 0);
            _folderState.Margin = new Padding(3, 4, 0, 8);
            folder.Controls.Add(_folderState, 1, 1);
            folder.SetColumnSpan(_folderState, 2);
            root.Controls.Add(folder, 0, 0);

            _apps.AccessibleName = L.T("Programme sichern", "Programs to back up");
            _apps.Columns.Add(L.T("Programm", "Program"), 340);
            _apps.Columns.Add("Status", 150);
            _apps.Columns.Add("Version", 110);
            _apps.Columns.Add(L.T("Grösse", "Size"), 90, HorizontalAlignment.Right);
            var backupPage = new TabPage(L.T("Sichern", "Backup")) { Padding = new Padding(12), UseVisualStyleBackColor = true };
            TableLayoutPanel backup = Grid(1, Auto(), Fill(100), Auto(), Auto(), Auto());
            backup.Controls.Add(_found, 0, 0);
            backup.Controls.Add(_apps, 0, 1);
            TableLayoutPanel ids = Grid(3, Auto());
            ids.AutoSize = true;
            ids.Margin = new Padding(0, 0, 0, 10);
            ids.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            ids.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            ids.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            _ids.AccessibleName = L.T("Eigene iRacing-ID", "Your iRacing ID");
            ids.Controls.Add(_idsLabel, 0, 0);
            ids.Controls.Add(_ids, 1, 0);
            ids.Controls.Add(_idsState, 2, 0);
            backup.Controls.Add(ids, 0, 2);
            TableLayoutPanel encrypt = Grid(3, Auto());
            encrypt.AutoSize = true;
            encrypt.Margin = new Padding(0, 0, 0, 10);
            encrypt.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            encrypt.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            encrypt.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            encrypt.Controls.Add(_encrypt, 0, 0);
            encrypt.Controls.Add(_encryptState, 1, 0);
            encrypt.Controls.Add(_changePassword, 2, 0);
            backup.Controls.Add(encrypt, 0, 3);
            backup.Controls.Add(Footer(_apps, _backupButton, _detect, _folders, _total), 0, 4);
            backupPage.Controls.Add(backup);

            _backups.AccessibleName = L.T("Vorhandene Backups", "Existing backups");
            _backups.Columns.Add(L.T("Erstellt am", "Created"), 140);
            _backups.Columns.Add(L.T("Programme", "Programs"), 330);
            _backups.Columns.Add("Computer", 120);
            _backups.Columns.Add(L.T("Grösse", "Size"), 90, HorizontalAlignment.Right);
            _contents.AccessibleName = L.T("Programme wiederherstellen", "Programs to restore");
            _contents.Columns.Add(L.T("Programm", "Program"), 300);
            _contents.Columns.Add(L.T("Inhalt", "Contents"), 100);
            _contents.Columns.Add(L.T("Im Backup", "In backup"), 105);
            _contents.Columns.Add(L.T("Installiert", "Installed"), 105);
            _contents.Columns.Add(L.T("Grösse", "Size"), 75, HorizontalAlignment.Right);
            var restorePage = new TabPage(L.T("Wiederherstellen", "Restore")) { Padding = new Padding(12), UseVisualStyleBackColor = true };
            TableLayoutPanel restore = Grid(1, Auto(), Fill(42), Auto(), Fill(58), Auto());
            restore.Controls.Add(Caption(L.T("1. Backup wählen", "1. Choose a backup")), 0, 0);
            restore.Controls.Add(_backups, 0, 1);
            restore.Controls.Add(_step2, 0, 2);
            restore.Controls.Add(_contents, 0, 3);
            restore.Controls.Add(Footer(_contents, _restoreButton, _openFile, _listButton), 0, 4);
            restorePage.Controls.Add(restore);

            _tabs.TabPages.Add(backupPage);
            _tabs.TabPages.Add(restorePage);

            _profiles.AccessibleName = L.T("Profile zum Weitergeben", "Profiles to share");
            _profiles.ShowGroups = true;
            _profiles.Columns.Add(L.T("Profil", "Profile"), 270);
            _profiles.Columns.Add(L.T("Datei", "File"), 240);
            _profiles.Columns.Add(L.T("Geändert", "Modified"), 120);
            _profiles.Columns.Add(L.T("Grösse", "Size"), 80, HorizontalAlignment.Right);
            var profilePage = new TabPage(L.T("Profile weitergeben", "Share profiles")) { Padding = new Padding(12), UseVisualStyleBackColor = true };
            TableLayoutPanel profiles = Grid(1, Auto(), Auto(), Fill(100), Auto());
            profiles.Controls.Add(Caption(L.T("Welche Profile möchtest du weitergeben?", "Which profiles do you want to share?")), 0, 0);
            profiles.Controls.Add(new Label
            {
                Text = L.T("Profile von Lenkradbasis und Pedalen, z. B. Simucube und Fanatec. Sie werden unverändert in einen Ordner deiner Wahl kopiert.",
                    "Wheelbase and pedal profiles, e.g. Simucube and Fanatec. They are copied unchanged to a folder of your choice."),
                AutoSize = true, Margin = new Padding(0, 2, 0, 2)
            }, 0, 1);
            profiles.Controls.Add(_profiles, 0, 2);
            profiles.Controls.Add(Footer(_profiles, _exportButton, _profileFolders, _profileState), 0, 3);
            profilePage.Controls.Add(profiles);
            _tabs.TabPages.Add(profilePage);
            root.Controls.Add(_tabs, 0, 1);

            TableLayoutPanel status = Grid(6, new RowStyle(SizeType.Absolute, 34));
            status.Height = 40;
            status.Margin = new Padding(0, 8, 0, 0);
            status.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            status.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 180));
            status.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            _progress.Margin = new Padding(8, 8, 0, 8);
            status.Controls.Add(_status, 0, 0);
            status.Controls.Add(_progress, 1, 0);
            status.Controls.Add(_cancelButton, 2, 0);
            status.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            status.Controls.Add(_reportLink, 3, 0);
            _reportLink.Margin = new Padding(8, 0, 14, 0);
            status.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            status.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            status.Controls.Add(_german, 4, 0);
            status.Controls.Add(_english, 5, 0);
            _tips.SetToolTip(_detect, L.T("Sucht alle bekannten Programme neu und wählt die gefundenen aus.", "Searches for all known programs again and selects the ones found."));
            _tips.SetToolTip(_folders, L.T("Für Programme, die an einem anderen Ort liegen.", "For programs stored in a different place."));
            _tips.SetToolTip(_ids, L.T("Wird wenn möglich automatisch erkannt. Mehrere IDs, z. B. die Team-ID, mit Komma trennen. * sichert alle Liveries.",
                "Detected automatically where possible. Separate several IDs, e.g. your team ID, with commas. * backs up all liveries."));
            root.Controls.Add(status, 0, 2);

            Controls.Add(root);
            ResumeLayout(true);
            // Spaltenbreiten skaliert WinForms nicht selbst mit.
            float scale = CurrentAutoScaleDimensions.Width / 96F;
            foreach (ListView list in new[] { _apps, _backups, _contents, _profiles })
                foreach (ColumnHeader column in list.Columns) column.Width = (int)(column.Width * scale);
        }

        private static LinkLabel LanguageLink(string text, bool active)
        {
            var link = new LinkLabel { Text = text, AutoSize = true, Anchor = AnchorStyles.Right, Margin = new Padding(3, 0, 3, 0), AccessibleName = text == "DE" ? "Deutsch" : "English" };
            if (active)
            {
                link.LinkArea = new LinkArea(0, 0); // aktive Sprache: reiner Text
                link.Font = new Font(SystemFonts.MessageBoxFont, FontStyle.Bold);
                link.TabStop = false;
            }
            return link;
        }

        private static Label Caption(string text)
        {
            return new Label { Text = text, AutoSize = true, Font = new Font(SystemFonts.MessageBoxFont, FontStyle.Bold), Margin = new Padding(0, 0, 0, 2) };
        }

        private static TableLayoutPanel Footer(ListView list, Button action, params Control[] middle)
        {
            int columns = middle.Length + 4;
            TableLayoutPanel footer = Grid(columns, Auto());
            footer.AutoSize = true;
            for (int i = 0; i < columns; i++) footer.ColumnStyles.Add(i == columns - 2 ? new ColumnStyle(SizeType.Percent, 100) : new ColumnStyle(SizeType.AutoSize));
            Button all = MakeButton(L.T("Alle", "All")), none = MakeButton(L.T("Keine", "None"));
            all.Margin = new Padding(0);
            all.Click += (s, e) => { foreach (ListViewItem item in list.Items) item.Checked = true; };
            none.Click += (s, e) => { foreach (ListViewItem item in list.Items) item.Checked = false; };
            footer.Controls.Add(all, 0, 0);
            footer.Controls.Add(none, 1, 0);
            for (int i = 0; i < middle.Length; i++)
            {
                middle[i].Margin = new Padding(8, 0, 0, 0);
                footer.Controls.Add(middle[i], i + 2, 0);
            }
            footer.Controls.Add(action, columns - 1, 0);
            return footer;
        }

        private void WireEvents()
        {
            Load += async (s, e) => { Ready = LoadAll(); await Ready; };
            FormClosing += OnClosing;
            _browse.Click += async (s, e) =>
            {
                string chosen = FolderPicker.Show(this, L.T("Backup-Ordner wählen", "Choose backup folder"), _folder.Text);
                if (chosen == null) return;
                _folder.Text = chosen;
                await ApplyFolder();
            };
            _folder.Leave += async (s, e) => await ApplyFolder();
            _folder.KeyDown += async (s, e) =>
            {
                if (e.KeyCode != Keys.Enter) return;
                e.SuppressKeyPress = true;
                await ApplyFolder();
            };
            _apps.ItemCheck += BlockDisabled;
            _contents.ItemCheck += BlockDisabled;
            _apps.ItemChecked += (s, e) =>
            {
                Remember(_settings.BackupSelection, e.Item);
                UpdateTotal();
                if (!_filling && ((Row)e.Item.Tag).PartId == Catalog.LiveriesId) ShowLiveryState();
            };
            _ids.TextChanged += (s, e) => { _settings.LiveryIds = _ids.Text; _idsDelay.Stop(); _idsDelay.Start(); };
            _idsDelay.Tick += async (s, e) => { _idsDelay.Stop(); await CountLiveries(); };
            _reportLink.LinkClicked += async (s, e) => await RunReport();
            _detect.Click += async (s, e) => await DetectAgain();
            _folders.Click += async (s, e) => await ChooseFolders();
            _german.LinkClicked += (s, e) => SwitchLanguage("de");
            _english.LinkClicked += (s, e) => SwitchLanguage("en");
            _contents.ItemChecked += (s, e) => { Remember(_settings.RestoreSelection, e.Item); UpdateButtons(); };
            _backups.SelectedIndexChanged += async (s, e) => { ShowContents(); await Unlock(SelectedBackup, false); };
            _backups.DoubleClick += async (s, e) => await Unlock(SelectedBackup, true);
            _listButton.Click += async (s, e) => await ShowSoftwareList();
            _encrypt.Click += (s, e) => ToggleEncryption();
            _changePassword.LinkClicked += (s, e) => AskNewPassword();
            _tabs.SelectedIndexChanged += async (s, e) => { if (_tabs.SelectedIndex == ProfileTab) await ShowProfiles(); };
            _profiles.ItemChecked += (s, e) => UpdateButtons();
            _profileFolders.Click += async (s, e) => await ChooseFolders();
            _exportButton.Click += async (s, e) => await ExportProfiles();
            _backupButton.Click += async (s, e) => await RunBackup();
            _restoreButton.Click += async (s, e) => { if (IsLocked(SelectedBackup)) await Unlock(SelectedBackup, true); else await RunRestore(); };
            _openFile.Click += async (s, e) => await OpenOtherFile();
            _cancelButton.Click += (s, e) => { if (_cancel != null) { _cancel.Cancel(); _cancelButton.Enabled = false; } };
        }

        // ---------------------------------------------------------------- Laden

        private async Task LoadAll()
        {
            _tabs.SelectedIndex = _startTab;
            if (_scan == null) await Scan();
            ShowApps();
            await CountLiveries();
            await ApplyFolder();
            if (_options != null)
            {
                _tabs.SelectedIndex = 1;
                BackupFile file = await Task.Run(() => ReadBackup(_options.Zip));
                SelectBackup(file);
                await Unlock(file, true);
                foreach (ListViewItem item in _contents.Items) item.Checked = _options.Parts.Contains(((Row)item.Tag).PartId);
            }
            _loaded = true;
            ShowIdle();
            SetBusy(_cancel != null);
            if (_settings.LoadFailed)
                Tell(L.T("Die gespeicherten Einstellungen sind beschädigt. Bitte den Backup-Ordner und die Auswahl neu festlegen.", "The saved settings are damaged. Please set the backup folder and the selection again."), MessageBoxIcon.Warning);
        }

        private void ShowIdle()
        {
            _status.Text = AppInfo.Name + " " + AppInfo.Version + " " + AppInfo.Stage + "  ·  " + L.T("Speicherorte Stand ", "Locations as of ") + Catalog.Date;
        }

        /// <summary>Läuft im Hintergrund, das Fenster ist dabei schon sichtbar.</summary>
        private async Task Scan()
        {
            _status.Text = L.T("Installierte Programme werden gesucht …", "Looking for installed programs …");
            List<PartScan> scan = await Task.Run(() => Detector.Scan(_engine, CancellationToken.None));
            string id = await Task.Run(() => OwnerId.Detect(_engine.Resolver));
            _scan = scan;
            if (_ids.Text.Trim().Length == 0 && id != null) _ids.Text = id;
        }

        private void ShowApps()
        {
            _seen.Clear();
            foreach (string location in _scan.SelectMany(p => p.Locations)) _seen.Add(location);
            var rows = new List<Row>();
            foreach (PartScan part in _scan)
            {
                bool main = part.Part == part.App.MainPart;
                if (!main && part.Files == 0 && !_engine.Exists(part.Part)) continue;
                rows.Add(new Row
                {
                    PartId = part.Part.Id, Text = main ? part.App.Name + " – " + part.Part.Title : "        + " + part.Part.Title,
                    Status = part.Files == 0 ? !part.App.NoBackupNeeded && part.Part.Locations.All(l => _engine.Resolver.IsUnset(l.Template)) ? L.T("Ordner unbekannt", "folder unknown") : L.T("keine Sicherung nötig", "no backup needed") : !main ? ""
                        : part.App.NoBackupNeeded ? L.T("keine Sicherung nötig", "no backup needed") : L.T("gefunden", "found") + (part.App.Verified ? "" : L.T(", ungeprüft", ", unverified")),
                    Version = main ? part.Version : "", Size = part.Size, Enabled = part.Files > 0
                });
            }
            FillRows(_apps, rows, _settings.BackupSelection, id => Catalog.FindPart(_engine.Apps, id).DefaultOn);
            _found.Text = L.T("Was soll gesichert werden?", "What should be backed up?") + "  –  "
                + L.T("{0} von {1} bekannten Programmen gefunden", "{0} of {1} known programs found", _scan.Select(p => p.App).Distinct().Count(), _engine.Apps.Length);
            UpdateTotal();
        }

        private async Task DetectAgain()
        {
            await Run(async () =>
            {
                InstalledApps.Refresh();
                _engine.Resolver.Refresh();
                await Scan();
                _settings.BackupSelection.Clear(); // zurück zur Vorgabe: alles Gefundene angekreuzt
                ShowApps();
                await CountLiveries();
            });
        }

        private async Task ChooseFolders()
        {
            string part = _apps.SelectedItems.Count == 0 ? null : ((Row)_apps.SelectedItems[0].Tag).PartId;
            AppDefinition app = part == null ? null : Catalog.FindAppOfPart(_engine.Apps, part);
            if (_tabs.SelectedIndex == ProfileTab)
                app = _profiles.SelectedItems.Count > 0 ? ((ProfileFile)_profiles.SelectedItems[0].Tag).App : _engine.Apps.First(a => a.Profiles != null);
            using (var dialog = new FoldersDialog(_engine, app == null ? null : app.Id))
            {
                dialog.ShowDialog(this);
                if (!dialog.Changed) return;
            }
            await Run(async () =>
            {
                await Scan();
                ShowApps();
                await CountLiveries();
                await ShowProfiles();
                _checkedFolder = null; // Der Backup-Ordner darf in keinem der neuen Ordner liegen.
                await ApplyFolder();
            });
        }

        private void SwitchLanguage(string language)
        {
            if (_cancel != null || !_loaded || (language == "en") == L.English) return;
            _settings.Language = language;
            L.Use(language);
            LanguageChanged = true;
            Close();
        }

        private void FillRows(ListView list, IEnumerable<Row> rows, Dictionary<string, bool> selection, Func<string, bool> fallback)
        {
            _filling = true;
            list.BeginUpdate();
            list.Items.Clear();
            foreach (Row row in rows)
            {
                string size = row.Enabled ? Format.Size(row.Size) : "–";
                var item = new ListViewItem(row.Now == null ? new[] { row.Text, row.Status, row.Version, size }
                    : new[] { row.Text, row.Status, row.Version, row.Now, size }) { Tag = row };
                if (!row.Enabled) item.ForeColor = SystemColors.GrayText;
                list.Items.Add(item);
                item.Checked = row.Enabled && AppSettings.IsSelected(selection, row.PartId, fallback(row.PartId));
            }
            list.EndUpdate();
            _filling = false;
        }

        private static void BlockDisabled(object sender, ItemCheckEventArgs e)
        {
            var row = (Row)((ListView)sender).Items[e.Index].Tag;
            if (row != null && !row.Enabled) e.NewValue = CheckState.Unchecked;
        }

        private void Remember(Dictionary<string, bool> selection, ListViewItem item)
        {
            var row = (Row)item.Tag;
            if (!_filling && row.Enabled) selection[row.PartId] = item.Checked;
        }

        private static List<Row> Checked(ListView list)
        {
            return list.CheckedItems.Cast<ListViewItem>().Select(i => (Row)i.Tag).ToList();
        }

        private void UpdateTotal()
        {
            if (_filling) return;
            _total.Text = L.T("Ausgewählt: ", "Selected: ") + Format.Size(Checked(_apps).Sum(r => r.Size));
            UpdateButtons();
        }

        private void UpdateButtons()
        {
            if (_filling) return;
            bool idle = _cancel == null;
            _backupButton.Enabled = idle && _apps.CheckedItems.Count > 0;
            BackupFile file = SelectedBackup;
            bool locked = IsLocked(file);
            _restoreButton.Text = locked ? L.T("Entsperren …", "Unlock …") : L.T("Ausgewählte wiederherstellen", "Restore selected");
            _restoreButton.Enabled = idle && !_unlocking && (locked || _contents.CheckedItems.Count > 0);
            _listButton.Enabled = idle && file != null && file.Manifest != null;
            _step2.Text = _unlocking ? L.T("Backup wird entsperrt …", "Unlocking backup …")
                : locked ? L.T("Dieses Backup ist verschlüsselt. Bitte entsperren.", "This backup is encrypted. Please unlock it.")
                : L.T("2. Programme wählen, die wiederhergestellt werden sollen", "2. Choose the programs to restore");
            _exportButton.Enabled = idle && _profiles.CheckedItems.Count > 0;
        }

        // ---------------------------------------------------------------- Liveries

        private LiveryStats _liveries;

        private ListViewItem LiveryItem
        {
            get { return _apps.Items.Cast<ListViewItem>().FirstOrDefault(i => ((Row)i.Tag).PartId == Catalog.LiveriesId); }
        }

        private async Task CountLiveries()
        {
            string text = _ids.Text;
            string[] ids;
            bool valid = LiveryFilter.TryParseIds(text, out ids);
            LiveryStats stats = valid ? await Task.Run(() => _engine.InspectLiveries(ids)) : null;
            if (text != _ids.Text) return; // inzwischen weitergetippt
            _liveries = stats;
            ListViewItem item = LiveryItem;
            if (item != null && stats != null && ((Row)item.Tag).Enabled)
            {
                ((Row)item.Tag).Size = stats.Size;
                item.SubItems[3].Text = Format.Size(stats.Size);
            }
            UpdateTotal();
            ShowLiveryState();
        }

        /// <summary>Das ID-Feld ist nur aktiv, wenn Liveries angekreuzt sind.</summary>
        private void ShowLiveryState()
        {
            ListViewItem item = LiveryItem;
            bool active = item != null && item.Checked;
            _ids.Enabled = _idsLabel.Enabled = active;
            bool wrong = false;
            string text;
            if (!active) text = L.T("Aktiv, sobald Liveries angekreuzt sind.", "Active once liveries are ticked.");
            else if (_ids.Text.Trim().Length == 0) { text = L.T("Bitte ID eingeben, oder * für alle Liveries.", "Please enter your ID, or * for all liveries."); wrong = true; }
            else if (_liveries == null) { text = L.T("Nur Zahlen, mehrere mit Komma trennen.", "Numbers only, separate several with commas."); wrong = true; }
            else if (_liveries.MissingIds.Length > 0)
            {
                text = L.T("Keine Datei mit ID {0} gefunden.", "No file with ID {0} found.", string.Join(", ", _liveries.MissingIds));
                wrong = true;
            }
            else if (_ids.Text.Trim() == LiveryFilter.Everyone) text = L.T("Alle Liveries, auch von anderen Fahrern.", "All liveries, including other drivers'.");
            else text = L.T("{0} eigene, {1} fremde ausgelassen", "{0} own, {1} of others skipped", _liveries.Own, _liveries.Foreign)
                + (_liveries.ForeignTeams == 0 ? "" : L.T(" ({0} von Teams)", " ({0} of teams)", _liveries.ForeignTeams));
            _idsState.Text = text;
            _idsState.ForeColor = wrong ? Color.Firebrick : SystemColors.GrayText;
        }

        // ---------------------------------------------------------------- Backup-Ordner

        private async Task ApplyFolder()
        {
            string folder = _folder.Text.Trim().Trim('"');
            if (folder == _checkedFolder) return;
            _checkedFolder = folder;
            _folder.Text = folder;
            _folderState.ForeColor = SystemColors.GrayText;
            _folderState.Text = L.T("Ordner wird geprüft …", "Checking folder …");
            TargetCheck check = await Task.Run(() => _engine.CheckTarget(folder));
            if (folder != _checkedFolder) return; // inzwischen wieder geändert
            ShowFolderState(check);
            if (check.State != TargetState.Invalid)
            {
                _settings.BackupFolder = folder;
                SaveSettings();
            }
            await ListBackups();
        }

        private void ShowFolderState(TargetCheck check)
        {
            _folderState.ForeColor = check.State == TargetState.Invalid ? Color.Firebrick : SystemColors.GrayText;
            _folderState.Text = check.State == TargetState.Ok ? L.T("Ordner ist bereit.", "Folder is ready.")
                : check.State == TargetState.Missing ? L.T("Der Ordner wird beim ersten Backup angelegt.", "The folder will be created with the first backup.") : check.Message;
        }

        /// <summary>Prüft den Ordner unmittelbar vor dem Schreiben noch einmal, z. B. weil ein USB-Laufwerk abgezogen wurde.</summary>
        private async Task<string> RequireFolder()
        {
            string folder = _folder.Text.Trim().Trim('"');
            TargetCheck check = await Task.Run(() => _engine.CheckTarget(folder));
            ShowFolderState(check);
            if (check.State == TargetState.Invalid)
            {
                Tell(check.Message, MessageBoxIcon.Warning);
                return null;
            }
            if (check.State == TargetState.Missing)
            {
                if (Ask(L.T("Der Backup-Ordner existiert noch nicht:\r\n{0}", "The backup folder does not exist yet:\r\n{0}", folder),
                    L.T("Ordner anlegen", "Create folder"), L.T("Abbrechen", "Cancel")) != 0) return null;
                await Task.Run(() => Directory.CreateDirectory(folder));
                ShowFolderState(new TargetCheck { State = TargetState.Ok });
            }
            return folder;
        }

        private async Task ListBackups()
        {
            if (_cancel != null) return; // Anzeige während eines Vorgangs nicht austauschen; Run aktualisiert danach
            int run = ++_listing;
            string folder = _checkedFolder;
            List<BackupFile> files = await Task.Run(() => FindBackups(folder));
            if (run != _listing || _cancel != null) return;
            string selected = SelectedBackup == null ? null : SelectedBackup.Path;
            _backups.BeginUpdate();
            _backups.Items.Clear();
            foreach (BackupFile file in files.Select(Known)) _backups.Items.Add(MakeBackupItem(file));
            _backups.EndUpdate();
            // Bisherige Wahl behalten. Sonst das neuste normale Backup, nie von selbst eine Sicherheitskopie:
            // Die würde eine eben gemachte Wiederherstellung rückgängig machen.
            ListViewItem choice = _backups.Items.Cast<ListViewItem>().FirstOrDefault(i => ((BackupFile)i.Tag).Path == selected)
                ?? _backups.Items.Cast<ListViewItem>().FirstOrDefault(i => !IsSafety((BackupFile)i.Tag) && ((BackupFile)i.Tag).Error == null);
            if (choice != null) { choice.Selected = true; choice.EnsureVisible(); }
            ShowContents();
        }

        private static List<BackupFile> FindBackups(string folder)
        {
            try
            {
                return new[] { BackupEngine.FilePrefix + "*.zip", BackupEngine.FilePrefix + "*" + Vault.Extension, BackupEngine.OldFilePrefix + "*.zip" }
                    .SelectMany(p => Directory.GetFiles(folder, p)).OrderByDescending(TimeInName, StringComparer.OrdinalIgnoreCase).Select(ReadBackup).ToList();
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
            catch (ArgumentException) { }
            catch (NotSupportedException) { }
            return new List<BackupFile>(); // Ursache steht bereits unter dem Pfadfeld
        }

        /// <summary>«2026-12-24_17-46-23…» aus dem Dateinamen, unabhängig von altem oder neuem Dateianfang.</summary>
        private static string TimeInName(string path)
        {
            string name = Path.GetFileNameWithoutExtension(path);
            return name.Substring(name.IndexOf('_') + 1);
        }

        private static bool IsSafety(BackupFile file)
        {
            return file.Manifest != null ? file.Manifest.IsSafetyBackup : Path.GetFileName(file.Path).IndexOf(BackupEngine.SafetySuffix, StringComparison.OrdinalIgnoreCase) >= 0;
        }

        private static bool IsLocked(BackupFile file) { return file != null && file.Locked; }

        /// <summary>Bereits entsperrte Backups bleiben es, solange sich die Datei nicht ändert.</summary>
        private BackupFile Known(BackupFile file)
        {
            BackupFile known;
            return file.Locked && _unlocked.TryGetValue(file.Path, out known) && known.Size == file.Size && known.ModifiedUtc == file.ModifiedUtc ? known : file;
        }

        private static BackupFile ReadBackup(string path) { return ReadBackup(path, null); }

        /// <param name="password">null: verschlüsselte Backups gelten als gesperrt.</param>
        private static BackupFile ReadBackup(string path, string password)
        {
            var file = new BackupFile { Path = path };
            try
            {
                var info = new FileInfo(path);
                file.Size = info.Length;
                file.ModifiedUtc = info.LastWriteTimeUtc;
                using (BackupArchive archive = BackupArchive.Open(path, password)) file.Manifest = archive.Manifest;
                file.Password = password;
            }
            catch (PasswordException) { file.Locked = true; }
            catch (UserException ex) { file.Error = ex.Message; }
            catch (IOException ex) { file.Error = ex.Message; }
            catch (UnauthorizedAccessException ex) { file.Error = ex.Message; }
            catch (InvalidDataException ex) { file.Error = ex.Message; }
            return file;
        }

        private static ListViewItem MakeBackupItem(BackupFile file)
        {
            if (file.Locked)
            {
                DateTime time;
                string stamp = TimeInName(file.Path);
                bool known = DateTime.TryParseExact(stamp.Substring(0, Math.Min(19, stamp.Length)), "yyyy-MM-dd_HH-mm-ss", CultureInfo.InvariantCulture, DateTimeStyles.None, out time);
                return new ListViewItem(new[] { known ? time.ToString(L.T("dd.MM.yyyy HH:mm", "yyyy-MM-dd HH:mm")) : Path.GetFileName(file.Path),
                    L.T("Verschlüsselt", "Encrypted") + (IsSafety(file) ? L.T("  (vor Wiederherstellung)", "  (before restore)") : ""), "", Format.Size(file.Size) }) { Tag = file };
            }
            if (file.Manifest == null)
                return new ListViewItem(new[] { L.T("nicht lesbar", "not readable"), Path.GetFileName(file.Path) + ": " + file.Error, "", "" }) { Tag = file, ForeColor = Color.Firebrick };
            DateTime created;
            string date = DateTime.TryParse(file.Manifest.CreatedUtc, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out created)
                ? created.ToLocalTime().ToString(L.T("dd.MM.yyyy HH:mm", "yyyy-MM-dd HH:mm")) : L.T("unbekannt", "unknown");
            string apps = (file.Password == null ? "" : L.T("[verschlüsselt] ", "[encrypted] ")) + string.Join(", ", file.Manifest.Apps.Select(a => a.Name)) + (file.Manifest.IsSafetyBackup ? L.T("  (vor Wiederherstellung)", "  (before restore)") : "");
            return new ListViewItem(new[] { date, apps, file.Manifest.Computer ?? "", Format.Size(file.Size) }) { Tag = file };
        }

        private BackupFile SelectedBackup
        {
            get { return _backups.SelectedItems.Count == 0 ? null : (BackupFile)_backups.SelectedItems[0].Tag; }
        }

        private void SelectBackup(BackupFile file)
        {
            ListViewItem item = _backups.Items.Cast<ListViewItem>()
                .FirstOrDefault(i => string.Equals(((BackupFile)i.Tag).Path, file.Path, StringComparison.OrdinalIgnoreCase));
            if (item == null) item = _backups.Items.Insert(0, MakeBackupItem(file));
            item.Selected = true;
            item.EnsureVisible();
        }

        private void ShowContents()
        {
            BackupFile file = SelectedBackup;
            var rows = new List<Row>();
            if (file != null && file.Manifest != null)
                foreach (var group in file.Manifest.Files.GroupBy(f => f.Part))
                {
                    AppDefinition app = Catalog.FindAppOfPart(_engine.Apps, group.Key);
                    BackupPart part = app == null ? null : Catalog.FindPart(_engine.Apps, group.Key);
                    bool main = app != null && part == app.MainPart;
                    ManifestApp saved = app == null ? null : file.Manifest.Apps.FirstOrDefault(a => a.Id == app.Id);
                    int count = group.Count();
                    rows.Add(new Row
                    {
                        PartId = group.Key, Text = app == null ? group.Key : app.Name + " – " + part.Title,
                        Status = app == null ? L.T("neuere EXE nötig", "newer EXE needed") : L.T(count == 1 ? "{0} Datei" : "{0} Dateien", count == 1 ? "{0} file" : "{0} files", count),
                        Version = saved == null || !main || InstalledApps.IsPlaceholder(saved.Version) ? "" : saved.Version, Now = app == null || !main ? "" : InstalledVersion(app) ?? L.T("nicht installiert", "not installed"),
                        Size = group.Sum(f => f.Size), Enabled = app != null
                    });
                }
            FillRows(_contents, rows, _settings.RestoreSelection, id => true);
            UpdateButtons();
        }

        /// <returns>"" = installiert, Version unbekannt; null = nicht installiert.</returns>
        private string InstalledVersion(AppDefinition app)
        {
            string version = InstalledApps.VersionOf(app, _engine.Resolver);
            bool installed = version.Length > 0 || InstalledApps.IsInstalled(app, _engine.Resolver)
                || (_scan != null && _scan.Any(p => p.App == app && p.Installed));
            return installed ? version : null;
        }

        private async Task OpenOtherFile()
        {
            using (var dialog = new OpenFileDialog { Title = L.T("Backup öffnen", "Open backup"), Filter = "iRbackup (*" + Vault.Extension + "; *.zip)|*" + Vault.Extension + ";*.zip" })
            {
                if (dialog.ShowDialog(this) != DialogResult.OK) return;
                string path = dialog.FileName;
                BackupFile file = await Task.Run(() => ReadBackup(path));
                if (file.Error != null) { Tell(file.Error, MessageBoxIcon.Warning); return; }
                SelectBackup(Known(file));
                await Unlock(SelectedBackup, true);
            }
        }

        // ---------------------------------------------------------------- Verschlüsselung

        private void ShowEncryption()
        {
            _changePassword.Visible = _encrypt.Checked;
            _encryptState.Text = !_encrypt.Checked ? "" : _password == null ? L.T("Das Passwort wird beim Sichern abgefragt.", "You will be asked for the password when backing up.")
                : _settings.ProtectedPassword != null ? L.T("Passwort ist auf diesem PC gemerkt.", "The password is remembered on this PC.")
                : L.T("Passwort gilt, bis das Tool geschlossen wird.", "The password applies until the tool is closed.");
        }

        private void ToggleEncryption()
        {
            if (_encrypt.Checked && _password == null && !AskNewPassword()) _encrypt.Checked = false;
            _settings.Encrypt = _encrypt.Checked;
            SaveSettings();
            ShowEncryption();
        }

        /// <returns>false bei Abbruch; das bisherige Passwort gilt dann weiter.</returns>
        private bool AskNewPassword()
        {
            using (var dialog = new PasswordDialog(true, L.T("Neue Backups werden mit diesem Passwort verschlüsselt. Bereits vorhandene behalten ihr bisheriges.\r\n\r\n"
                + "Achtung: Ohne das Passwort lässt sich ein Backup nicht mehr öffnen. Niemand kann es wiederherstellen.",
                "New backups are encrypted with this password. Existing ones keep their previous password.\r\n\r\n"
                + "Attention: without the password a backup can no longer be opened. Nobody can recover it."), null, _settings.ProtectedPassword != null))
            {
                if (dialog.ShowDialog(this) != DialogResult.OK) return false;
                _password = dialog.Password;
                _settings.Password = dialog.Remember ? _password : null;
            }
            SaveSettings();
            ShowEncryption();
            return true;
        }

        /// <summary>Probiert die bekannten Passwörter und fragt auf Wunsch nach.</summary>
        private async Task Unlock(BackupFile file, bool ask)
        {
            if (!IsLocked(file) || _unlocking || (_cancel != null && _loaded)) return;
            _unlocking = true;
            UpdateButtons();
            BackupFile open = null;
            try
            {
                foreach (string password in new[] { _password }.Concat(_unlocked.Values.Select(f => f.Password)).Where(p => p != null).Distinct().ToList())
                {
                    open = await Task.Run(() => ReadBackup(file.Path, password));
                    if (!open.Locked) break;
                }
                string error = null;
                while (ask && (open == null || open.Locked))
                {
                    string password;
                    using (var dialog = new PasswordDialog(false, L.T("Mit welchem Passwort wurde dieses Backup verschlüsselt?", "Which password was this backup encrypted with?")
                        + "\r\n" + Path.GetFileName(file.Path), error, false))
                    {
                        if (dialog.ShowDialog(this) != DialogResult.OK) break;
                        password = dialog.Password;
                    }
                    open = await Task.Run(() => ReadBackup(file.Path, password));
                    error = L.T("Das Passwort ist falsch.", "The password is wrong.");
                }
            }
            finally { _unlocking = false; }
            if (open != null && !open.Locked)
            {
                if (open.Manifest != null) _unlocked[file.Path] = open;
                ListViewItem item = _backups.Items.Cast<ListViewItem>().FirstOrDefault(i => i.Tag == file);
                if (item != null)
                {
                    ListViewItem fresh = MakeBackupItem(open);
                    for (int i = 0; i < fresh.SubItems.Count; i++) item.SubItems[i].Text = fresh.SubItems[i].Text;
                    item.ForeColor = fresh.ForeColor;
                    item.Tag = open;
                }
                ShowContents();
            }
            UpdateButtons();
            // Inzwischen kann ein anderes verschlüsseltes Backup gewählt sein.
            BackupFile selected = SelectedBackup;
            if (IsLocked(selected) && selected != file) await Unlock(selected, false);
        }

        private async Task ShowSoftwareList()
        {
            BackupFile file = SelectedBackup;
            if (file == null || file.Manifest == null) return;
            await Run(async () =>
            {
                string text = await Task.Run(() =>
                {
                    if (file.Password != null)
                        using (BackupArchive archive = BackupArchive.Open(file.Path, file.Password)) return archive.ReadSoftwareList();
                    string folder = Path.GetDirectoryName(file.Path), name = Path.GetFileNameWithoutExtension(file.Path);
                    return new[] { "_Programme.txt", "_Programs.txt" }.Select(e => Path.Combine(folder, name + e)).Where(File.Exists).Select(File.ReadAllText).FirstOrDefault();
                });
                if (text == null) Tell(L.T("Zu diesem Backup gibt es keine Programmliste.", "There is no program list for this backup."), MessageBoxIcon.Information);
                else using (var dialog = new ReportDialog(L.T("Programmliste", "Program list"), L.T("Installierte Programme zum Zeitpunkt des Backups:", "Programs installed at the time of the backup:"), text)) dialog.ShowDialog(this);
            });
        }

        // ---------------------------------------------------------------- Profile weitergeben

        private const int ProfileTab = 2;

        private async Task ShowProfiles()
        {
            List<ProfileFile> found = await Task.Run(() => ProfileExport.List(_engine.Apps, _engine.Resolver, CancellationToken.None));
            var ticked = new HashSet<string>(_profiles.CheckedItems.Cast<ListViewItem>().Select(i => ((ProfileFile)i.Tag).File.Source), StringComparer.OrdinalIgnoreCase);
            _filling = true;
            _profiles.BeginUpdate();
            _profiles.Items.Clear();
            _profiles.Groups.Clear();
            foreach (var app in found.GroupBy(p => p.App))
            {
                var group = new ListViewGroup(app.Key.Name + "  (" + app.Count() + ")");
                _profiles.Groups.Add(group);
                foreach (ProfileFile p in app)
                    _profiles.Items.Add(new ListViewItem(new[] { p.Name, p.File.Relative, p.File.ModifiedUtc.ToLocalTime().ToString(L.T("dd.MM.yyyy HH:mm", "yyyy-MM-dd HH:mm")), Format.Size(p.File.Size) }, group)
                        { Tag = p, Checked = ticked.Contains(p.File.Source) });
            }
            _profiles.EndUpdate();
            _filling = false;
            _profileState.Text = found.Count == 0 ? L.T("Keine Profile gefunden.", "No profiles found.") : L.T("{0} Profile gefunden", "{0} profiles found", found.Count);
            UpdateButtons();
        }

        private async Task ExportProfiles()
        {
            List<ProfileFile> chosen = _profiles.CheckedItems.Cast<ListViewItem>().Select(i => (ProfileFile)i.Tag).ToList();
            string folder = FolderPicker.Show(this, L.T("Ordner für die Profile wählen", "Choose a folder for the profiles"), Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory));
            if (folder != null) await ExportProfilesTo(folder, chosen);
        }

        private async Task ExportProfilesTo(string folder, List<ProfileFile> chosen)
        {
            await Run(async () =>
            {
                _status.Text = L.T("Profile werden kopiert …", "Copying profiles …");
                ExportResult result = await Task.Run(() => ProfileExport.Export(chosen, folder, _cancel.Token));
                string summary = L.T(result.FileCount == 1 ? "{0} Profil exportiert nach:" : "{0} Profile exportiert nach:", result.FileCount == 1 ? "{0} profile exported to:" : "{0} profiles exported to:", result.FileCount) + "\r\n" + folder;
                if (result.Problems.Count > 0) Report(L.T("Export unvollständig", "Export incomplete"), summary, result.Problems);
                else if (Ask(summary, L.T("Ordner öffnen", "Open folder"), L.T("Schliessen", "Close")) == 0) System.Diagnostics.Process.Start(folder);
            });
        }

        // ---------------------------------------------------------------- Sichern und Wiederherstellen

        private async Task RunBackup()
        {
            List<string> parts = Checked(_apps).Select(r => r.PartId).ToList();
            string[] ids;
            bool validIds = LiveryFilter.TryParseIds(_ids.Text, out ids);
            await Run(async () =>
            {
                if (!validIds && parts.Contains(Catalog.LiveriesId))
                    throw new UserException(_ids.Text.Trim().Length == 0
                        ? L.T("Bitte die eigene iRacing-ID eintragen, damit nur deine Liveries gesichert werden. Sie steht in iRacing im Profil.\r\n\r\nMit * werden alle Liveries gesichert.",
                            "Please enter your iRacing ID so that only your own liveries are backed up. You find it in your iRacing profile.\r\n\r\nUse * to back up all liveries.")
                        : L.T("Die iRacing-ID darf nur aus Zahlen bestehen. Mehrere IDs, z. B. die eigene und die Team-ID, mit Komma trennen.",
                            "The iRacing ID must consist of digits only. Separate several IDs, e.g. your own and the team ID, with commas."));
                _engine.LiveryIds = ids;
                string folder = await RequireFolder();
                if (folder == null) return;
                if (_encrypt.Checked && _password == null && !AskNewPassword()) return;
                _engine.Password = _encrypt.Checked ? _password : null;
                List<string> running = await AppsStillRunning(parts, true);
                if (running == null) return;
                List<Problem> notes = running.Select(n => new Problem(n, L.T("Lief während der Sicherung. Zuletzt geänderte Einstellungen können fehlen.", "Was running during the backup. Recently changed settings may be missing."))).ToList();
                BackupResult result = await Task.Run(() =>
                {
                    _engine.SoftwareList = _engine.Password == null ? null
                        : SoftwareList.Build(_engine, parts, InstalledApps.All(), _scan, L.T("diesem verschlüsselten Backup", "this encrypted backup"), true);
                    return _engine.Create(parts, folder, _seen, notes, new UiProgress(this), _cancel.Token);
                });
                string list = await Task.Run(() => WriteSoftwareList(parts, result));
                string summary = L.T("{0} Dateien gesichert und geprüft ({1}).", "{0} files backed up and verified ({1}).", result.FileCount, Format.Size(result.ZipSize))
                    + "\r\n" + result.ZipPath
                    + (_engine.Password == null ? "" : "\r\n\r\n" + L.T("Das Backup ist verschlüsselt. Bitte das Passwort sicher aufbewahren.", "The backup is encrypted. Please keep the password in a safe place."))
                    + (list == null ? "" : "\r\n\r\n" + L.T("Installierte Programme und Versionen: ", "Installed programs and versions: ") + Path.GetFileName(list));
                if (result.Problems.Count == 0) Tell(summary, MessageBoxIcon.Information);
                else Report(L.T("Backup mit Lücken", "Backup with gaps"), summary + "\r\n\r\n" + L.T("Bitte beachten:", "Please note:"), result.Problems);
            });
        }

        /// <summary>Ohne diese Liste ist das Backup trotzdem vollständig. Ein Fehler hier wird deshalb nur gemeldet.</summary>
        private string WriteSoftwareList(ICollection<string> parts, BackupResult result)
        {
            string file = SoftwareList.FileFor(result.ZipPath);
            try
            {
                File.WriteAllText(file, SoftwareList.Build(_engine, parts, InstalledApps.All(), _scan, Path.GetFileName(result.ZipPath), _engine.Password == null), new System.Text.UTF8Encoding(true));
                return file;
            }
            catch (IOException ex) { result.Problems.Add(new Problem(file, ex.Message)); }
            catch (UnauthorizedAccessException ex) { result.Problems.Add(new Problem(file, ex.Message)); }
            return null;
        }

        private async Task RunReport()
        {
            await Run(async () =>
            {
                _status.Text = L.T("Ordner werden verglichen …", "Comparing folders …");
                string report = await Task.Run(() => Inspector.Report(_engine, Inspector.DefaultRoots(), _cancel.Token));
                string path;
                using (var dialog = new SaveFileDialog
                {
                    Title = L.T("Prüfbericht speichern", "Save report"), Filter = L.T("Textdatei (*.txt)|*.txt", "Text file (*.txt)|*.txt"),
                    InitialDirectory = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory),
                    FileName = L.T("iRbackup_Prüfbericht_", "iRbackup_Report_") + DateTime.Now.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) + ".txt"
                })
                {
                    if (dialog.ShowDialog(this) != DialogResult.OK) return;
                    path = dialog.FileName;
                }
                File.WriteAllText(path, report, new System.Text.UTF8Encoding(true));
                if (Ask(L.T("Der Prüfbericht ist gespeichert:\r\n{0}\r\n\r\nEr enthält Ordner- und Dateinamen, aber keine Inhalte. Bitte vor dem Weitergeben kurz durchsehen.",
                    "The report has been saved:\r\n{0}\r\n\r\nIt contains folder and file names, but no contents. Please look it over before sharing it.", path),
                    L.T("Öffnen", "Open"), L.T("Schliessen", "Close")) == 0)
                    System.Diagnostics.Process.Start(path);
            });
        }

        private async Task RunRestore()
        {
            BackupFile file = SelectedBackup;
            List<string> parts = Checked(_contents).Select(r => r.PartId).ToList();
            string names = string.Join("\r\n", Checked(_contents).Select(r => "   •  " + r.Text));
            string created = _backups.SelectedItems.Count == 0 ? "" : _backups.SelectedItems[0].Text;
            if (file == null || file.Manifest == null || parts.Count == 0) return;
            await Run(async () =>
            {
                List<RestoreItem> plan = _restore.Plan(file.Manifest, parts);
                string folder = await RequireFolder();
                if (folder == null) return;
                if (!Program.IsAdmin() && await Task.Run(() => RestoreEngine.NeedsElevation(plan)))
                {
                    if (Ask(L.T("Mindestens ein gewähltes Programm speichert in einem geschützten Ordner. Dafür braucht es Administratorrechte.\r\n\r\nBeim Neustart des Tools bleibt die Auswahl erhalten.",
                        "At least one selected program stores its data in a protected folder. This needs administrator rights.\r\n\r\nYour selection is kept when the tool restarts."),
                        L.T("Neu starten", "Restart"), L.T("Abbrechen", "Cancel")) != 0) return;
                    SaveSettings();
                    if (Program.RestartElevated(file.Path, folder, parts)) _closeAfterRun = true;
                    return;
                }
                if (await AppsStillRunning(parts, false) == null) return;
                // Die Sicherheitskopie darf nicht offener sein als das Backup selbst.
                if (file.Password == null && _encrypt.Checked && _password == null && !AskNewPassword()) return;
                _engine.Password = file.Password ?? (_encrypt.Checked ? _password : null);

                List<AppDefinition> apps = _engine.Apps.Where(a => a.Parts.Any(p => parts.Contains(p.Id))).ToList();
                List<string> versions = await Task.Run(() => RestoreEngine.VersionNotes(file.Manifest, apps, InstalledVersion));
                string versionText = versions.Count == 0
                    ? L.T("Die Programme sollten in derselben Version installiert sein wie beim Backup. Abweichungen wurden keine gefunden.",
                        "The programs should be installed in the same version as at the time of the backup. No differences were found.")
                    : L.T("Achtung, die Versionen stimmen nicht überein:", "Attention, the versions do not match:") + "\r\n"
                        + string.Join("\r\n", versions.Select(v => "   •  " + v)) + "\r\n"
                        + L.T("Am besten zuerst dieselbe Version wie beim Backup installieren. Sonst werden Einstellungen unter Umständen nicht übernommen.",
                            "It is best to install the same version as in the backup first. Otherwise settings may not be applied.");
                if (Ask(L.T("Aus dem Backup vom {0} werden wiederhergestellt:", "The following will be restored from the backup of {0}:", created) + "\r\n\r\n" + names
                    + "\r\n\r\n" + versionText + "\r\n\r\n"
                    + L.T("Vorhandene Dateien werden überschrieben. Der aktuelle Stand wird vorher in den Backup-Ordner gesichert.",
                        "Existing files will be overwritten. The current state is saved to the backup folder first."),
                    L.T("Wiederherstellen", "Restore"), L.T("Abbrechen", "Cancel")) != 0) return;

                RestoreResult result = await Task.Run(() =>
                {
                    using (BackupArchive archive = BackupArchive.Open(file.Path, file.Password))
                        return _restore.Restore(archive, plan, folder, new UiProgress(this),
                            () => BeginInvoke(new Action(() => _cancelButton.Enabled = false)), _cancel.Token);
                });

                string summary = L.T("Wiederhergestellte Dateien: {0}", "Files restored: {0}", result.FileCount)
                    + (result.SafetyBackup == null ? "" : "\r\n" + L.T("Vorheriger Stand: ", "Previous state: ") + result.SafetyBackup);
                foreach (AppDefinition app in _engine.Apps.Where(a => a.RestoreHint != null && a.Parts.Any(p => parts.Contains(p.Id))))
                    summary += "\r\n\r\n" + app.RestoreHint;
                if (result.Problems.Count == 0) Tell(summary, MessageBoxIcon.Information);
                else Report(L.T("Wiederherstellung unvollständig", "Restore incomplete"), summary + "\r\n\r\n" + L.T("Nicht wiederhergestellt: {0}", "Not restored: {0}", result.Problems.Count), result.Problems);
            });
        }

        /// <returns>null = abbrechen; sonst die Programme, die trotz Hinweis noch laufen.</returns>
        private async Task<List<string>> AppsStillRunning(List<string> parts, bool mayIgnore)
        {
            List<AppDefinition> apps = _engine.Apps.Where(a => a.Parts.Any(p => parts.Contains(p.Id))).ToList();
            while (true)
            {
                List<string> running = await Task.Run(() => InstalledApps.Running(apps));
                if (running.Count == 0) return running;
                string text = L.T("Bitte zuerst schliessen, auch im Infobereich neben der Uhr:", "Please close these first, also in the notification area next to the clock:") + "\r\n\r\n"
                    + string.Join("\r\n", running.Select(n => "   •  " + n)) + "\r\n\r\n"
                    + (mayIgnore ? L.T("Es kann auch trotzdem gesichert werden. Gerade geänderte Einstellungen können dann fehlen.", "You can back up anyway. Recently changed settings may then be missing.")
                        : L.T("Laufende Programme würden die wiederhergestellten Einstellungen beim Beenden überschreiben.", "Running programs would overwrite the restored settings when they close."));
                string again = L.T("Erneut prüfen", "Check again"), stop = L.T("Abbrechen", "Cancel");
                int answer = mayIgnore ? Ask(text, again, L.T("Trotzdem sichern", "Back up anyway"), stop) : Ask(text, again, stop);
                if (mayIgnore && answer == 1) return running;
                if (answer != 0) return null;
            }
        }

        private async Task Run(Func<Task> work)
        {
            if (_cancel != null) return;
            _cancel = new CancellationTokenSource();
            SetBusy(true);
            SaveSettings();
            try { await work(); }
            catch (OperationCanceledException) { Tell(L.T("Abgebrochen. Es wurden keine Einstellungen verändert.", "Cancelled. No settings were changed."), MessageBoxIcon.Information); }
            catch (UserException ex) { Tell(ex.Message, MessageBoxIcon.Warning); }
            catch (IOException ex) { Tell(L.T("Der Vorgang ist fehlgeschlagen:\r\n", "The operation failed:\r\n") + ex.Message, MessageBoxIcon.Error); }
            catch (UnauthorizedAccessException ex) { Tell(L.T("Zugriff verweigert:\r\n", "Access denied:\r\n") + ex.Message, MessageBoxIcon.Error); }
            catch (InvalidDataException ex) { Tell(L.T("Das Backup ist beschädigt:\r\n", "The backup is damaged:\r\n") + ex.Message, MessageBoxIcon.Error); }
            catch (Win32Exception ex) { Tell(L.T("Der Vorgang ist fehlgeschlagen:\r\n", "The operation failed:\r\n") + ex.Message, MessageBoxIcon.Error); }
            finally
            {
                _cancel.Dispose();
                _cancel = null;
                SetBusy(false);
                ShowIdle();
            }
            if (_closeAfterRun) Close();
            else await ListBackups();
        }

        private void SetBusy(bool busy)
        {
            _tabs.Enabled = _folder.Enabled = _browse.Enabled = !busy;
            _progress.Visible = _cancelButton.Visible = busy;
            _reportLink.Visible = _german.Visible = _english.Visible = !busy;
            _detect.Enabled = _folders.Enabled = _reportLink.Enabled = !busy && _loaded;
            _cancelButton.Enabled = busy;
            _progress.Value = 0;
            UpdateButtons();
        }

        private void OnClosing(object sender, FormClosingEventArgs e)
        {
            if (_cancel != null && e.CloseReason != CloseReason.TaskManagerClosing)
            {
                e.Cancel = true; // auch beim Herunterfahren: nicht mitten im Zurückspielen aufhören
                if (e.CloseReason == CloseReason.UserClosing) Tell(L.T("Es läuft noch ein Vorgang. Bitte abwarten oder zuerst abbrechen.", "An operation is still running. Please wait or cancel it first."), MessageBoxIcon.Information);
                return;
            }
            SaveSettings();
        }

        private void SaveSettings()
        {
            if (_options != null) return; // im Neustart mit Administratorrechten nur übergebene Werte, nichts merken
            try { _settings.Save(_settingsFile); }
            catch (IOException ex) { _status.Text = L.T("Einstellungen nicht gespeichert: ", "Settings not saved: ") + ex.Message; }
            catch (UnauthorizedAccessException ex) { _status.Text = L.T("Einstellungen nicht gespeichert: ", "Settings not saved: ") + ex.Message; }
        }

        private void Tell(string text, MessageBoxIcon icon)
        {
            MessageDialog.Show(this, text, icon == MessageBoxIcon.Information ? SystemIcons.Information
                : icon == MessageBoxIcon.Error ? SystemIcons.Error : SystemIcons.Warning, "OK");
        }

        /// <returns>Nummer des gewählten Knopfs; der letzte bricht ab.</returns>
        private int Ask(string text, params string[] buttons) { return MessageDialog.Show(this, text, SystemIcons.Question, buttons); }

        private void Report(string title, string summary, List<Problem> problems)
        {
            using (var dialog = new ReportDialog(title, summary, string.Join("\r\n", problems))) dialog.ShowDialog(this);
        }

        /// <summary>Reicht Fortschritt höchstens 20-mal pro Sekunde an die Oberfläche weiter.</summary>
        private sealed class UiProgress : IProgress<ProgressInfo>
        {
            private readonly MainForm _form;
            private int _last = Environment.TickCount - 1000;

            public UiProgress(MainForm form) { _form = form; }

            public void Report(ProgressInfo value)
            {
                if (unchecked(Environment.TickCount - _last) < 50) return;
                _last = Environment.TickCount;
                _form.BeginInvoke(new Action(() =>
                {
                    if (_form._cancel == null) return;
                    _form._status.Text = value.Text;
                    _form._progress.Value = value.Total <= 0 ? 0 : (int)Math.Min(1000, value.Done * 1000 / value.Total);
                }));
            }
        }
    }
}
