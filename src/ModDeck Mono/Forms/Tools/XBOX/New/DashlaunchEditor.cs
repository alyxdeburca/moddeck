using ArisenStudio.Controls;
using ArisenStudio.Io;
using ArisenStudio.Models.Resources;
using ArisenStudio.Runtime;
using ArisenStudio.Services.Extra;
using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Resources;
using System.Text;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace ArisenStudio.Forms.Tools.XBOX
{
    /// <summary>
    /// Edits the Dashlaunch launch.ini file on the Xbox 360: pick a section, change a key's value, toggle liveblock and
    /// livestrong, then save and send the file back. Can restore a bundled default or the copy taken the first time the editor ran.
    /// Stock WinForms port of the old DevExpress DashlaunchEditor form. The ini reading and writing is Services\Extra\LaunchIniFile
    /// (it replaces the IniParser package). The console calls are not ported; they sit behind IXboxFileTransfer.
    /// Host hooks, set before the form is shown:
    ///  - FileTransfer: the console boundary (default: a stub that fails with a message, which closes the form).
    ///  - Settings: Settings.LaunchIniFilePath is the console path of the file ("Hdd:\launch.ini" by default).
    ///  - DefaultLaunchIni: text of the default launch.ini for Restore Default. The old form took it from an embedded resource
    ///    (Properties.Resources.launch) that the Mono project does not have; null makes Restore Default say so.
    ///  - AppDataFolder / BackupFilesFolder: where the local working copy and backup copy go (default UserFolders).
    /// </summary>
    public class DashlaunchEditor : Form
    {
        private readonly DarkComboBox _comboSections;
        private readonly DataGridView _grid;
        private readonly Label _labelEquals;
        private readonly TextBox _textBoxKey;
        private readonly TextBox _textBoxValue;
        private readonly Button _buttonSetValue;
        private readonly DarkCheckBox _checkBoxLiveBlock;
        private readonly DarkCheckBox _checkBoxLiveStrong;
        private readonly ToolTip _toolTip;
        private readonly Button _buttonRestoreDefault;
        private readonly Button _buttonRestoreBackup;
        private readonly Button _buttonSaveUpdate;
        private readonly ToolStripStatusLabel _status;

        private LaunchIniFile _launchFile;
        private bool _loading;

        public DashlaunchEditor()
        {
            ToolFormSupport.ConfigureForm(this, true);

            int h = Font.Height;
            int pad = h / 2;

            // Old designer (DashlaunchEditor.Designer.cs:189-245): one top row of Sections (72 px), Key (84 px), "=", Value (159 px) and Set Value; no captions.
            _comboSections = new DarkComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = h * 6, Margin = Padding.Empty };

            _grid = new DataGridView
            {
                Dock = DockStyle.Fill,
                AllowUserToAddRows = false,
                AllowUserToDeleteRows = false,
                AllowUserToResizeRows = false,
                ReadOnly = true,
                MultiSelect = false,
                RowHeadersVisible = false,
                AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill,
                BackgroundColor = OldDarkSkin.Window,
                ColumnHeadersVisible = true,
                SelectionMode = DataGridViewSelectionMode.FullRowSelect,
                Margin = new Padding(0, 0, 0, pad)
            };
            _grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "Key", HeaderText = "Key", FillWeight = 40F });
            _grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "Value", HeaderText = "Value", FillWeight = 60F });

            // CI run 11: the header was the light default with a white block over the first cell ("Key"). The header takes the skin colours here.
            _grid.EnableHeadersVisualStyles = false;
            _grid.ColumnHeadersBorderStyle = DataGridViewHeaderBorderStyle.None;
            _grid.ColumnHeadersDefaultCellStyle.BackColor = ArisenStudio.Controls.OldDarkSkin.HeaderBack;
            _grid.ColumnHeadersDefaultCellStyle.ForeColor = ArisenStudio.Controls.OldDarkSkin.Text;

            _labelEquals = ToolFormSupport.NewLabel("=");
            _textBoxKey = new TextBox { Width = h * 6, Margin = Padding.Empty };
            _textBoxValue = new TextBox { Dock = DockStyle.Fill, Margin = Padding.Empty };
            _buttonSetValue = ToolFormSupport.NewButton(this, 8);
            _buttonSetValue.Margin = Padding.Empty;

            // Captions from the old designer (DashlaunchEditor.Designer.cs:99, 111).
            _checkBoxLiveBlock = new DarkCheckBox { AutoSize = true, UseMnemonic = false, Text = "Enable Live Block", Margin = new Padding(0, 0, pad, 0) };
            _checkBoxLiveStrong = new DarkCheckBox { AutoSize = true, UseMnemonic = false, Text = "Enable Live Strong", Margin = new Padding(0, 0, pad, 0) };

            _buttonRestoreDefault = ToolFormSupport.NewButton(this, 9);
            _buttonRestoreBackup = ToolFormSupport.NewButton(this, 9);
            _buttonSaveUpdate = ToolFormSupport.NewButton(this, 9);
            _buttonSaveUpdate.Margin = Padding.Empty;

            // Top row: Sections | Key | = | Value | Set Value (old designer: Sections x=12, Key x=90, = x=182, Value x=197, Set Value x=362 anchored top-right).
            TableLayoutPanel top = new TableLayoutPanel
            {
                AutoSize = true,
                ColumnCount = 5,
                RowCount = 1,
                Margin = new Padding(0, 0, 0, pad)
            };
            _ = top.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            _ = top.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            _ = top.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            _ = top.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
            _ = top.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            _ = top.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            top.Controls.Add(_comboSections, 0, 0);
            top.Controls.Add(_textBoxKey, 1, 0);
            top.Controls.Add(_labelEquals, 2, 0);
            top.Controls.Add(_textBoxValue, 3, 0);
            top.Controls.Add(_buttonSetValue, 4, 0);

            // Checkboxes sit under the top row, the grid fills the middle, and the three buttons are at the bottom (old: grid y=65, buttons y=309).
            FlowLayoutPanel checkBoxes = ToolFormSupport.FlowRow(_checkBoxLiveBlock, _checkBoxLiveStrong);
            checkBoxes.Margin = new Padding(0, 0, 0, pad);
            FlowLayoutPanel buttons = ToolFormSupport.FlowRow(_buttonRestoreDefault, _buttonRestoreBackup, _buttonSaveUpdate);

            TableLayoutPanel root = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = 1,
                RowCount = 4,
                Margin = Padding.Empty,
                Padding = new Padding(pad)
            };
            _ = root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
            _ = root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            _ = root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            _ = root.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));
            _ = root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            root.Controls.Add(top, 0, 0);
            root.Controls.Add(checkBoxes, 0, 1);
            root.Controls.Add(_grid, 0, 2);
            root.Controls.Add(buttons, 0, 3);

            Controls.Add(root);
            _status = ToolFormSupport.AddStatusBar(this);

            _comboSections.SelectedIndexChanged += ComboSections_SelectedIndexChanged;
            _grid.SelectionChanged += Grid_SelectionChanged;
            _buttonSetValue.Click += ButtonSetValue_Click;
            _checkBoxLiveBlock.CheckedChanged += CheckBoxLiveBlock_CheckedChanged;
            _toolTip = new ToolTip();
            _toolTip.SetToolTip(_checkBoxLiveBlock, TooltipTexts.DashlaunchLiveBlock);
            _checkBoxLiveStrong.CheckedChanged += CheckBoxLiveStrong_CheckedChanged;
            _buttonRestoreDefault.Click += ButtonRestoreDefault_Click;
            _buttonRestoreBackup.Click += ButtonRestoreBackup_Click;
            _buttonSaveUpdate.Click += ButtonSaveUpdate_Click;

            ApplyLanguage();
            SetEditingEnabled(false);

            // Old DashlaunchEditor.Designer.cs:264 ClientSize 452 x 345, scaled to the font. The grid and buttons keep their rows.
            MinimumSize = XboxFormSize.Scale(360, 280, h);
            ClientSize = XboxFormSize.Scale(452, 345, h);
        }

        /// <summary>
        /// Localisation source for the texts. Null (the default) shows the English texts. Set it before the form is shown.
        /// </summary>
        public ResourceManager Language { get; set; }

        /// <summary>
        /// Settings source (LaunchIniFilePath). Defaults to the app host settings.
        /// </summary>
        public SettingsData Settings { get; set; } = AppHost.Settings;

        /// <summary>
        /// Console boundary used to receive and send the file.
        /// </summary>
        public IXboxFileTransfer FileTransfer { get; set; } = UnavailableXboxConsoleAccess.Instance;

        /// <summary>
        /// Text of the default launch.ini used by Restore Default. Null means no default is bundled.
        /// </summary>
        public string DefaultLaunchIni { get; set; }

        /// <summary>
        /// Folder that holds the local working copy ("Launch/launch.ini" inside it).
        /// </summary>
        public string AppDataFolder { get; set; } = UserFolders.AppData;

        /// <summary>
        /// Folder that holds the backup copy ("Launch/launch.ini" inside it).
        /// </summary>
        public string BackupFilesFolder { get; set; } = UserFolders.BackupFiles;

        private string ConsoleFilePath
        {
            get { return Settings.LaunchIniFilePath; }
        }

        private string LocalFilePath
        {
            get { return Path.Combine(AppDataFolder, "Launch", "launch.ini"); }
        }

        private string LocalBackupFilePath
        {
            get { return Path.Combine(BackupFilesFolder, "Launch", "launch.ini"); }
        }

        private string Text_(string key, string fallback)
        {
            return ToolFormSupport.Lookup(Language, key, fallback);
        }

        private void ApplyLanguage()
        {
            Text = Text_("DASHLAUNCH_EDITOR", "Dashlaunch Editor");
            _grid.Columns[0].HeaderText = "Key";
            _grid.Columns[1].HeaderText = "Value";
            _buttonSetValue.Text = Text_("LABEL_SET_VALUE", "Set Value");
            _buttonRestoreDefault.Text = Text_("LABEL_RESTORE_DEFAULT", "Restore Default");
            _buttonRestoreBackup.Text = Text_("LABEL_RESTORE_BACKUP", "Restore Backup");
            // "&&" is a literal ampersand on a WinForms button (en_US.resx LABEL_SAVE_AND_UPDATE: "Save &amp;&amp; Update").
            _buttonSaveUpdate.Text = Text_("LABEL_SAVE_AND_UPDATE", "Save && Update");
        }

        private void SetEditingEnabled(bool enabled)
        {
            _comboSections.Enabled = enabled;
            _buttonSetValue.Enabled = enabled;
            _checkBoxLiveBlock.Enabled = enabled;
            _checkBoxLiveStrong.Enabled = enabled;
            _buttonSaveUpdate.Enabled = enabled;
        }

        protected override void OnLoad(EventArgs e)
        {
            base.OnLoad(e);
            ApplyLanguage();
        }

        protected override async void OnShown(EventArgs e)
        {
            base.OnShown(e);
            await LoadLaunchFileAsync();
        }

        private async Task LoadLaunchFileAsync()
        {
            if (SmokeBlocksFileAccess())
            {
                return;
            }

            try
            {
                SetStatus("Loading launch.ini...");

                Directory.CreateDirectory(Path.GetDirectoryName(LocalFilePath));
                Directory.CreateDirectory(Path.GetDirectoryName(LocalBackupFilePath));

                string consolePath = ConsoleFilePath;
                string localPath = LocalFilePath;
                string backupPath = LocalBackupFilePath;

                // The backup is the copy from the first time the editor ran; it is not overwritten by later loads.
                if (!File.Exists(backupPath))
                {
                    await Task.Run(() => FileTransfer.ReceiveFile(backupPath, consolePath));
                }

                await Task.Run(() => FileTransfer.ReceiveFile(localPath, consolePath));

                _launchFile = LaunchIniFile.Load(localPath);
                ShowSections();
                SetEditingEnabled(true);

                SetStatus("Loaded launch.ini.");
            }
            catch (Exception ex)
            {
                SetStatus("Unable to load launch.ini: " + ex.Message);
                ToolFormSupport.LogError(ex, "Unable to load the launch.ini file. Error: " + ex.Message);
                ToolFormSupport.ShowErrorAndClose(this, Text_("ERROR", "Error"), "Unable to load the launch.ini file. Edit the file path in Settings to your correct file location.\n\nError Message: " + ex.Message);
            }
        }

        private void ShowSections()
        {
            _loading = true;

            try
            {
                _comboSections.Items.Clear();

                foreach (string name in _launchFile.SectionNames)
                {
                    _comboSections.Items.Add(name);
                }

                int plugins = _comboSections.Items.IndexOf("Plugins");
                _comboSections.SelectedIndex = plugins >= 0 ? plugins : (_comboSections.Items.Count > 0 ? 0 : -1);

                _checkBoxLiveBlock.Checked = _launchFile.GetBool("Settings", "liveblock");
                _checkBoxLiveStrong.Checked = _launchFile.GetBool("Settings", "livestrong");
            }
            finally
            {
                _loading = false;
            }

            ShowSection(CurrentSection());
        }

        private string CurrentSection()
        {
            return _comboSections.SelectedItem as string;
        }

        private void ShowSection(string sectionName)
        {
            _grid.Rows.Clear();
            _textBoxKey.Text = string.Empty;
            _textBoxValue.Text = string.Empty;

            if (_launchFile == null || sectionName == null)
            {
                return;
            }

            foreach (KeyValuePair<string, string> pair in _launchFile.GetKeys(sectionName))
            {
                _grid.Rows.Add(pair.Key, pair.Value);
            }

            if (_grid.Rows.Count > 0)
            {
                _grid.ClearSelection();
            }
        }

        private void ComboSections_SelectedIndexChanged(object sender, EventArgs e)
        {
            if (!_loading)
            {
                ShowSection(CurrentSection());
            }
        }

        private void Grid_SelectionChanged(object sender, EventArgs e)
        {
            if (_grid.SelectedRows.Count == 0)
            {
                return;
            }

            DataGridViewRow row = _grid.SelectedRows[0];
            _textBoxKey.Text = Convert.ToString(row.Cells[0].Value);
            _textBoxValue.Text = Convert.ToString(row.Cells[1].Value);
        }

        private void ButtonSetValue_Click(object sender, EventArgs e)
        {
            string section = CurrentSection();
            string key = _textBoxKey.Text.Trim();

            if (section == null || key.Length == 0)
            {
                return;
            }

            // The old form reloaded the file from the console here, which threw the edit away.
            // This keeps the edit in memory; Save and Update sends it.
            _launchFile.Set(section, key, _textBoxValue.Text);
            ShowSection(section);
            SetStatus("Set " + key + " in [" + section + "]. Use Save and Update to send it to the console.");
        }

        private void CheckBoxLiveBlock_CheckedChanged(object sender, EventArgs e)
        {
            if (!_loading && _launchFile != null)
            {
                _launchFile.SetBool("Settings", "liveblock", _checkBoxLiveBlock.Checked);
            }
        }

        private void CheckBoxLiveStrong_CheckedChanged(object sender, EventArgs e)
        {
            if (!_loading && _launchFile != null)
            {
                _launchFile.SetBool("Settings", "livestrong", _checkBoxLiveStrong.Checked);
            }
        }

        private async void ButtonRestoreDefault_Click(object sender, EventArgs e)
        {
            if (SmokeBlocksFileAccess())
            {
                return;
            }

            if (string.IsNullOrEmpty(DefaultLaunchIni))
            {
                ToolFormSupport.ShowError(this, Text_("ERROR", "Error"), "No default launch.ini is bundled with this build.");
                return;
            }

            if (!ToolFormSupport.Confirm(this, Text_("CONFIRM", "Confirm"), Text_("RESTORE_DEFAULT_FILE", "Do you really want to restore to the default file? All changes will be lost.")))
            {
                return;
            }

            // D-214: the default must never replace the user's pre-restore backup. If the two paths are the same file, refuse.
            if (string.Equals(LocalFilePath, LocalBackupFilePath, StringComparison.Ordinal))
            {
                ToolFormSupport.ShowError(this, Text_("ERROR", "Error"), "The working copy and the backup are the same file. Restore Default was not run so the backup is kept.");
                return;
            }

            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(LocalFilePath));

                // Keep the user's current file as the backup when none exists yet, before the default goes in (D-214).
                if (!File.Exists(LocalBackupFilePath) && File.Exists(LocalFilePath))
                {
                    Directory.CreateDirectory(Path.GetDirectoryName(LocalBackupFilePath));
                    File.Copy(LocalFilePath, LocalBackupFilePath);
                }

                File.WriteAllText(LocalFilePath, DefaultLaunchIni, new UTF8Encoding(false));

                string localPath = LocalFilePath;
                string consolePath = ConsoleFilePath;
                await Task.Run(() => FileTransfer.SendFile(localPath, consolePath));
                await LoadLaunchFileAsync();
            }
            catch (Exception ex)
            {
                ReportFailure("Unable to restore the default launch.ini file.", ex);
            }
        }

        private async void ButtonRestoreBackup_Click(object sender, EventArgs e)
        {
            if (SmokeBlocksFileAccess())
            {
                return;
            }

            if (!File.Exists(LocalBackupFilePath))
            {
                ToolFormSupport.ShowWarning(this, Text_("NO_BACKUP_FILE", "No Backup File"), Text_("CREATE_BACKUP_FILE", "You must first create a backup file to restore."));
                return;
            }

            if (!ToolFormSupport.Confirm(this, Text_("CONFIRM", "Confirm"), Text_("RESTORE_BACKUP_FILE", "Do you really want to restore the backup file? All changes will be lost.")))
            {
                return;
            }

            try
            {
                string backupPath = LocalBackupFilePath;
                string consolePath = ConsoleFilePath;
                await Task.Run(() => FileTransfer.SendFile(backupPath, consolePath));
                await LoadLaunchFileAsync();
            }
            catch (Exception ex)
            {
                ReportFailure("Unable to restore the backup launch.ini file.", ex);
            }
        }

        private async void ButtonSaveUpdate_Click(object sender, EventArgs e)
        {
            if (SmokeBlocksFileAccess())
            {
                return;
            }

            if (_launchFile == null)
            {
                return;
            }

            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(LocalFilePath));
                File.WriteAllText(LocalFilePath, _launchFile.ToText(), new UTF8Encoding(false));

                string localPath = LocalFilePath;
                string consolePath = ConsoleFilePath;
                await Task.Run(() => FileTransfer.SendFile(localPath, consolePath));

                SetStatus("Saved launch.ini to the console.");
                ToolFormSupport.ShowInfo(this, Text_("SUCCESS", "Success"), Text_("LAUNCH_FILE_SAVED", "launch.ini file has been edited and uploaded to your console."));
            }
            catch (Exception ex)
            {
                ToolFormSupport.LogError(ex, "Unable to save or upload launch.ini file. Error: " + ex.Message);

                string format = Text_("FILE_SAVE_ERROR", "There was a problem saving or uploading file.\n\nError: {0}");
                string message;

                try
                {
                    message = string.Format(format, ex.Message);
                }
                catch (FormatException)
                {
                    message = format + " " + ex.Message;
                }

                ToolFormSupport.ShowError(this, Text_("ERROR", "Error"), message);
            }
        }

        /// <summary>
        /// Smoke runs set ToolFormSupport.NonBlockingErrors (Program.cs, --smoke only). The default folders are the real user
        /// folder, so a smoke run makes no console call and reads or writes no local file. Returns true when it stops the action.
        /// </summary>
        private bool SmokeBlocksFileAccess()
        {
            if (!ToolFormSupport.NonBlockingErrors)
            {
                return false;
            }

            SetStatus("Smoke run: no console or local file access.");
            return true;
        }

        private void ReportFailure(string message, Exception ex)
        {
            ToolFormSupport.LogError(ex, message);
            SetStatus(message);
            ToolFormSupport.ShowError(this, Text_("ERROR", "Error"), message + "\n\nError Message: " + ex.Message);
        }

        private void SetStatus(string text)
        {
            ToolFormSupport.SetStatusText(this, _status, text);
        }
    }
}
