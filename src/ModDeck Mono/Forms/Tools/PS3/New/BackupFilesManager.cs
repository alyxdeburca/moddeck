using ArisenStudio.Forms.Dialogs;
using ArisenStudio.Models.Database;
using ArisenStudio.Models.Resources;
using ArisenStudio.Runtime;
using ArisenStudio.Services;
using System;
using System.Drawing;
using System.IO;
using System.Resources;
using System.Windows.Forms;

namespace ArisenStudio.Forms.Tools.PS3
{
    /// <summary>
    /// Lists the game file backups, shows the details of the selected one, edits or removes backups, and backs up
    /// or restores a game file on the console.
    /// Stock WinForms port of the old DevExpress BackupFilesManager form (the old grid is a ListView here).
    /// Layout follows the old designer: the list on the left, the "File Details" pane on the right, the buttons along the bottom.
    /// Host hooks, set before the form is shown:
    ///  - BackupFiles: the backup data to show (Models.Resources.BackupFilesData). Edits go straight to this object;
    ///    BackupFilesChanged is raised after each change so the host can save it.
    ///  - Categories: used to show the game title for a category id (falls back to the id).
    ///  - FileTransfer: the FTP boundary for Backup File and Restore File (default: a stub that fails with a message).
    ///  - IsConsoleConnected: enables Backup File and Restore File.
    /// </summary>
    public class BackupFilesManager : Form
    {
        private readonly ListView _listBackups;
        private readonly Button _buttonEdit;
        private readonly Button _buttonDelete;
        private readonly Button _buttonDeleteAll;
        private readonly Button _buttonBackupFile;
        private readonly Button _buttonRestoreFile;
        private readonly Panel _detailsPanel;
        private readonly Label _headerFileDetails;
        private readonly Label _headerTitle;
        private readonly Label _headerFileName;
        private readonly Label _headerFileSize;
        private readonly Label _headerCreatedOn;
        private readonly Label _headerLocalPath;
        private readonly Label _headerInstallPath;
        private readonly Label _valueTitle;
        private readonly Label _valueFileName;
        private readonly Label _valueFileSize;
        private readonly Label _valueCreatedOn;
        private readonly Label _valueLocalPath;
        private readonly Label _valueInstallPath;

        public BackupFilesManager()
        {
            // Old designer (BackupFilesManager.Designer.cs:470-490): sizable, not maximisable, client 944 x 461, no status bar.
            ToolFormSupport.ConfigureForm(this, true);
            MaximizeBox = false;

            int h = Font.Height;
            int pad = h / 2;

            _listBackups = new ListView
            {
                Dock = DockStyle.Fill,
                View = View.Details,
                FullRowSelect = true,
                MultiSelect = false,
                HideSelection = false,
                Margin = Padding.Empty
            };
            // Old grid columns: Game Title, File Name, File Size, Created On (designer lines 108-158, widths 200/200/125/125 from BackupFilesManager.cs:64-67).
            _listBackups.Columns.Add("Game Title", h * 10);
            _listBackups.Columns.Add("File Name", h * 10);
            _listBackups.Columns.Add("File Size", h * 6);
            _listBackups.Columns.Add("Created On", h * 6);

            // Details pane: old PanelFileDetails (602,12), 330 wide. Heading "File Details", then a bold header and value under each field (designer lines 167-376).
            _headerFileDetails = NewBoldLabel(pad);
            _headerFileDetails.Font = new Font(Font.FontFamily, Font.Size * 1.05F, FontStyle.Bold);
            _headerFileDetails.Text = "File Details";
            _headerTitle = NewBoldLabel(pad);
            _headerFileName = NewBoldLabel(pad);
            _headerFileSize = NewBoldLabel(pad);
            _headerCreatedOn = NewBoldLabel(pad);
            _headerLocalPath = NewBoldLabel(pad);
            _headerInstallPath = NewBoldLabel(pad);
            _valueTitle = NewValueLabel(h);
            _valueFileName = NewValueLabel(h);
            _valueFileSize = NewValueLabel(h);
            _valueCreatedOn = NewValueLabel(h);
            _valueLocalPath = NewValueLabel(h);
            _valueInstallPath = NewValueLabel(h);

            TableLayoutPanel details = ToolFormSupport.NewTable(new ColumnStyle(SizeType.Percent, 100F));
            details.Padding = new Padding(pad, 0, pad, 0);
            ToolFormSupport.AddFullRow(details, _headerFileDetails, false);
            AddDetailField(details, _headerTitle, _valueTitle);
            AddDetailField(details, _headerFileName, _valueFileName);
            AddDetailField(details, _headerFileSize, _valueFileSize);
            AddDetailField(details, _headerCreatedOn, _valueCreatedOn);
            AddDetailField(details, _headerLocalPath, _valueLocalPath);
            AddDetailField(details, _headerInstallPath, _valueInstallPath);

            _detailsPanel = new Panel { Dock = DockStyle.Fill, Margin = Padding.Empty };
            _detailsPanel.Controls.Add(details);

            // Old button order (x position): Edit, Delete, Delete All, Restore File, Backup File.
            _buttonEdit = ToolFormSupport.NewButton(this, 7);
            _buttonDelete = ToolFormSupport.NewButton(this, 7);
            _buttonDeleteAll = ToolFormSupport.NewButton(this, 7);
            _buttonRestoreFile = ToolFormSupport.NewButton(this, 7);
            _buttonBackupFile = ToolFormSupport.NewButton(this, 7);
            _buttonBackupFile.Margin = Padding.Empty;

            // Old grid (590 wide) and details pane (330 wide) share the top row; the buttons span the bottom row.
            TableLayoutPanel root = ToolFormSupport.NewTable(new ColumnStyle(SizeType.Percent, 64F), new ColumnStyle(SizeType.Percent, 36F));
            root.Padding = new Padding(pad);
            root.AutoSize = false;
            root.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));
            root.RowCount = root.RowStyles.Count;
            root.Controls.Add(_listBackups, 0, 0);
            root.Controls.Add(_detailsPanel, 1, 0);
            ToolFormSupport.AddFullRow(root, ToolFormSupport.FlowRow(_buttonEdit, _buttonDelete, _buttonDeleteAll, _buttonRestoreFile, _buttonBackupFile), false);

            Controls.Add(root);

            _listBackups.SelectedIndexChanged += ListBackups_SelectedIndexChanged;
            _buttonEdit.Click += ButtonEdit_Click;
            _buttonDelete.Click += ButtonDelete_Click;
            _buttonDeleteAll.Click += ButtonDeleteAll_Click;
            _buttonBackupFile.Click += ButtonBackupFile_Click;
            _buttonRestoreFile.Click += ButtonRestoreFile_Click;

            ApplyLanguage();
            UpdateButtons();

            // Fixed client size from the old designer (944 x 461). UNVERIFIED: needs a screenshot compare on the builder.
            ClientSize = new Size(944, 461);
        }

        /// <summary>
        /// Localisation source for the texts. Null (the default) shows the English texts. Set it before the form is shown.
        /// </summary>
        public ResourceManager Language { get; set; }

        /// <summary>
        /// Settings source (UseFormattedFileSizes). Defaults to the app host settings.
        /// </summary>
        public SettingsData Settings { get; set; } = AppHost.Settings;

        /// <summary>
        /// The backups to show and edit. Set it before the form is shown.
        /// </summary>
        public BackupFilesData BackupFiles { get; set; } = new BackupFilesData();

        /// <summary>
        /// Category data used to turn a category id into a game title. Null shows the id.
        /// </summary>
        public CategoriesData Categories { get; set; }

        /// <summary>
        /// FTP boundary used by Backup File and Restore File.
        /// </summary>
        public IPs3FileTransfer FileTransfer { get; set; } = new UnavailablePs3FileTransfer();

        /// <summary>
        /// Whether a console is connected now. Backup File and Restore File are only enabled when this returns true.
        /// </summary>
        public Func<bool> IsConsoleConnected { get; set; } = () => false;

        /// <summary>
        /// Raised after the backup list was changed (edit, delete, delete all). The host can save BackupFilesData then.
        /// </summary>
        public event EventHandler BackupFilesChanged;

        private Label NewBoldLabel(int pad)
        {
            return new Label
            {
                AutoSize = true,
                Anchor = AnchorStyles.Left,
                UseMnemonic = false,
                Font = new Font(Font, FontStyle.Bold),
                Margin = new Padding(0, pad / 2, 0, 0)
            };
        }

        private Label NewValueLabel(int h)
        {
            // Long paths wrap inside the pane (old LabelControl AutoSizeMode Vertical).
            return new Label
            {
                AutoSize = true,
                Anchor = AnchorStyles.Left,
                UseMnemonic = false,
                MaximumSize = new Size(h * 16, 0),
                Margin = new Padding(0, 0, 0, h / 2),
                Text = "-"
            };
        }

        private static void AddDetailField(TableLayoutPanel details, Label header, Label value)
        {
            ToolFormSupport.AddFullRow(details, header, false);
            ToolFormSupport.AddFullRow(details, value, false);
        }

        protected override void OnLoad(EventArgs e)
        {
            base.OnLoad(e);
            ApplyLanguage();
            LoadBackupFiles();
        }

        private string Text_(string key, string fallback)
        {
            return ToolFormSupport.Lookup(Language, key, fallback);
        }

        private void ApplyLanguage()
        {
            Text = Text_("BACKUP_FILES_MANAGER", "Backup Files Manager");

            _listBackups.Columns[0].Text = Text_("LABEL_GAME_TITLE", "Game Title");
            _listBackups.Columns[1].Text = Text_("LABEL_FILE_NAME", "File Name");
            _listBackups.Columns[2].Text = Text_("LABEL_FILE_SIZE", "File Size");
            _listBackups.Columns[3].Text = Text_("LABEL_CREATED_ON", "Created On");

            // Old detail headers are the bare names, with no colon (designer lines 220-362).
            _headerTitle.Text = _listBackups.Columns[0].Text;
            _headerFileName.Text = _listBackups.Columns[1].Text;
            _headerFileSize.Text = _listBackups.Columns[2].Text;
            _headerCreatedOn.Text = _listBackups.Columns[3].Text;
            _headerLocalPath.Text = Text_("LABEL_LOCAL_PATH", "Local Path");
            _headerInstallPath.Text = Text_("LABEL_INSTALL_PATH", "Install Path");

            _buttonEdit.Text = Text_("LABEL_EDIT", "Edit");
            _buttonDelete.Text = Text_("LABEL_DELETE", "Delete");
            _buttonDeleteAll.Text = Text_("LABEL_DELETE_ALL", "Delete All");
            _buttonBackupFile.Text = Text_("LABEL_BACKUP_FILE", "Backup File");
            _buttonRestoreFile.Text = Text_("LABEL_RESTORE_FILE", "Restore File");
        }

        private string CategoryTitle(string categoryId)
        {
            if (Categories == null)
            {
                return categoryId;
            }

            try
            {
                return Categories.GetCategoryById(categoryId).Title;
            }
            catch (Exception)
            {
                // GetCategoryById throws for an id it does not know; show the id instead.
                return categoryId;
            }
        }

        private string SizeText(BackupFile backupFile)
        {
            bool exists = File.Exists(backupFile.LocalPath);
            long bytes = exists ? new FileInfo(backupFile.LocalPath).Length : 0;
            return Ps3ToolText.BackupSizeText(exists, bytes, Settings.UseFormattedFileSizes, Text_("LABEL_BYTES", "Bytes"));
        }

        private BackupFile Selected()
        {
            if (_listBackups.SelectedItems.Count == 0)
            {
                return null;
            }

            return _listBackups.SelectedItems[0].Tag as BackupFile;
        }

        private void LoadBackupFiles()
        {
            BackupFile keep = Selected();

            _listBackups.BeginUpdate();
            _listBackups.Items.Clear();

            foreach (BackupFile backupFile in BackupFiles.BackupFiles)
            {
                ListViewItem item = new ListViewItem(CategoryTitle(backupFile.CategoryId));
                item.SubItems.Add(backupFile.FileName);
                item.SubItems.Add(SizeText(backupFile));
                item.SubItems.Add(Ps3ToolText.CreatedOnText(backupFile.CreatedDate));
                item.Tag = backupFile;
                _listBackups.Items.Add(item);

                if (ReferenceEquals(backupFile, keep))
                {
                    item.Selected = true;
                }
            }

            _listBackups.EndUpdate();

            ShowDetails(Selected());
            UpdateButtons();
        }

        private void ShowDetails(BackupFile backupFile)
        {
            if (backupFile == null)
            {
                _valueTitle.Text = "-";
                _valueFileName.Text = "-";
                _valueFileSize.Text = "-";
                _valueCreatedOn.Text = "-";
                _valueLocalPath.Text = "-";
                _valueInstallPath.Text = "-";
                return;
            }

            _valueTitle.Text = CategoryTitle(backupFile.CategoryId);
            _valueFileName.Text = backupFile.FileName;
            _valueFileSize.Text = SizeText(backupFile);
            _valueCreatedOn.Text = Ps3ToolText.CreatedOnText(backupFile.CreatedDate);
            _valueLocalPath.Text = backupFile.LocalPath;
            _valueInstallPath.Text = backupFile.InstallPath;
        }

        private void UpdateButtons()
        {
            bool hasSelection = _listBackups.SelectedItems.Count > 0;
            bool connected = IsConsoleConnected != null && IsConsoleConnected();

            _buttonEdit.Enabled = hasSelection;
            _buttonDelete.Enabled = hasSelection;
            _buttonDeleteAll.Enabled = hasSelection;
            _buttonBackupFile.Enabled = hasSelection && connected;
            _buttonRestoreFile.Enabled = hasSelection && connected;
        }

        private void ListBackups_SelectedIndexChanged(object sender, EventArgs e)
        {
            BackupFile selected = Selected();
            ShowDetails(selected);
            UpdateButtons();

            // Old BackupFilesManager.cs:93-96: a missing local file is announced with a message box when it is selected.
            if (selected != null && !File.Exists(selected.LocalPath))
            {
                ToolFormSupport.ShowWarning(this, "No Local File", Ps3ToolText.MissingLocalFileWarning(selected.FileName, CategoryTitle(selected.CategoryId), selected.LocalPath));
            }
        }

        private void RaiseChanged()
        {
            EventHandler handler = BackupFilesChanged;

            if (handler != null)
            {
                handler(this, EventArgs.Empty);
            }
        }

        private void ButtonEdit_Click(object sender, EventArgs e)
        {
            BackupFile selected = Selected();

            if (selected == null)
            {
                return;
            }

            int index = BackupFiles.BackupFiles.IndexOf(selected);

            using (BackupFileDialog dialog = new BackupFileDialog())
            {
                dialog.FileName = selected.FileName;
                dialog.CategoryId = selected.CategoryId;
                dialog.InstallPath = selected.InstallPath;
                dialog.LocalPath = selected.LocalPath;

                if (dialog.ShowDialog(this) != DialogResult.OK)
                {
                    return;
                }

                BackupFile updated = new BackupFile
                {
                    Platform = selected.Platform,
                    CategoryId = dialog.CategoryId,
                    FileName = dialog.FileName,
                    LocalPath = dialog.LocalPath,
                    InstallPath = dialog.InstallPath,
                    CreatedDate = selected.CreatedDate
                };

                BackupFiles.UpdateBackupFile(index, updated);
            }

            LoadBackupFiles();
            RaiseChanged();
        }

        private void ButtonDelete_Click(object sender, EventArgs e)
        {
            BackupFile selected = Selected();

            if (selected == null)
            {
                return;
            }

            if (ToolFormSupport.Confirm(this, Text_("CONFIRM_DELETE", "Confirm Delete"), Text_("CONFIRM_DELETE_ITEM", "Do you really want to delete the selected item?")))
            {
                BackupFiles.BackupFiles.Remove(selected);
                LoadBackupFiles();
                RaiseChanged();
            }
        }

        private void ButtonDeleteAll_Click(object sender, EventArgs e)
        {
            if (ToolFormSupport.Confirm(this, Text_("CONFIRM_DELETE_ALL", "Confirm Delete All"), Text_("CONFIRM_DELETE_ALL_ITEMS", "Do you really want to delete all of these items?")))
            {
                BackupFiles.BackupFiles.Clear();
                LoadBackupFiles();
                RaiseChanged();
            }
        }

        private async void ButtonBackupFile_Click(object sender, EventArgs e)
        {
            BackupFile selected = Selected();

            if (selected == null)
            {
                return;
            }

            try
            {
                string folder = Path.GetDirectoryName(selected.LocalPath);

                if (!string.IsNullOrEmpty(folder))
                {
                    Directory.CreateDirectory(folder);
                }

                await FileTransfer.DownloadFileAsync(selected.LocalPath, selected.InstallPath);

                ToolFormSupport.ShowInfo(this, Text_("SUCCESS", "Success"), Ps3ToolText.BackupSuccessText(selected.FileName, selected.InstallPath));
                LoadBackupFiles();
            }
            catch (Exception ex)
            {
                ToolFormSupport.LogError(ex, "Unable to backup game file. Error: " + ex.Message);
                ToolFormSupport.ShowError(this, Text_("ERROR", "Error"), Ps3ToolText.BackupFailedText());
            }
        }

        private async void ButtonRestoreFile_Click(object sender, EventArgs e)
        {
            BackupFile selected = Selected();

            if (selected == null)
            {
                return;
            }

            try
            {
                if (!File.Exists(selected.LocalPath))
                {
                    ToolFormSupport.ShowError(this, "No File Found", "This file backup doesn't exist on your computer. If your game doesn't have mods installed, then I would suggest you backup the original files.");
                    return;
                }

                await FileTransfer.UploadFileAsync(selected.LocalPath, selected.InstallPath);

                ToolFormSupport.ShowInfo(this, Text_("SUCCESS", "Success"), Ps3ToolText.RestoreSuccessText(selected.FileName, selected.InstallPath));
            }
            catch (Exception ex)
            {
                ToolFormSupport.LogError(ex, "There was an issue attempting to restore file.");
                ToolFormSupport.ShowError(this, Text_("ERROR", "Error"), Ps3ToolText.RestoreFailedText());
            }
        }
    }
}
