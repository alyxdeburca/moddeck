using System;
using System.Collections.Generic;
using System.Data;
using System.IO;
using System.Windows.Forms;
using ArisenStudio.Controls;
using ArisenStudio.Shell;

namespace ArisenStudio.Forms.Pages
{
    /// <summary>
    /// The Downloads page (slice S3, old PageDownloads, ledger MW1-115 to MW1-133): a command strip, a filter row and a
    /// grid of downloaded files.
    ///
    /// Use: set <see cref="DataSource"/> and <see cref="DownloadsFolder"/>, subscribe to the events, register the page
    /// under ShellPageKeys.Downloads. The page reloads every time it becomes visible (<see cref="OnPageShown"/>).
    /// The page never opens a folder or a dialog of another slice itself; it raises events and the shell acts.
    /// The filter lists (platform, category, mod type, region, version) are built from the rows, so there is no
    /// separate database dependency.
    /// </summary>
    internal sealed class DownloadsPage : UserControl, IShellPage
    {
        private const string AllText = "Select...";

        private IDownloadsDataSource dataSource;
        private string downloadsFolder = string.Empty;
        private bool useRelativeTimes = true;
        private Func<string, string> localizer;

        private readonly ActionStrip strip = new ActionStrip();
        private readonly ListGrid grid = new ListGrid();
        private readonly ComboBox comboPlatform = NewFilterCombo();
        private readonly ComboBox comboCategory = NewFilterCombo();
        private readonly TextBox textFileName = new TextBox();
        private readonly ComboBox comboModType = NewFilterCombo();
        private readonly ComboBox comboRegion = NewFilterCombo();
        private readonly ComboBox comboVersion = NewFilterCombo();
        private readonly Button buttonDateMode = new Button();
        private readonly DarkDatePicker pickerDate = new DarkDatePicker();
        private readonly Label labelPlatform = new Label();
        private readonly Label labelCategory = new Label();
        private readonly Label labelFileName = new Label();
        private readonly Label labelModType = new Label();
        private readonly Label labelRegion = new Label();
        private readonly Label labelVersion = new Label();
        private readonly Label labelDate = new Label();

        private ToolStripButton buttonOpenFolder;
        private ToolStripButton buttonOpenFile;
        private ToolStripButton buttonDelete;
        private ToolStripButton buttonDetails;
        private ToolStripButton buttonDeleteAll;

        private List<DownloadRowInfo> allRows = new List<DownloadRowInfo>();
        private readonly List<DownloadRowInfo> shownRows = new List<DownloadRowInfo>();
        private CompareMode dateMode = CompareMode.Equal;
        private bool suppressFilter;

        /// <summary>Open the downloads folder in the system file browser (ledger MW1-115). Item is the folder path.</summary>
        public event EventHandler<ItemEventArgs<string>> OpenFolderRequested;

        /// <summary>
        /// Show a downloaded file in the system file browser (ledger MW1-116). Item is the file path; the page has
        /// already checked that it exists. The old code used explorer.exe /select; on Linux the shell can open the
        /// parent folder.
        /// </summary>
        public event EventHandler<ItemEventArgs<string>> RevealFileRequested;

        /// <summary>Open the details dialog of the mod behind a download (ledger MW1-119, MW1-133).</summary>
        public event EventHandler<ItemEventArgs<DownloadRowInfo>> ViewDetailsRequested;

        /// <summary>A download was deleted. The page has already told the data source; the shell may save settings.</summary>
        public event EventHandler<ItemEventArgs<DownloadRowInfo>> DownloadDeleted;

        /// <summary>
        /// The user confirmed Delete All (old MainWindow.cs:2074-2086). The page has already asked the question; the
        /// shell deletes the files, clears the records, saves and calls <see cref="Reload"/>.
        /// </summary>
        public event EventHandler DeleteAllRequested;

        /// <summary>A message for the shell's status strip.</summary>
        public event EventHandler<PageStatusEventArgs> StatusMessage;

        public DownloadsPage()
        {
            SuspendLayout();
            Font = System.Drawing.SystemFonts.MessageBoxFont;
            BackColor = OldDarkSkin.Window;
            OldDarkSkin.MarkCustomColours(this);

            strip.BackColor = OldDarkSkin.Window;
            strip.ForeColor = OldDarkSkin.Text;
            strip.ImageScalingSize = new System.Drawing.Size(16, 16);
            strip.Padding = new Padding(12, 8, 12, 8);
            strip.Renderer = new RibbonHost.BorderlessRenderer();
            OldDarkSkin.MarkCustomColours(strip);

            buttonOpenFolder = PageIcons.AddButton(strip, "downloads-open-folder", "Open Folder", PageIcons.OpenFolder, ButtonOpenFolder_Click, ActionAlign.Left);
            buttonOpenFile = PageIcons.AddButton(strip, "downloads-open-file", "Open File", PageIcons.OpenFile, ButtonOpenFile_Click, ActionAlign.Left);
            buttonDelete = PageIcons.AddButton(strip, "downloads-delete", "Delete Item", PageIcons.Trash, ButtonDelete_Click, ActionAlign.Left);
            buttonDetails = PageIcons.AddButton(strip, "downloads-details", "View Details", PageIcons.Details, ButtonDetails_Click, ActionAlign.Left);
            buttonDeleteAll = PageIcons.AddButton(strip, "downloads-delete-all", "Delete All", null, ButtonDeleteAll_Click, ActionAlign.Left);

            FlowLayoutPanel filters = new FlowLayoutPanel();
            filters.Dock = DockStyle.Top;
            filters.AutoSize = true;
            filters.AutoSizeMode = AutoSizeMode.GrowAndShrink;
            filters.WrapContents = true;
            filters.BackColor = OldDarkSkin.Chrome;
            filters.Padding = new Padding(10, 8, 10, 8);
            OldDarkSkin.MarkCustomColours(filters);
            filters.Paint += (s, e) =>
            {
                using (System.Drawing.Pen pen = new System.Drawing.Pen(OldDarkSkin.Border))
                {
                    e.Graphics.DrawLine(pen, 0, 0, filters.ClientSize.Width, 0);
                    e.Graphics.DrawLine(pen, 0, filters.ClientSize.Height - 1, filters.ClientSize.Width, filters.ClientSize.Height - 1);
                }
            };

            // Filter widths from the old designer (MainWindow.Designer.cs:4153-4305): Platform 102, Category 243, File Name 479, Mod Type 110, Region 91, Version 71, Date 114.
            AddFilter(filters, labelPlatform, comboPlatform, 102);
            AddFilter(filters, labelCategory, comboCategory, 243);
            AddFilter(filters, labelFileName, textFileName, 479);
            AddFilter(filters, labelModType, comboModType, 110);
            AddFilter(filters, labelRegion, comboRegion, 91);
            AddFilter(filters, labelVersion, comboVersion, 71);

            buttonDateMode.Width = 36;
            buttonDateMode.Text = PageUi.ModeText(dateMode);
            buttonDateMode.Click += ButtonDateMode_Click;
            // Old DateTimeDownloadsFilterDate (MainWindow.Designer.cs:3974-4005): MM/dd/yyyy for display, edit and mask, 114 x 33,
            // the calendar button, and no value until a date is set. The check box stands for the old "Select..." null value.
            // DarkDatePicker shows MM/dd/yyyy itself (the old DisplayFormat); no format setting is needed.
            pickerDate.ShowCheckBox = true;
            pickerDate.Checked = false;
            // 114 px is the old width in Segoe UI; the picker is never narrower than its text (CI run 7 cut "11/28/2026" to "11/28/20").
            // +64: the picker has its check box and calendar button, which take about 50 px beside the text (CI run 19 still cut it).
            pickerDate.Width = Math.Max(114, TextRenderer.MeasureText("00/00/0000 ", pickerDate.Font).Width + 64);
            pickerDate.ValueChanged += Filter_Changed;
            FlowLayoutPanel dateBox = new FlowLayoutPanel();
            dateBox.AutoSize = true;
            dateBox.WrapContents = false;
            dateBox.Controls.Add(buttonDateMode);
            dateBox.Controls.Add(pickerDate);
            AddFilter(filters, labelDate, dateBox, 0);


            comboPlatform.SelectedIndexChanged += Filter_Changed;
            comboCategory.SelectedIndexChanged += Filter_Changed;
            textFileName.TextChanged += Filter_Changed;
            comboModType.SelectedIndexChanged += Filter_Changed;
            comboRegion.SelectedIndexChanged += Filter_Changed;
            comboVersion.SelectedIndexChanged += Filter_Changed;

            grid.Dock = DockStyle.Fill;
            grid.SelectionChanged += Grid_SelectionChanged;
            grid.RowActivated += Grid_RowActivated;

            // Fill first, edge-docked controls after it (the last control added is laid out first).
            Controls.Add(grid);
            Controls.Add(filters);
            Controls.Add(strip);

            ApplyTexts();
            UpdateButtons();
            ResumeLayout(true);
        }

        /// <summary>Where the downloads come from. Null shows an empty list.</summary>
        public IDownloadsDataSource DataSource
        {
            get { return dataSource; }
            set { dataSource = value; }
        }

        /// <summary>The resolved downloads folder (the old Settings.PathDownloads.GetFullPath()). The Open Folder command needs it.</summary>
        public string DownloadsFolder
        {
            get { return downloadsFolder; }
            set
            {
                downloadsFolder = value ?? string.Empty;
                UpdateButtons();
            }
        }

        /// <summary>Settings.UseRelativeTimes. Takes effect on the next reload.</summary>
        public bool UseRelativeTimes
        {
            get { return useRelativeTimes; }
            set { useRelativeTimes = value; }
        }

        /// <summary>Optional text lookup. A null or empty answer falls back to English. Call <see cref="ApplyLanguage"/> after changing it.</summary>
        public Func<string, string> Localizer
        {
            get { return localizer; }
            set { localizer = value; }
        }

        public void ApplyLanguage()
        {
            ApplyTexts();
            ApplyFilters();
        }

        public void OnPageShown()
        {
            Reload();
        }

        /// <summary>Reads the downloads again and rebuilds the filter lists and the grid (ledger MW1-129, MW1-130).</summary>
        public void Reload()
        {
            List<DownloadRowInfo> rows = new List<DownloadRowInfo>();
            if (dataSource != null)
            {
                try
                {
                    IList<DownloadRowInfo> loaded = dataSource.GetDownloads();
                    if (loaded != null)
                    {
                        rows.AddRange(loaded);
                    }
                }
                catch (Exception ex)
                {
                    RaiseStatus("Could not load the downloads: " + ex.Message, true);
                }
            }
            allRows = rows;
            FillFilterLists();
            ApplyFilters();
        }

        // ---- filters ----

        private static ComboBox NewFilterCombo()
        {
            // L3: the dark owner-drawn combo (Controls/DarkComboBox.cs), as the library filters.
            ComboBox combo = new DarkComboBox();
            combo.DropDownStyle = ComboBoxStyle.DropDownList;
            return combo;
        }

        private static void AddFilter(FlowLayoutPanel parent, Label label, Control editor, int width)
        {
            FlowLayoutPanel cell = new FlowLayoutPanel();
            cell.FlowDirection = FlowDirection.TopDown;
            cell.WrapContents = false;
            cell.AutoSize = true;
            cell.Margin = new Padding(2);
            label.AutoSize = true;
            if (width > 0)
            {
                editor.Width = width;
            }
            cell.Controls.Add(label);
            cell.Controls.Add(editor);
            parent.Controls.Add(cell);
        }

        private void ApplyTexts()
        {
            labelPlatform.Text = PageUi.Text(localizer, "PLATFORM", "Platform");
            labelCategory.Text = PageUi.Text(localizer, "CATEGORY", "Category");
            // Filter labels as the old ChangeLanguage (MainWindow.cs:4815-4821): Name and Downloaded On.
            labelFileName.Text = PageUi.Text(localizer, "LABEL_NAME", "Name");
            labelModType.Text = PageUi.Text(localizer, "MOD_TYPE", "Mod Type");
            labelRegion.Text = PageUi.Text(localizer, "REGION", "Region");
            labelVersion.Text = PageUi.Text(localizer, "VERSION", "Version");
            labelDate.Text = PageUi.Text(localizer, "LABEL_DOWNLOADED_ON", "Downloaded On");
            buttonOpenFolder.Text = PageUi.Text(localizer, "OPEN_FOLDER", "Open Folder");
            buttonOpenFile.Text = PageUi.Text(localizer, "OPEN_FILE", "Open File");
            buttonDelete.Text = PageUi.Text(localizer, "DELETE_ITEM", "Delete Item");
            buttonDetails.Text = PageUi.Text(localizer, "VIEW_DETAILS", "View Details");
            buttonDeleteAll.Text = PageUi.Text(localizer, "LABEL_DELETE_ALL", "Delete All");
            // Icon-only buttons keep the caption as their tooltip, so the tooltip follows the translated text.
            buttonOpenFolder.ToolTipText = buttonOpenFolder.Text;
            buttonOpenFile.ToolTipText = buttonOpenFile.Text;
            buttonDelete.ToolTipText = buttonDelete.Text;
            buttonDetails.ToolTipText = buttonDetails.Text;
            buttonDeleteAll.ToolTipText = buttonDeleteAll.Text;
        }

        private void FillFilterLists()
        {
            suppressFilter = true;
            try
            {
                FillCombo(comboPlatform, Distinct(delegate (DownloadRowInfo r) { return r.PlatformText; }));
                FillCombo(comboCategory, Distinct(delegate (DownloadRowInfo r) { return r.CategoryTitle; }));
                FillCombo(comboModType, Distinct(delegate (DownloadRowInfo r) { return r.ModType; }));
                FillCombo(comboRegion, Distinct(delegate (DownloadRowInfo r) { return r.Region; }));
                FillCombo(comboVersion, Distinct(delegate (DownloadRowInfo r) { return r.Version; }));
            }
            finally
            {
                suppressFilter = false;
            }
        }

        private List<string> Distinct(Func<DownloadRowInfo, string> selector)
        {
            List<string> values = new List<string>();
            foreach (DownloadRowInfo row in allRows)
            {
                string value = selector(row);
                if (!string.IsNullOrEmpty(value) && !values.Contains(value))
                {
                    values.Add(value);
                }
            }
            values.Sort(StringComparer.CurrentCultureIgnoreCase);
            return values;
        }

        // Rebuilds the list and keeps the user's choice when it is still there (the old code appended duplicates, MW1-128).
        private static void FillCombo(ComboBox combo, List<string> values)
        {
            string previous = combo.SelectedIndex > 0 ? combo.SelectedItem as string : null;
            combo.BeginUpdate();
            combo.Items.Clear();
            combo.Items.Add(AllText);
            foreach (string value in values)
            {
                combo.Items.Add(value);
            }
            int index = previous == null ? 0 : combo.Items.IndexOf(previous);
            combo.SelectedIndex = index < 0 ? 0 : index;
            combo.EndUpdate();
        }

        private static string Chosen(ComboBox combo)
        {
            return combo.SelectedIndex > 0 ? combo.SelectedItem as string : null;
        }

        private void Filter_Changed(object sender, EventArgs e)
        {
            if (!suppressFilter)
            {
                ApplyFilters();
            }
        }

        private void ButtonDateMode_Click(object sender, EventArgs e)
        {
            dateMode = PageUi.NextMode(dateMode);
            buttonDateMode.Text = PageUi.ModeText(dateMode);
            if (pickerDate.Checked)
            {
                ApplyFilters();
            }
        }

        private bool Matches(DownloadRowInfo row, string platform, string category, string modType, string region, string version)
        {
            if (platform != null && !PageUi.EqualsIgnoreCase(row.PlatformText, platform))
            {
                return false;
            }
            if (category != null && !PageUi.EqualsIgnoreCase(row.CategoryTitle, category))
            {
                return false;
            }
            if (!PageUi.ContainsIgnoreCase(row.FileName, textFileName.Text.Trim()))
            {
                return false;
            }
            if (modType != null && !PageUi.EqualsIgnoreCase(row.ModType, modType))
            {
                return false;
            }
            if (region != null && !PageUi.EqualsIgnoreCase(row.Region, region))
            {
                return false;
            }
            if (version != null && !PageUi.EqualsIgnoreCase(row.Version, version))
            {
                return false;
            }
            // The old date filter never took effect (ledger MW1-127, MW1-130). Here it does: the picker's check box turns it on.
            if (pickerDate.Checked && !PageUi.Compare(row.DateTime, pickerDate.Value, dateMode))
            {
                return false;
            }
            return true;
        }

        private void ApplyFilters()
        {
            string platform = Chosen(comboPlatform);
            string category = Chosen(comboCategory);
            string modType = Chosen(comboModType);
            string region = Chosen(comboRegion);
            string version = Chosen(comboVersion);

            shownRows.Clear();
            DataTable table = new DataTable();
            table.Columns.Add("Key", typeof(string));
            table.Columns.Add(PageUi.Text(localizer, "PLATFORM", "Platform"), typeof(string));
            table.Columns.Add(PageUi.Text(localizer, "CATEGORY", "Category"), typeof(string));
            table.Columns.Add(PageUi.Text(localizer, "LABEL_NAME", "Name"), typeof(string));
            table.Columns.Add(PageUi.Text(localizer, "MOD_TYPE", "Mod Type"), typeof(string));
            table.Columns.Add(PageUi.Text(localizer, "REGION", "Region"), typeof(string));
            table.Columns.Add(PageUi.Text(localizer, "VERSION", "Version"), typeof(string));
            table.Columns.Add(PageUi.Text(localizer, "LABEL_DOWNLOADED_ON", "Downloaded On"), typeof(string));

            foreach (DownloadRowInfo row in allRows)
            {
                if (!Matches(row, platform, category, modType, region, version))
                {
                    continue;
                }
                shownRows.Add(row);
                bool missing = string.IsNullOrEmpty(row.FilePath) || !File.Exists(row.FilePath);
                table.Rows.Add(
                    row.Key,
                    row.PlatformText,
                    row.CategoryTitle,
                    (row.FileName ?? string.Empty) + (missing ? " (" + PageUi.Text(localizer, "FILE_MISSING", "File Missing") + ")" : string.Empty),
                    row.ModType,
                    row.Region,
                    row.Version,
                    PageUi.FormatDate(row.DateTime, useRelativeTimes));
            }

            grid.HideColumn("Key");
            grid.DataSource = table;
            // Old GridViewDownloads pins (MainWindow.cs:2303-2323): Platform 122, Category 250, Mod Type 132, Region 110, Version 92, Downloaded On 100. Name fills.
            grid.ClearColumnWidths();
            grid.SetColumnWidth(PageUi.Text(localizer, "PLATFORM", "Platform"), 122);
            grid.SetColumnWidth(PageUi.Text(localizer, "CATEGORY", "Category"), 250);
            grid.SetColumnWidth(PageUi.Text(localizer, "MOD_TYPE", "Mod Type"), 132);
            grid.SetColumnWidth(PageUi.Text(localizer, "REGION", "Region"), 110);
            grid.SetColumnWidth(PageUi.Text(localizer, "VERSION", "Version"), 92);
            grid.SetColumnWidth(PageUi.Text(localizer, "LABEL_DOWNLOADED_ON", "Downloaded On"), 100);
            if (grid.RowCount > 0)
            {
                grid.SelectFirstRow();
            }
            UpdateButtons();
        }

        // ---- selection and commands ----

        private DownloadRowInfo SelectedRow()
        {
            string key = grid.GetSelectedValue("Key");
            if (key == null)
            {
                return null;
            }
            foreach (DownloadRowInfo row in shownRows)
            {
                if (row.Key == key)
                {
                    return row;
                }
            }
            return null;
        }

        private void UpdateButtons()
        {
            bool hasRow = SelectedRow() != null;
            buttonOpenFolder.Enabled = downloadsFolder.Length > 0;
            buttonOpenFile.Enabled = hasRow;
            buttonDelete.Enabled = hasRow;
            buttonDetails.Enabled = hasRow;
        }

        private void Grid_SelectionChanged(object sender, EventArgs e)
        {
            UpdateButtons();
        }

        private void Grid_RowActivated(object sender, EventArgs e)
        {
            RaiseDetails();
        }

        private void ButtonOpenFolder_Click(object sender, EventArgs e)
        {
            if (downloadsFolder.Length == 0)
            {
                return;
            }
            EventHandler<ItemEventArgs<string>> handler = OpenFolderRequested;
            if (handler != null)
            {
                handler(this, new ItemEventArgs<string>(downloadsFolder));
            }
        }

        private void ButtonOpenFile_Click(object sender, EventArgs e)
        {
            DownloadRowInfo row = SelectedRow();
            if (row == null)
            {
                return;
            }
            if (string.IsNullOrEmpty(row.FilePath) || !File.Exists(row.FilePath))
            {
                // Old TileItemDownloadsOpenFile_ItemClick (MainWindow.cs:2041-2056): the same keyed message and caption with the path.
                MessageBox.Show(this,
                    PageUi.Text(localizer, "DIRECTORY_NOT_EXIST", "This directory doesn't exist on your computer.") + "." + Environment.NewLine + Environment.NewLine + "Path: " + row.FilePath,
                    PageUi.Text(localizer, "DIRECTORY_NOT_FOUND", "Directory Not Found"), MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }
            EventHandler<ItemEventArgs<string>> handler = RevealFileRequested;
            if (handler != null)
            {
                handler(this, new ItemEventArgs<string>(row.FilePath));
            }
        }

        private void ButtonDelete_Click(object sender, EventArgs e)
        {
            DownloadRowInfo row = SelectedRow();
            if (row == null || dataSource == null)
            {
                return;
            }
            // Old TileItemDownloadsDeleteItem_ItemClick (MainWindow.cs:2057-2073): the keyed Yes/No question and caption.
            DialogResult answer = MessageBox.Show(this,
                PageUi.Text(localizer, "CONFIRM_DELETE_ITEM", "Do you really want to delete the selected item?"),
                PageUi.Text(localizer, "CONFIRM_DELETE", "Confirm Delete"),
                MessageBoxButtons.YesNo, MessageBoxIcon.Question);
            if (answer != DialogResult.Yes)
            {
                return;
            }
            try
            {
                dataSource.DeleteDownload(row);
            }
            catch (Exception ex)
            {
                RaiseStatus("Could not delete the download: " + ex.Message, true);
                MessageBox.Show(this, ex.Message, "Delete Item", MessageBoxButtons.OK, MessageBoxIcon.Error);
                return;
            }
            EventHandler<ItemEventArgs<DownloadRowInfo>> handler = DownloadDeleted;
            if (handler != null)
            {
                handler(this, new ItemEventArgs<DownloadRowInfo>(row));
            }
            Reload();
        }

        private void ButtonDetails_Click(object sender, EventArgs e)
        {
            RaiseDetails();
        }

        // Old MainWindow.cs:2076: the same Yes/No question, with the same caption and text, before anything is deleted.
        private void ButtonDeleteAll_Click(object sender, EventArgs e)
        {
            DialogResult answer = MessageBox.Show(this,
                PageUi.Text(localizer, "CONFIRM_DELETE_ALL_ITEMS", "Do you really want to delete all of these items?"),
                PageUi.Text(localizer, "CONFIRM_DELETE_ALL", "Confirm Delete All"),
                MessageBoxButtons.YesNo, MessageBoxIcon.Question);
            if (answer != DialogResult.Yes)
            {
                return;
            }
            EventHandler handler = DeleteAllRequested;
            if (handler != null)
            {
                handler(this, EventArgs.Empty);
            }
        }

        private void RaiseDetails()
        {
            DownloadRowInfo row = SelectedRow();
            if (row == null)
            {
                return;
            }
            EventHandler<ItemEventArgs<DownloadRowInfo>> handler = ViewDetailsRequested;
            if (handler != null)
            {
                handler(this, new ItemEventArgs<DownloadRowInfo>(row));
            }
        }

        private void RaiseStatus(string message, bool isError)
        {
            EventHandler<PageStatusEventArgs> handler = StatusMessage;
            if (handler != null)
            {
                handler(this, new PageStatusEventArgs(message, isError));
            }
        }
    }
}
