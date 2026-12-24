using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace IRacingBackup
{
    /// <summary>Der moderne Windows-Ordnerdialog; WinForms selbst bietet nur den alten Baum ohne Netzwerkpfade.</summary>
    public static class FolderPicker
    {
        /// <returns>Gewählter Ordner oder null bei Abbruch.</returns>
        public static string Show(IWin32Window owner, string title, string start)
        {
            var dialog = (IFileDialog)new FileOpenDialogClass();
            try
            {
                dialog.SetOptions(0x20 | 0x40); // nur Ordner, nur echte Dateisystempfade
                dialog.SetTitle(title);
                object folder;
                Guid shellItem = typeof(IShellItem).GUID;
                if (!string.IsNullOrEmpty(start) && SHCreateItemFromParsingName(start, IntPtr.Zero, ref shellItem, out folder) == 0)
                    dialog.SetFolder((IShellItem)folder);

                int hr = dialog.Show(owner.Handle);
                if (hr == unchecked((int)0x800704C7)) return null;
                Marshal.ThrowExceptionForHR(hr);

                IShellItem item;
                string path;
                dialog.GetResult(out item);
                item.GetDisplayName(0x80058000, out path);
                return path;
            }
            finally { Marshal.ReleaseComObject(dialog); }
        }

        [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
        private static extern int SHCreateItemFromParsingName(string path, IntPtr context, ref Guid iid,
            [MarshalAs(UnmanagedType.IUnknown)] out object item);

        [ComImport, Guid("DC1C5A9C-E88A-4dde-A5A1-60F82A20AEF7")]
        private class FileOpenDialogClass { }

        // Reihenfolge der Methoden entspricht der COM-Schnittstelle und darf nicht geändert werden.
        [ComImport, Guid("42f85136-db7e-439c-85f1-e4075d135fc8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IFileDialog
        {
            [PreserveSig] int Show(IntPtr owner);
            void SetFileTypes(uint count, IntPtr types);
            void SetFileTypeIndex(uint index);
            void GetFileTypeIndex(out uint index);
            void Advise(IntPtr events, out uint cookie);
            void Unadvise(uint cookie);
            void SetOptions(uint options);
            void GetOptions(out uint options);
            void SetDefaultFolder(IShellItem item);
            void SetFolder(IShellItem item);
            void GetFolder(out IShellItem item);
            void GetCurrentSelection(out IShellItem item);
            void SetFileName([MarshalAs(UnmanagedType.LPWStr)] string name);
            void GetFileName([MarshalAs(UnmanagedType.LPWStr)] out string name);
            void SetTitle([MarshalAs(UnmanagedType.LPWStr)] string title);
            void SetOkButtonLabel([MarshalAs(UnmanagedType.LPWStr)] string text);
            void SetFileNameLabel([MarshalAs(UnmanagedType.LPWStr)] string label);
            void GetResult(out IShellItem item);
        }

        [ComImport, Guid("43826d1e-e718-42ee-bc55-a1e261c37bfe"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IShellItem
        {
            void BindToHandler(IntPtr context, ref Guid handler, ref Guid iid, out IntPtr result);
            void GetParent(out IShellItem item);
            void GetDisplayName(uint form, [MarshalAs(UnmanagedType.LPWStr)] out string name);
        }
    }

    /// <summary>Meldung mit eigenen Knopftexten. Die von Windows blieben beim Umschalten der Sprache in der Systemsprache.</summary>
    public sealed class MessageDialog : Form
    {
        private int _answer = -1;

        private MessageDialog(string text, Icon icon, string[] buttons)
        {
            SuspendLayout();
            AutoScaleDimensions = new SizeF(96F, 96F);
            AutoScaleMode = AutoScaleMode.Dpi;
            Font = SystemFonts.MessageBoxFont;
            Text = AppInfo.Name;
            StartPosition = FormStartPosition.CenterParent;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MinimizeBox = MaximizeBox = ShowInTaskbar = ShowIcon = false;
            AutoSize = true;
            AutoSizeMode = AutoSizeMode.GrowAndShrink;

            var layout = new TableLayoutPanel { AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, Padding = new Padding(20, 20, 20, 14), ColumnCount = 2, RowCount = 2 };
            layout.Controls.Add(new PictureBox { Image = icon.ToBitmap(), SizeMode = PictureBoxSizeMode.AutoSize, Margin = new Padding(0, 0, 14, 0) }, 0, 0);
            layout.Controls.Add(new Label { Text = text, AutoSize = true, UseMnemonic = false, MaximumSize = new Size(480, 0), MinimumSize = new Size(260, 0), Margin = new Padding(0, 6, 0, 18) }, 1, 0);
            var row = new FlowLayoutPanel { AutoSize = true, Anchor = AnchorStyles.Right, WrapContents = false, Margin = new Padding(0) };
            for (int i = 0; i < buttons.Length; i++)
            {
                int answer = i;
                var button = new Button { Text = buttons[i], AutoSize = true, Padding = new Padding(12, 3, 12, 3), Margin = new Padding(8, 0, 0, 0) };
                button.Click += (s, e) => { _answer = answer; Close(); };
                row.Controls.Add(button);
                if (i == 0) AcceptButton = button;
                CancelButton = button; // der letzte Knopf ist immer der, der nichts verändert
            }
            layout.Controls.Add(row, 0, 1);
            layout.SetColumnSpan(row, 2);
            Controls.Add(layout);
            ResumeLayout(true);
        }

        /// <returns>Nummer des gewählten Knopfs. Schliessen zählt wie der letzte.</returns>
        public static int Show(IWin32Window owner, string text, Icon icon, params string[] buttons)
        {
            using (var dialog = new MessageDialog(text, icon, buttons))
            {
                dialog.ShowDialog(owner);
                return dialog._answer < 0 ? buttons.Length - 1 : dialog._answer;
            }
        }
    }

    /// <summary>Speicherorte eines Programms ansehen und auf einen anderen Ordner umstellen.</summary>
    public sealed class FoldersDialog : Form
    {
        private readonly BackupEngine _engine;
        private readonly ComboBox _apps = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Dock = DockStyle.Fill, Margin = new Padding(0, 0, 0, 8) };
        private readonly ListView _list = new ListView { View = View.Details, FullRowSelect = true, MultiSelect = false, HideSelection = false, Dock = DockStyle.Fill, HeaderStyle = ColumnHeaderStyle.Nonclickable, Margin = new Padding(0) };
        private readonly Button _choose = MakeButton(L.T("Ordner wählen …", "Choose folder …"));
        private readonly Button _reset = MakeButton(L.T("Standard verwenden", "Use default"));

        /// <summary>true, wenn mindestens ein Ordner umgestellt wurde.</summary>
        public bool Changed { get; private set; }

        public FoldersDialog(BackupEngine engine, string appId)
        {
            _engine = engine;
            SuspendLayout();
            AutoScaleDimensions = new SizeF(96F, 96F);
            AutoScaleMode = AutoScaleMode.Dpi;
            Font = SystemFonts.MessageBoxFont;
            Text = L.T("Ordner der Programme", "Program folders");
            StartPosition = FormStartPosition.CenterParent;
            MinimizeBox = MaximizeBox = ShowInTaskbar = ShowIcon = false;
            ClientSize = new Size(700, 340);
            MinimumSize = new Size(520, 300);

            var layout = new TableLayoutPanel { Dock = DockStyle.Fill, Padding = new Padding(16), ColumnCount = 1, RowCount = 4 };
            layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            layout.Controls.Add(new Label
            {
                Text = L.T("Das Tool sucht die Ordner selbst. Liegt ein Programm woanders, hier den richtigen Ordner wählen. Er gilt für Sichern und Wiederherstellen.",
                    "The tool finds the folders itself. If a program keeps its data elsewhere, choose the right folder here. It applies to backup and restore."),
                AutoSize = true, MaximumSize = new Size(668, 0), Margin = new Padding(0, 0, 0, 10)
            }, 0, 0);
            _apps.AccessibleName = L.T("Programm", "Program");
            layout.Controls.Add(_apps, 0, 1);
            _list.Columns.Add(L.T("Ordner", "Folder"), 500);
            _list.Columns.Add("Status", 150);
            layout.Controls.Add(_list, 0, 2);
            var buttons = new FlowLayoutPanel { AutoSize = true, Dock = DockStyle.Fill, Margin = new Padding(0, 12, 0, 0) };
            Button close = MakeButton(L.T("Schliessen", "Close"));
            close.Click += (s, e) => Close();
            buttons.Controls.AddRange(new Control[] { _choose, _reset, close });
            layout.Controls.Add(buttons, 0, 3);
            Controls.Add(layout);
            CancelButton = close;
            ResumeLayout(true);
            foreach (ColumnHeader column in _list.Columns) column.Width = (int)(column.Width * CurrentAutoScaleDimensions.Width / 96F);

            foreach (AppDefinition app in engine.Apps) _apps.Items.Add(app.Name);
            _apps.SelectedIndexChanged += (s, e) => ShowFolders(0);
            _list.SelectedIndexChanged += (s, e) => UpdateButtons();
            _list.DoubleClick += (s, e) => Choose();
            _choose.Click += (s, e) => Choose();
            _reset.Click += (s, e) => Apply(null);
            _apps.SelectedIndex = Math.Max(0, Array.FindIndex(engine.Apps, a => a.Id == appId));
        }

        private static Button MakeButton(string text)
        {
            return new Button { Text = text, AutoSize = true, Padding = new Padding(10, 3, 10, 3), Margin = new Padding(0, 0, 8, 0) };
        }

        private string Selected { get { return _list.SelectedItems.Count == 0 ? null : (string)_list.SelectedItems[0].Tag; } }

        private void ShowFolders(int select)
        {
            _list.Items.Clear();
            foreach (string template in PathResolver.TemplatesOf(_engine.Apps[_apps.SelectedIndex]))
            {
                bool unset = _engine.Resolver.IsUnset(template);
                string folder = unset ? L.T("(noch kein Ordner gewählt)", "(no folder chosen yet)") : _engine.Resolver.Resolve(template);
                string state = unset ? L.T("bitte wählen", "please choose") : (Directory.Exists(Paths.Long(folder)) ? L.T("vorhanden", "found") : L.T("nicht vorhanden", "not found"))
                    + (_engine.Resolver.Custom.ContainsKey(template) ? L.T(", selbst gewählt", ", chosen by you") : "");
                _list.Items.Add(new ListViewItem(new[] { folder, state }) { Tag = template });
            }
            if (_list.Items.Count > select) _list.Items[select].Selected = true;
            UpdateButtons();
        }

        private void UpdateButtons()
        {
            _choose.Enabled = Selected != null;
            _reset.Enabled = Selected != null && _engine.Resolver.Custom.ContainsKey(Selected);
        }

        private void Choose()
        {
            if (Selected == null) return;
            bool unset = _engine.Resolver.IsUnset(Selected);
            string folder = unset ? "" : _engine.Resolver.Resolve(Selected);
            string chosen = FolderPicker.Show(this, unset ? L.T("Ordner mit den Einstellungen wählen", "Choose the folder containing the settings")
                : L.T("Ordner wählen, der diesem entspricht: ", "Choose the folder that corresponds to: ") + folder, folder);
            if (chosen != null) Apply(chosen);
        }

        /// <param name="folder">null = wieder der automatisch gefundene Ordner.</param>
        public void Apply(string folder)
        {
            string template = Selected;
            if (template == null) return;
            string objection = folder == null ? null : PathResolver.WhyUnsuitable(folder);
            if (objection != null) { MessageDialog.Show(this, objection, SystemIcons.Warning, "OK"); return; }
            if (folder == null) _engine.Resolver.Custom.Remove(template);
            else _engine.Resolver.Custom[template] = folder;
            Changed = true;
            ShowFolders(_list.SelectedIndices[0]);
        }
    }

    /// <summary>Fragt nach einem Passwort: zweifach beim Festlegen, einfach beim Öffnen eines Backups.</summary>
    public sealed class PasswordDialog : Form
    {
        private readonly bool _create;
        private readonly TextBox _first = MakeBox(), _second = MakeBox();
        private readonly CheckBox _remember = new CheckBox { Text = L.T("Passwort auf diesem PC merken", "Remember the password on this PC"), AutoSize = true, Margin = new Padding(0, 0, 0, 2) };
        private readonly CheckBox _show = new CheckBox { Text = L.T("Passwort anzeigen", "Show password"), AutoSize = true, Margin = new Padding(0, 6, 0, 2) };
        private readonly Label _error = new Label { AutoSize = true, ForeColor = Color.Firebrick, MaximumSize = new Size(420, 0), Margin = new Padding(0, 8, 0, 0) };

        public string Password { get { return _first.Text; } }
        public bool Remember { get { return _remember.Checked; } }

        /// <param name="create">true: neues Passwort festlegen; false: ein vorhandenes Backup öffnen.</param>
        /// <param name="error">Meldung des vorherigen Versuchs oder null.</param>
        public PasswordDialog(bool create, string text, string error, bool remember)
        {
            _create = create;
            SuspendLayout();
            AutoScaleDimensions = new SizeF(96F, 96F);
            AutoScaleMode = AutoScaleMode.Dpi;
            Font = SystemFonts.MessageBoxFont;
            Text = create ? L.T("Passwort für Backups", "Password for backups") : L.T("Verschlüsseltes Backup öffnen", "Open encrypted backup");
            StartPosition = FormStartPosition.CenterParent;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MinimizeBox = MaximizeBox = ShowInTaskbar = ShowIcon = false;
            AutoSize = true;
            AutoSizeMode = AutoSizeMode.GrowAndShrink;

            var layout = new TableLayoutPanel { AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, Padding = new Padding(20, 16, 20, 14), ColumnCount = 1 };
            layout.Controls.Add(new Label { Text = text, AutoSize = true, UseMnemonic = false, MaximumSize = new Size(420, 0), Margin = new Padding(0, 0, 0, 12) });
            Add(layout, L.T("Passwort:", "Password:"), _first);
            if (create) Add(layout, L.T("Passwort wiederholen:", "Repeat password:"), _second);
            layout.Controls.Add(_show);
            if (create) layout.Controls.Add(_remember);
            _remember.Checked = remember;
            _error.Text = error ?? "";
            layout.Controls.Add(_error);
            var row = new FlowLayoutPanel { AutoSize = true, Anchor = AnchorStyles.Right, WrapContents = false, Margin = new Padding(0, 14, 0, 0) };
            var ok = new Button { Text = create ? L.T("Übernehmen", "Apply") : L.T("Öffnen", "Open"), AutoSize = true, Padding = new Padding(12, 3, 12, 3), Margin = new Padding(8, 0, 0, 0) };
            var cancel = new Button { Text = L.T("Abbrechen", "Cancel"), AutoSize = true, Padding = new Padding(12, 3, 12, 3), Margin = new Padding(8, 0, 0, 0), DialogResult = DialogResult.Cancel };
            ok.Click += (s, e) => Accept();
            row.Controls.AddRange(new Control[] { ok, cancel });
            layout.Controls.Add(row);
            Controls.Add(layout);
            AcceptButton = ok;
            CancelButton = cancel;
            _show.CheckedChanged += (s, e) => _first.UseSystemPasswordChar = _second.UseSystemPasswordChar = !_show.Checked;
            ResumeLayout(true);
        }

        private static TextBox MakeBox() { return new TextBox { UseSystemPasswordChar = true, Width = 420, MaxLength = 200, Margin = new Padding(0, 2, 0, 8) }; }

        private static void Add(TableLayoutPanel layout, string caption, TextBox box)
        {
            box.AccessibleName = caption.TrimEnd(':');
            layout.Controls.Add(new Label { Text = caption, AutoSize = true, Margin = new Padding(0) });
            layout.Controls.Add(box);
        }

        /// <returns>Einwand gegen die Eingabe oder null.</returns>
        private string Objection()
        {
            if (_first.Text.Length == 0) return L.T("Bitte ein Passwort eingeben.", "Please enter a password.");
            if (!_create) return null;
            if (_first.Text.Length < Vault.MinPasswordLength)
                return L.T("Das Passwort braucht mindestens {0} Zeichen.", "The password needs at least {0} characters.", Vault.MinPasswordLength);
            return _first.Text == _second.Text ? null : L.T("Die beiden Passwörter sind nicht gleich.", "The two passwords do not match.");
        }

        private void Accept()
        {
            _error.Text = Objection() ?? "";
            if (_error.Text.Length == 0) DialogResult = DialogResult.OK;
        }
    }

    /// <summary>Ergebnis mit kopierbarer Liste der Probleme.</summary>
    public sealed class ReportDialog : Form
    {
        public ReportDialog(string title, string summary, string details)
        {
            SuspendLayout();
            AutoScaleDimensions = new SizeF(96F, 96F);
            AutoScaleMode = AutoScaleMode.Dpi;
            Font = SystemFonts.MessageBoxFont;
            Text = title;
            StartPosition = FormStartPosition.CenterParent;
            MinimizeBox = MaximizeBox = ShowInTaskbar = ShowIcon = false;
            ClientSize = new Size(620, 380);
            MinimumSize = new Size(420, 280);

            var layout = new TableLayoutPanel { Dock = DockStyle.Fill, Padding = new Padding(16), ColumnCount = 1, RowCount = 3 };
            layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            layout.Controls.Add(new Label { Text = summary, AutoSize = true, Margin = new Padding(0, 0, 0, 12), MaximumSize = new Size(588, 0) }, 0, 0);
            layout.Controls.Add(new TextBox
            {
                Text = details, Multiline = true, ReadOnly = true, ScrollBars = ScrollBars.Both, WordWrap = false,
                Dock = DockStyle.Fill, BackColor = SystemColors.Window, Margin = new Padding(0), TabStop = false
            }, 0, 1);
            var ok = new Button { Text = L.T("Schliessen", "Close"), AutoSize = true, Anchor = AnchorStyles.Right, DialogResult = DialogResult.OK,
                Margin = new Padding(0, 12, 0, 0), Padding = new Padding(10, 2, 10, 2) };
            layout.Controls.Add(ok, 0, 2);
            Controls.Add(layout);
            AcceptButton = CancelButton = ok;
            ResumeLayout(true);
        }
    }
}
