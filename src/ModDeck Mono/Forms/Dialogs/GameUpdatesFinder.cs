using ArisenStudio.Controls;
using ArisenStudio.Extensions;
using ArisenStudio.Localization;
using ArisenStudio.Models.GameData.PS3;
using ArisenStudio.Io;
using ArisenStudio.Runtime;
using ArisenStudio.Services.Extra;
using Humanizer;
using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Resources;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Windows.Forms;
using DarkSkin = ArisenStudio.Controls.OldDarkSkin;

namespace ArisenStudio.Forms.Tools.PS3
{
    /// <summary>
    /// Dark rows and header for a ListView, painted by the dialog (owner draw). The old grid was a DevExpress GridView with a
    /// bold 9.25pt header (GameUpdatesFinder.Designer.cs:122-123) and dark rows; the stock ListView draws the system blue
    /// selection. Shared by GameUpdatesFinder and GameRegions. Colours come from the shared skin. Revert: do not call Attach.
    /// </summary>
    internal static class DarkListRows
    {
        private const int TextPadding = 4;

        /// <summary>
        /// Switches the list to owner draw and paints its header and rows with the skin colours.
        /// </summary>
        public static void Attach(ListView list)
        {
            if (list == null)
            {
                return;
            }

            list.OwnerDraw = true;
            list.DrawColumnHeader += DrawHeader;
            list.DrawItem += DrawRow;
            list.DrawSubItem += DrawCell;
        }

        private static void DrawHeader(object sender, DrawListViewColumnHeaderEventArgs e)
        {
            using (SolidBrush back = new SolidBrush(DarkSkin.Panel))
            {
                e.Graphics.FillRectangle(back, e.Bounds);
            }

            using (Pen line = new Pen(DarkSkin.Border))
            {
                e.Graphics.DrawLine(line, e.Bounds.Left, e.Bounds.Bottom - 1, e.Bounds.Right, e.Bounds.Bottom - 1);
            }

            Font baseFont = e.Font ?? SystemFonts.MessageBoxFont;
            using (Font bold = new Font(baseFont, FontStyle.Bold))
            {
                Rectangle text = new Rectangle(e.Bounds.X + TextPadding, e.Bounds.Y, Math.Max(0, e.Bounds.Width - 2 * TextPadding), e.Bounds.Height);
                TextRenderer.DrawText(e.Graphics, e.Header.Text, bold, text, DarkSkin.Text,
                    TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
            }
        }

        private static void DrawRow(object sender, DrawListViewItemEventArgs e)
        {
            // The cells are drawn in DrawCell; this only clears the whole row first.
            FillBack(e.Graphics, e.Bounds, e.Item.Selected);
        }

        private static void DrawCell(object sender, DrawListViewSubItemEventArgs e)
        {
            FillBack(e.Graphics, e.Bounds, e.Item.Selected);

            ListView list = sender as ListView;
            Font font = list != null ? list.Font : SystemFonts.MessageBoxFont;
            Rectangle text = new Rectangle(e.Bounds.X + TextPadding, e.Bounds.Y, Math.Max(0, e.Bounds.Width - 2 * TextPadding), e.Bounds.Height);
            TextRenderer.DrawText(e.Graphics, e.SubItem.Text, font, text, DarkSkin.Text,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
        }

        private static void FillBack(Graphics graphics, Rectangle bounds, bool selected)
        {
            using (SolidBrush back = new SolidBrush(selected ? DarkSkin.Selection : DarkSkin.Input))
            {
                graphics.FillRectangle(back, bounds);
            }
        }
    }

    /// <summary>
    /// Searches the Sony update server for the updates of a PS3 title ID, and downloads or copies the selected update.
    /// Stock WinForms port of the old DevExpress GameUpdatesFinder form (Forms/Tools/PS3/GameUpdatesFinder.Designer.cs).
    /// The positions and client size (644x413) are the old designer's. The grid is a ListView.
    /// Installing to the console needs two host hooks: IsConsoleConnected and UploadFile. While either is null, or the probe returns false, Install is disabled.
    /// Set Language before the dialog is shown when localised texts are wanted; otherwise the English texts are used.
    /// </summary>
    internal class GameUpdatesFinder : Form
    {
        private readonly Label _labelTitleId;
        private readonly TextBox _textBoxTitleId;
        private readonly Button _buttonSearch;
        private readonly Label _labelHeaderTitle;
        private readonly Label _labelTitle;
        private readonly ListView _listUpdates;
        private readonly ColumnHeader _columnFileName;
        private readonly ColumnHeader _columnVersion;
        private readonly ColumnHeader _columnSize;
        private readonly ColumnHeader _columnMinFirmware;
        private readonly Button _buttonInstall;
        private readonly Button _buttonDownload;
        private readonly Button _buttonCopyUrl;
        private readonly Button _buttonCopySha1;
        private readonly Label _labelStatus;

        private bool _busy;

        public GameUpdatesFinder()
        {
            // Old designer: Font Segoe UI 9pt on the controls (GameUpdatesFinder.Designer.cs :84-216), AutoScaleMode.Dpi,
            // ClientSize 644x413 (:416), FixedDialog (:417), no dark skin on this form.
            Font = AppFonts.Create(9F, FontStyle.Regular);
            AutoScaleMode = AutoScaleMode.Dpi;
            ClientSize = new Size(644, 413);
            Text = "Game Updates Finder";
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;
            ShowIcon = false;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.CenterParent;

            // Header row: Title ID label at (12,16), text box (57,12) 100x24, Search (163,12) 67x24 (old panel at (12,12), offsets :96, :86).
            _labelTitleId = new Label
            {
                Location = new Point(12, 16),
                AutoSize = true,
                UseMnemonic = false,
                Text = "Title ID"
            };
            // The label is wider than the old 45 px gap at this font (CI screenshot ci-run11: the text box touched "Title ID"),
            // so the box and the Search button move right by the measured label width.
            int labelGap = Math.Max(4, Font.Height / 2);
            int titleIdBoxLeft = 12 + TextRenderer.MeasureText("Title ID", Font).Width + labelGap;
            _textBoxTitleId = new TextBox
            {
                Location = new Point(titleIdBoxLeft, 12),
                Size = new Size(100, 24),
                // Old: TextBoxTitleID.EditValue = "e.g. BLES01807" (Designer :95), a value, not a placeholder.
                Text = "e.g. BLES01807",
                TabIndex = 0
            };
            _buttonSearch = new Button
            {
                Location = new Point(titleIdBoxLeft + 100 + labelGap, 12),
                Size = new Size(67, 24),
                Text = "Search",
                TabIndex = 1
            };
            _buttonSearch.Click += ButtonSearch_Click;

            // Title row: "Title:" bold at (12,46), the title text at (43,46) (old panel at (12,42); :147-:153 and :31 offset).
            _labelHeaderTitle = new Label
            {
                Location = new Point(12, 46),
                AutoSize = true,
                UseMnemonic = false,
                Font = new Font(Font, FontStyle.Bold),
                Text = "Title:"
            };
            _labelTitle = new Label
            {
                Location = new Point(43, 46),
                AutoSize = true,
                UseMnemonic = false,
                Text = "-"
            };

            _columnFileName = new ColumnHeader { Text = "File Name", Width = Font.Height * 20 };
            _columnVersion = new ColumnHeader { Text = "Version", Width = 70 };
            _columnSize = new ColumnHeader { Text = "Size", Width = 100 };
            _columnMinFirmware = new ColumnHeader { Text = "Min. FW", Width = 60 };

            // Old: GridGameUpdates at (12,72) 620x273 (:111-115). Read-only, no filter, no indicator column (:121-137).
            _listUpdates = new ListView
            {
                Location = new Point(12, 72),
                Size = new Size(620, 273),
                Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right,
                View = View.Details,
                FullRowSelect = true,
                MultiSelect = false,
                HideSelection = false,
                HeaderStyle = ColumnHeaderStyle.Nonclickable,
                GridLines = false,
                // Old grid font: Segoe UI 9.25pt (GameUpdatesFinder.Designer.cs:110).
                Font = AppFonts.Create(9.25F, FontStyle.Regular),
                TabIndex = 2
            };
            _listUpdates.Columns.AddRange(new[] { _columnFileName, _columnVersion, _columnSize, _columnMinFirmware });
            DarkListRows.Attach(_listUpdates);
            _listUpdates.SelectedIndexChanged += ListUpdates_SelectedIndexChanged;
            _listUpdates.Resize += (s, e) => ResizeColumns();

            // Action row at y 351: Install (12,351) 79x24, Download (97,351) 102x24, Copy SHA1 (205,351) 156x24, Copy URL (367,351) 148x24
            // (old PanelButtons at (12,351); offsets :160, :177, :193, :209, :355).
            _buttonInstall = new Button
            {
                Location = new Point(12, 351),
                Size = new Size(79, 24),
                Anchor = AnchorStyles.Bottom | AnchorStyles.Left,
                Enabled = false,
                Text = "Install File",
                TabIndex = 3
            };
            _buttonInstall.Click += ButtonInstall_Click;
            _buttonDownload = new Button
            {
                Location = new Point(97, 351),
                Size = new Size(102, 24),
                Anchor = AnchorStyles.Bottom | AnchorStyles.Left,
                Enabled = false,
                Text = "Download File",
                TabIndex = 4
            };
            _buttonDownload.Click += ButtonDownload_Click;
            _buttonCopySha1 = new Button
            {
                Location = new Point(205, 351),
                // Widened: at this font "Copy SHA1 to Clipboard" was clipped to "Copy SHA1 to" in the CI screenshot (ci-run11).
                Size = new Size(190, 24),
                Anchor = AnchorStyles.Bottom | AnchorStyles.Right,
                Enabled = false,
                Text = "Copy SHA1 to Clipboard",
                TabIndex = 5
            };
            _buttonCopySha1.Click += ButtonCopySha1_Click;
            _buttonCopyUrl = new Button
            {
                Location = new Point(401, 351),
                Size = new Size(190, 24),
                Anchor = AnchorStyles.Bottom | AnchorStyles.Right,
                Enabled = false,
                Text = "Copy URL to Clipboard",
                TabIndex = 6
            };
            _buttonCopyUrl.Click += ButtonCopyUrl_Click;

            // Status text in the bottom bar (old bar at y 382, height 31; :315-:317).
            _labelStatus = new Label
            {
                Location = new Point(12, 388),
                Size = new Size(620, 16),
                Anchor = AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right,
                UseMnemonic = false,
                Text = "Idle"
            };

            Controls.Add(_labelTitleId);
            Controls.Add(_textBoxTitleId);
            Controls.Add(_buttonSearch);
            Controls.Add(_labelHeaderTitle);
            Controls.Add(_labelTitle);
            Controls.Add(_listUpdates);
            Controls.Add(_buttonInstall);
            Controls.Add(_buttonDownload);
            Controls.Add(_buttonCopySha1);
            Controls.Add(_buttonCopyUrl);
            Controls.Add(_labelStatus);
        }

        /// <summary>
        /// Localisation source for the dialog texts. Null (the default) shows the English texts.
        /// </summary>
        public ResourceManager Language { get; set; }

        /// <summary>
        /// Returns true when a PS3 console is connected. Null (the default) means no connection can be checked, so Install stays disabled.
        /// </summary>
        public Func<bool> IsConsoleConnected { get; set; }

        /// <summary>
        /// Uploads a local file to a remote console path. Null (the default) means no console writer is attached, so Install stays disabled.
        /// </summary>
        public Func<string, string, Task> UploadFile { get; set; }

        protected override void OnLoad(EventArgs e)
        {
            ApplyLanguage();
            ResizeColumns();
            UpdateActionState();
            base.OnLoad(e);
        }

        private void ApplyLanguage()
        {
            Text = Lookup("GAME_UPDATES_FINDER", "Game Updates Finder");
            _buttonSearch.Text = Lookup("LABEL_SEARCH", "Search");
            _labelTitleId.Text = Lookup("LABEL_TITLE_ID", "Title ID");
            _labelHeaderTitle.Text = Lookup("LABEL_TITLE", "Title") + ":";
            _buttonInstall.Text = Lookup("LABEL_INSTALL_FILE", "Install File");
            _buttonDownload.Text = Lookup("LABEL_DOWNLOAD_FILE", "Download File");
            _buttonCopySha1.Text = Lookup("LABEL_COPY_SHA1", "Copy SHA1 to Clipboard");
            _buttonCopyUrl.Text = Lookup("LABEL_COPY_URL", "Copy URL to Clipboard");
            _columnFileName.Text = Lookup("LABEL_FILE_NAME", "File Name");
            _columnVersion.Text = Lookup("LABEL_VERSION", "Version");
            _columnSize.Text = Lookup("LABEL_SIZE", "Size");
            _columnMinFirmware.Text = Lookup("LABEL_MIN_FW", "Min. FW");
            _labelStatus.Text = Lookup("IDLE", "Idle");
        }

        /// <summary>
        /// Keeps the File Name column filling the list width after the three fixed columns.
        /// </summary>
        private void ResizeColumns()
        {
            _columnFileName.Width = Math.Max(Font.Height * 8, _listUpdates.ClientSize.Width - _columnVersion.Width - _columnSize.Width - _columnMinFirmware.Width - 4);
        }

        private void ListUpdates_SelectedIndexChanged(object sender, EventArgs e)
        {
            UpdateActionState();
        }

        private Package SelectedPackage()
        {
            return _listUpdates.SelectedItems.Count > 0 ? _listUpdates.SelectedItems[0].Tag as Package : null;
        }

        /// <summary>
        /// Enables the row actions only when a row is selected and no operation is running. Install also needs the console hooks.
        /// </summary>
        private void UpdateActionState()
        {
            bool hasSelection = SelectedPackage() != null && !_busy;
            _buttonDownload.Enabled = hasSelection;
            _buttonCopyUrl.Enabled = hasSelection;
            _buttonCopySha1.Enabled = hasSelection;
            _buttonInstall.Enabled = hasSelection && IsConnected();
            _buttonSearch.Enabled = !_busy;
        }

        private bool IsConnected()
        {
            return UploadFile != null && IsConsoleConnected != null && IsConsoleConnected();
        }

        private void SetBusy(bool busy)
        {
            _busy = busy;
            UpdateActionState();
        }

        private void SetStatus(string text, Exception ex = null)
        {
            _labelStatus.Text = text;
            _labelStatus.Refresh();

            if (ex != null)
            {
                AppHost.Logger?.Invoke(ex, text);
            }
        }

        private void ButtonSearch_Click(object sender, EventArgs e)
        {
            if (string.IsNullOrWhiteSpace(_textBoxTitleId.Text))
            {
                ToolFormSupport.ShowWarning(this, Lookup("NO_INPUT", "No Input"), Lookup("YOU_MUST_ENTER_TITLE_ID", "You must enter a title ID."));
                return;
            }

            Cursor = Cursors.WaitCursor;
            try
            {
                SetStatus(Lookup("LABEL_SEARCHING", "Searching..."));

                TitlePatch gameUpdates = HttpExtensions.GetGameUpdatesFromTitleId(_textBoxTitleId.Text, AppHost.Logger);

                if (gameUpdates == null)
                {
                    _ = MessageBox.Show(this, Lookup("INVALID_TITLE_ID", "Invalid ID or cannot be found. Are you sure this is a valid PS3 Title ID?"), Lookup("ERROR", "Error"), MessageBoxButtons.OK, MessageBoxIcon.Error);
                    return;
                }

                _listUpdates.BeginUpdate();
                _listUpdates.Items.Clear();
                _labelTitle.Text = Regex.Replace(gameUpdates.Tag.Package.Last().Paramsfo.Title, @"\(.*?\)", string.Empty).Trim().Replace("Â®", "®");

                List<Package> packages = gameUpdates.Tag.Package;
                packages.Reverse();

                List<ListViewItem> rows = new List<ListViewItem>();
                foreach (Package update in packages)
                {
                    string size = AppHost.Settings.UseFormattedFileSizes
                        ? long.Parse(update.Size).Bytes().Humanize("#")
                        : update.Size + " " + Lookup("LABEL_BYTES", "Bytes");

                    string[] values =
                    {
                        Path.GetFileName(new Uri(update.Url).LocalPath),
                        update.Version.TrimStart('0'),
                        size,
                        update.Ps3SystemVer.TrimStart('0').Substring(0, update.Ps3SystemVer.Length - 3)
                    };
                    rows.Add(new ListViewItem(values) { Tag = update });
                }

                _listUpdates.Items.AddRange(rows.ToArray());
                _listUpdates.EndUpdate();

                if (_listUpdates.Items.Count > 0)
                {
                    _listUpdates.Items[0].Selected = true;
                }

                SetStatus(Lookup("LABEL_SEARCH_SUCCESS", "Successfully fetched items."));
            }
            catch (Exception ex)
            {
                _listUpdates.EndUpdate();
                SetStatus(string.Format(Lookup("ERROR_OCCURRED", "An error occurred: {0}"), ex.Message), ex);
                _ = MessageBox.Show(this, string.Format(Lookup("ERROR_OCCURRED", "An error occurred: {0}"), ex.Message), Lookup("ERROR", "Error"), MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
            finally
            {
                Cursor = Cursors.Default;
                UpdateActionState();
            }
        }

        private async void ButtonInstall_Click(object sender, EventArgs e)
        {
            Package update = SelectedPackage();
            if (update == null)
            {
                return;
            }

            if (!IsConnected())
            {
                _ = MessageBox.Show(this, Lookup("YOU_MUST_BE_CONNECTED_TO_USE_FEATURE", "You must be connected to your console to use this feature."), Lookup("NOT_CONNECTED", "Not Connected"));
                return;
            }

            string fileName = Path.GetFileName(update.Url);

            // D-170: the local file name must be one safe file name before anything is written to disk.
            if (!SafePath.IsSafeChildName(fileName))
            {
                SetStatus("The package file name is not safe, so nothing was downloaded.");
                return;
            }

            string localPath = SafePath.ChildPath(AppHost.Settings.PathDownloads.GetFullPath(AppHost.Settings.PathAppData), fileName);
            string remotePath = AppHost.Settings.PackageInstallPathPS3 + fileName;

            // D-169: the remote package path must pass ConsolePathGuard before anything is downloaded or uploaded.
            if (!ConsolePathGuard.IsSafeConsoleFilePath(remotePath))
            {
                SetStatus("The console path for this package is not safe, so nothing was downloaded.");
                return;
            }

            SetBusy(true);
            try
            {
                SetStatus(string.Format(Lookup("FILE_DOWNLOADING", "Downloading file: {0}"), fileName));
                bool downloaded = await HttpExtensions.DownloadFileAsync(update.Url, localPath);
                if (IsDisposed)
                {
                    return;
                }

                if (!downloaded)
                {
                    SetStatus("The download did not complete.");
                    return;
                }

                SetStatus(string.Format(Lookup("FILE_INSTALLING", "Installing file: {0}"), fileName));
                await UploadFile(localPath, remotePath);

                SetStatus(Lookup("FILE_INSTALL_SUCCESS", "Successfully installed file(s)."));
                _ = MessageBox.Show(this, Lookup("FILE_INSTALL_SUCCESS", "Successfully installed file(s)."), Lookup("SUCCESS", "Success"), MessageBoxButtons.OK, MessageBoxIcon.Information);
            }
            catch (Exception ex)
            {
                if (!IsDisposed)
                {
                    SetStatus(string.Format(Lookup("ERROR_OCCURRED", "An error occurred: {0}"), ex.Message), ex);
                    _ = MessageBox.Show(this, string.Format(Lookup("ERROR_OCCURRED", "An error occurred: {0}"), ex.Message), Lookup("ERROR", "Error"), MessageBoxButtons.OK, MessageBoxIcon.Error);
                }
            }
            finally
            {
                if (!IsDisposed)
                {
                    SetBusy(false);
                }
            }
        }

        private async void ButtonDownload_Click(object sender, EventArgs e)
        {
            Package update = SelectedPackage();
            if (update == null)
            {
                return;
            }

            string fileName = Path.GetFileName(update.Url);

            string folderPath;
            using (FolderBrowserDialog dialog = new FolderBrowserDialog { Description = Lookup("CHOOSE_FOLDER_LOCATION", "Choose a folder location") })
            {
                if (dialog.ShowDialog(this) != DialogResult.OK)
                {
                    return;
                }
                folderPath = dialog.SelectedPath;
            }

            SetBusy(true);
            try
            {
                SetStatus(string.Format(Lookup("FILE_DOWNLOADING", "Downloading file: {0}"), fileName));
                bool downloaded = await HttpExtensions.DownloadFileAsync(update.Url, Path.Combine(folderPath, fileName));
                if (IsDisposed)
                {
                    return;
                }

                if (!downloaded)
                {
                    SetStatus("The download did not complete.");
                    return;
                }

                SetStatus(Lookup("FILE_DOWNLOAD_SUCCESS", "Successfully downloaded file."));
                _ = MessageBox.Show(this, Lookup("FILE_DOWNLOAD_SUCCESS", "Successfully downloaded file."), Lookup("SUCCESS", "Success"), MessageBoxButtons.OK, MessageBoxIcon.Information);
            }
            catch (Exception ex)
            {
                if (!IsDisposed)
                {
                    SetStatus(string.Format(Lookup("ERROR_OCCURRED", "An error occurred: {0}"), ex.Message), ex);
                    _ = MessageBox.Show(this, string.Format(Lookup("ERROR_OCCURRED", "An error occurred: {0}"), ex.Message), Lookup("ERROR", "Error"), MessageBoxButtons.OK, MessageBoxIcon.Error);
                }
            }
            finally
            {
                if (!IsDisposed)
                {
                    SetBusy(false);
                }
            }
        }

        private void ButtonCopyUrl_Click(object sender, EventArgs e)
        {
            Package update = SelectedPackage();
            if (update == null || string.IsNullOrEmpty(update.Url))
            {
                return;
            }

            try
            {
                Clipboard.SetText(update.Url);
            }
            catch (Exception ex)
            {
                SetStatus(string.Format(Lookup("ERROR_OCCURRED", "An error occurred: {0}"), ex.Message), ex);
                return;
            }

            SetStatus(Lookup("COPIED_URL", "URL has been copied to clipboard."));
            _ = MessageBox.Show(this, Lookup("COPIED_URL", "URL has been copied to clipboard."), Lookup("LABEL_COPIED", "Copied"), MessageBoxButtons.OK, MessageBoxIcon.Information);
        }

        private void ButtonCopySha1_Click(object sender, EventArgs e)
        {
            Package update = SelectedPackage();
            if (update == null || string.IsNullOrEmpty(update.Sha1Sum))
            {
                return;
            }

            try
            {
                Clipboard.SetText(update.Sha1Sum);
            }
            catch (Exception ex)
            {
                SetStatus(string.Format(Lookup("ERROR_OCCURRED", "An error occurred: {0}"), ex.Message), ex);
                return;
            }

            SetStatus(Lookup("COPIED_SHA1", "SHA1 has been copied to clipboard."));
            _ = MessageBox.Show(this, Lookup("COPIED_SHA1", "SHA1 has been copied to clipboard."), Lookup("LABEL_COPIED", "Copied"), MessageBoxButtons.OK, MessageBoxIcon.Information);
        }

        /// <summary>
        /// Returns the localised text for a key, or the English fallback when there is no language source or no value.
        /// </summary>
        private string Lookup(string key, string fallback)
        {
            return DialogText.Get(Language, key, fallback);
        }
    }
}
