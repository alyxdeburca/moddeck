using ArisenStudio.Extensions;
using ArisenStudio.Models.Resources;
using ArisenStudio.Runtime;
using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Resources;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace ArisenStudio.Forms.Tools.PS3
{
    /// <summary>
    /// Lists the .pkg files in the package folder on the PS3, and installs (uploads), downloads or deletes them.
    /// Stock WinForms port of the old DevExpress PackageFilesManager form (the old grid is a ListView here).
    /// Host hooks, set before the form is shown:
    ///  - FileTransfer: the FTP boundary (default: a stub that fails with a message, which closes the form).
    ///  - Settings: PackageInstallPathPS3 is the console folder, UseRelativeTimes and UseFormattedFileSizes set the
    ///    column text, PathDownloads is the local folder for Download File.
    /// </summary>
    public class PackageFilesManager : Form
    {
        private readonly ListView _listPackages;
        private readonly Button _buttonInstall;
        private readonly Button _buttonDownload;
        private readonly Button _buttonDelete;
        private readonly Button _buttonDeleteAll;
        private readonly ToolStripStatusLabel _status;

        private readonly List<Ps3FileEntry> _packageFiles = new List<Ps3FileEntry>();

        public PackageFilesManager()
        {
            // Old designer (PackageFilesManager.Designer.cs:301-324): FixedDialog, client 630 x 377, status bar starts at "Idle".
            ToolFormSupport.ConfigureForm(this, false);

            int h = Font.Height;
            int pad = h / 2;

            _listPackages = new ListView
            {
                Dock = DockStyle.Fill,
                View = View.Details,
                FullRowSelect = true,
                MultiSelect = false,
                HideSelection = false,
                Margin = new Padding(0, 0, 0, pad)
            };
            _listPackages.Columns.Add("File Name", h * 22);
            _listPackages.Columns.Add("Modified Date", h * 9);
            _listPackages.Columns.Add("File Size", h * 9);

            // CI run 11: the empty list showed no column headers (dark on dark). The same owner-drawn dark header and rows as the
            // GameRegions and GameUpdatesFinder lists.
            DarkListRows.Attach(_listPackages);

            _buttonInstall = ToolFormSupport.NewButton(this, 8);
            _buttonDownload = ToolFormSupport.NewButton(this, 8);
            _buttonDelete = ToolFormSupport.NewButton(this, 8);
            _buttonDeleteAll = ToolFormSupport.NewButton(this, 8);
            _buttonDeleteAll.Margin = Padding.Empty;
            _buttonDownload.Enabled = false;
            _buttonDelete.Enabled = false;
            _buttonDeleteAll.Enabled = false;

            TableLayoutPanel root = ToolFormSupport.NewTable(new ColumnStyle(SizeType.Percent, 100F));
            root.Padding = new Padding(pad);
            root.AutoSize = false;
            ToolFormSupport.AddFullRow(root, _listPackages, true);
            ToolFormSupport.AddFullRow(root, ToolFormSupport.FlowRow(_buttonInstall, _buttonDownload, _buttonDelete, _buttonDeleteAll), false);

            Controls.Add(root);
            _status = ToolFormSupport.AddStatusBar(this);
            _status.Text = "Idle"; // old LabelStatus.Caption = "Idle" (designer line 251)

            _listPackages.SelectedIndexChanged += ListPackages_SelectedIndexChanged;
            _buttonInstall.Click += ButtonInstall_Click;
            _buttonDownload.Click += ButtonDownload_Click;
            _buttonDelete.Click += ButtonDelete_Click;
            _buttonDeleteAll.Click += ButtonDeleteAll_Click;

            ApplyLanguage();

            // Fixed client size from the old designer (630 x 377). UNVERIFIED: needs a screenshot compare on the builder.
            ClientSize = new Size(630, 377);
        }

        /// <summary>
        /// Localisation source for the texts. Null (the default) shows the English texts. Set it before the form is shown.
        /// </summary>
        public ResourceManager Language { get; set; }

        /// <summary>
        /// Settings source. Defaults to the app host settings.
        /// </summary>
        public SettingsData Settings { get; set; } = AppHost.Settings;

        /// <summary>
        /// FTP boundary used to list, upload, download and delete package files.
        /// </summary>
        public IPs3FileTransfer FileTransfer { get; set; } = new UnavailablePs3FileTransfer();

        private string Text_(string key, string fallback)
        {
            return ToolFormSupport.Lookup(Language, key, fallback);
        }

        /// <summary>
        /// Console folder with a single trailing slash (the setting is "/dev_hdd0/packages/" by default).
        /// </summary>
        private string PackageFolder
        {
            get { return Settings.PackageInstallPathPS3.TrimEnd('/') + "/"; }
        }

        private void ApplyLanguage()
        {
            // Key in the old code is PACKAGE_FILES_MANAGER, which en_US.resx does not define; the old designer text (with its typo) is the fallback.
            Text = Text_("PACKAGE_FILES_MANAGER", "Package File Manger");

            _listPackages.Columns[0].Text = Text_("LABEL_FILE_NAME", "File Name");
            _listPackages.Columns[1].Text = Text_("LABEL_MODIFIED_DATE", "Modified Date");
            _listPackages.Columns[2].Text = Text_("LABEL_FILE_SIZE", "File Size");

            _buttonInstall.Text = Text_("LABEL_INSTALL_FILE", "Install File");
            _buttonDownload.Text = Text_("LABEL_DOWNLOAD_FILE", "Download File");
            _buttonDelete.Text = Text_("LABEL_DELETE", "Delete");
            _buttonDeleteAll.Text = Text_("LABEL_DELETE_ALL", "Delete All");
        }

        protected override void OnLoad(EventArgs e)
        {
            base.OnLoad(e);
            ApplyLanguage();
        }

        protected override async void OnShown(EventArgs e)
        {
            base.OnShown(e);
            await LoadPackagesAsync();
        }

        private async Task LoadPackagesAsync()
        {
            try
            {
                SetStatus("Fetching listing...");
                UseWaitCursor = true;

                IList<Ps3FileEntry> entries = await FileTransfer.ListFilesAsync(PackageFolder);

                _packageFiles.Clear();

                foreach (Ps3FileEntry entry in entries)
                {
                    if (!entry.IsDirectory && entry.Name != null && entry.Name.EndsWith(".pkg", StringComparison.OrdinalIgnoreCase))
                    {
                        _packageFiles.Add(entry);
                    }
                }

                _listPackages.BeginUpdate();
                _listPackages.Items.Clear();

                foreach (Ps3FileEntry package in _packageFiles)
                {
                    ListViewItem item = new ListViewItem(package.Name);
                    item.SubItems.Add(ToolFormSupport.FormatDate(package.Modified, Settings.UseRelativeTimes));
                    item.SubItems.Add(ToolFormSupport.FormatBytes(package.Size, Settings.UseFormattedFileSizes, Text_("LABEL_BYTES", "Bytes")));
                    item.Tag = package;
                    _listPackages.Items.Add(item);
                }

                _listPackages.EndUpdate();

                UpdateButtons();
                SetStatus(Text_("FETCHED_LISTING", "Successfully fetched directory listing."));
            }
            catch (Exception ex)
            {
                _buttonInstall.Enabled = false;
                _buttonDownload.Enabled = false;
                _buttonDelete.Enabled = false;
                _buttonDeleteAll.Enabled = false;

                ToolFormSupport.LogError(ex, "Unable to fetch the package listing of " + PackageFolder);
                SetStatus(Text_("FETCH_LISTING_FAILED", "Unable to fetch the listing of") + " " + PackageFolder);
                ToolFormSupport.ShowErrorAndClose(this, Text_("ERROR", "Error"), string.Format(Text_("FETCHING_LISTING_ERROR", "Unable to fetch directory listing for path: {0} - Error: {1}"), PackageFolder, ex.Message));
            }
            finally
            {
                UseWaitCursor = false;
            }
        }

        private Ps3FileEntry Selected()
        {
            if (_listPackages.SelectedItems.Count == 0)
            {
                return null;
            }

            return _listPackages.SelectedItems[0].Tag as Ps3FileEntry;
        }

        private void UpdateButtons()
        {
            bool hasSelection = _listPackages.SelectedItems.Count > 0;
            _buttonDownload.Enabled = hasSelection;
            _buttonDelete.Enabled = hasSelection;
            _buttonDeleteAll.Enabled = _listPackages.Items.Count > 0;
        }

        private void ListPackages_SelectedIndexChanged(object sender, EventArgs e)
        {
            UpdateButtons();
        }

        private async void ButtonInstall_Click(object sender, EventArgs e)
        {
            string localFilePath;

            using (OpenFileDialog dialog = new OpenFileDialog())
            {
                dialog.Title = "Package File";
                dialog.Filter = "PKG Files (*.pkg)|*.pkg|All Files (*.*)|*.*";

                if (dialog.ShowDialog(this) != DialogResult.OK)
                {
                    return;
                }

                localFilePath = dialog.FileName;
            }

            try
            {
                string fileName = Path.GetFileName(localFilePath);

                // D-85: a blank package name is refused before anything is sent. Text: old en_US FILE_NAME_EMPTY.
                if (ArisenStudio.Services.Extra.NameRefusalRules.IsBlankPackageName(fileName))
                {
                    ToolFormSupport.ShowWarning(this, "Package File", Text_("FILE_NAME_EMPTY", "The file name can't be empty."));
                    return;
                }

                string installFilePath = PackageFolder + fileName;

                if (await FileTransfer.FileExistsAsync(installFilePath))
                {
                    // D-226: the text goes through the resource lookup (English fallback, as the old code had it in English).
                    ToolFormSupport.ShowWarning(this, Text_("PACKAGE_FILE_EXISTS_TITLE", "Package File Exists"), Text_("PACKAGE_FILE_EXISTS", "Package file with this name already exists on your console."));
                    return;
                }

                SetStatus("Installing file: " + fileName);
                await FileTransfer.UploadFileAsync(localFilePath, installFilePath);
                SetStatus("Successfully installed file.");
                await LoadPackagesAsync();
            }
            catch (Exception ex)
            {
                ToolFormSupport.LogError(ex, "Unable to install the package file.");
                ToolFormSupport.ShowError(this, Text_("ERROR", "Error"), string.Format(Text_("PACKAGE_FILE_INSTALL_ERROR", "Unable to install the package file. Error: {0}"), ex.Message));
            }
        }

        private async void ButtonDelete_Click(object sender, EventArgs e)
        {
            Ps3FileEntry selected = Selected();

            if (selected == null)
            {
                return;
            }

            if (!ToolFormSupport.Confirm(this, Text_("CONFIRM_DELETE", "Confirm Delete"), Text_("CONFIRM_DELETE_PACKAGE_FILE", "Do you really want to delete the selected package file from your console?")))
            {
                return;
            }

            try
            {
                SetStatus("Deleting file: " + selected.Name);
                await FileTransfer.DeleteFileAsync(PackageFolder + selected.Name);
                SetStatus("Successfully deleted file.");
                await LoadPackagesAsync();
            }
            catch (Exception ex)
            {
                ToolFormSupport.LogError(ex, "Unable to delete the package file.");
                ToolFormSupport.ShowError(this, Text_("ERROR", "Error"), string.Format(Text_("PACKAGE_FILE_DELETE_ERROR", "Unable to delete the package file. Error: {0}"), ex.Message));
            }
        }

        private async void ButtonDeleteAll_Click(object sender, EventArgs e)
        {
            if (!ToolFormSupport.Confirm(this, Text_("CONFIRM_DELETE_ALL", "Confirm Delete All"), Text_("CONFIRM_DELETE_ALL_PACKAGE_FILES", "Do you really want to delete all package files from your console?")))
            {
                return;
            }

            try
            {
                foreach (Ps3FileEntry package in new List<Ps3FileEntry>(_packageFiles))
                {
                    SetStatus("Deleting file: " + package.Name);
                    await FileTransfer.DeleteFileAsync(PackageFolder + package.Name);
                }

                SetStatus("Successfully deleted package files.");
                await LoadPackagesAsync();
            }
            catch (Exception ex)
            {
                ToolFormSupport.LogError(ex, "Unable to delete the package files.");
                ToolFormSupport.ShowError(this, Text_("ERROR", "Error"), string.Format(Text_("PACKAGE_FILE_DELETE_ALL_ERROR", "Unable to delete the package files. Error: {0}"), ex.Message));
                await LoadPackagesAsync();
            }
        }

        private async void ButtonDownload_Click(object sender, EventArgs e)
        {
            Ps3FileEntry selected = Selected();

            if (selected == null)
            {
                return;
            }

            try
            {
                string folder = Settings.PathDownloads.GetFullPath(Settings.PathAppData); // old PackageFilesManager.cs:192 (same argument)

                if (string.IsNullOrWhiteSpace(folder))
                {
                    return;
                }

                Directory.CreateDirectory(folder);

                string localFile = Path.Combine(folder, selected.Name);

                SetStatus("Downloading file: " + selected.Name);
                await FileTransfer.DownloadFileAsync(localFile, PackageFolder + selected.Name);
                SetStatus("Successfully downloaded file.");
            }
            catch (Exception ex)
            {
                ToolFormSupport.LogError(ex, "Unable to download the package file.");
                ToolFormSupport.ShowError(this, Text_("ERROR", "Error"), string.Format(Text_("PACKAGE_FILE_DOWNLOAD_ERROR", "Unable to download the package file. Error: {0}"), ex.Message));
            }
        }

        private void SetStatus(string text)
        {
            ToolFormSupport.SetStatusText(this, _status, text);
        }
    }
}
