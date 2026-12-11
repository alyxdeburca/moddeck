using System;
using System.Collections.Generic;
using System.Data;
using System.Windows.Forms;
using ArisenStudio.Controls;
using ArisenStudio.Shell;

namespace ArisenStudio.Forms.Pages
{
    /// <summary>
    /// The Installed Files page (slice S3, old PageInstalledFiles, ledger MW1-134 to MW1-152): a command strip, a filter
    /// row and a grid of the mods installed on every console profile.
    ///
    /// Use: set <see cref="DataSource"/>, set <see cref="ConnectedProfileId"/> whenever the connection changes,
    /// subscribe to the events, register under ShellPageKeys.InstalledFiles. The page reloads every time it becomes
    /// visible. Uninstalling needs the transfer dialogs and a live connection, so the page only raises
    /// <see cref="UninstallRequested"/>; call <see cref="Reload"/> when the shell is done.
    /// </summary>
    internal sealed class InstalledFilesPage : UserControl, IShellPage
    {
        private const string AllText = "Select...";

        private IInstalledFilesDataSource dataSource;
        private int? connectedProfileId;
        private bool useRelativeTimes = true;
        private Func<string, string> localizer;

        private readonly ActionStrip strip = new ActionStrip();
        private readonly ListGrid grid = new ListGrid();
        // L3: the filter drop-downs are the dark owner-drawn DarkComboBox (Controls/DarkComboBox.cs), one for one.
        private readonly ComboBox comboPlatform = new DarkComboBox();
        private readonly ComboBox comboCategory = new DarkComboBox();
        private readonly ComboBox comboModType = new DarkComboBox();
        private readonly ComboBox comboRegion = new DarkComboBox();
        private readonly ComboBox comboVersion = new DarkComboBox();
        private readonly TextBox textName = new TextBox();
        private readonly DarkCheckBox checkTotalFiles = new DarkCheckBox();
        private readonly Button buttonFilesMode = new Button();
        private readonly NumericUpDown numberTotalFiles = new NumericUpDown();
        private readonly Button buttonDateMode = new Button();
        private readonly DarkDatePicker pickerDate = new DarkDatePicker();
        private readonly Label labelPlatform = new Label();
        private readonly Label labelCategory = new Label();
        private readonly Label labelName = new Label();
        private readonly Label labelModType = new Label();
        private readonly Label labelRegion = new Label();
        private readonly Label labelVersion = new Label();
        private readonly Label labelDate = new Label();

        private ToolStripButton buttonDelete;
        private ToolStripButton buttonUninstall;
        private ToolStripButton buttonDetails;

        private List<InstalledRowInfo> allRows = new List<InstalledRowInfo>();
        private readonly List<InstalledRowInfo> shownRows = new List<InstalledRowInfo>();
        private CompareMode filesMode = CompareMode.Equal;
        private CompareMode dateMode = CompareMode.Equal;
        private bool suppressFilter;

        /// <summary>Open the details dialog for the mod (ledger MW1-135). The row says whether it is a custom mod.</summary>
        public event EventHandler<ItemEventArgs<InstalledRowInfo>> ViewDetailsRequested;

        /// <summary>
        /// Uninstall the mod from the console (ledger MW1-136). Only raised when the connected profile is the row's
        /// profile. The shell opens the transfer dialog, then calls <see cref="Reload"/>.
        /// </summary>
        public event EventHandler<ItemEventArgs<InstalledRowInfo>> UninstallRequested;

        /// <summary>The record was forgotten (ledger MW1-134). The page already told the data source; the shell may save settings.</summary>
        public event EventHandler<ItemEventArgs<InstalledRowInfo>> RecordForgotten;

        public event EventHandler<PageStatusEventArgs> StatusMessage;

        public InstalledFilesPage()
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

            buttonDelete = PageIcons.AddButton(strip, "installed-delete", "Delete Item", PageIcons.Trash, ButtonDelete_Click, ActionAlign.Left);
            buttonUninstall = PageIcons.AddButton(strip, "installed-uninstall", "Uninstall Item", PageIcons.Uninstall, ButtonUninstall_Click, ActionAlign.Left);
            buttonDetails = PageIcons.AddButton(strip, "installed-details", "View Details", PageIcons.Details, ButtonDetails_Click, ActionAlign.Left);

            comboPlatform.DropDownStyle = ComboBoxStyle.DropDownList;
            // Filter widths from the old designer (MainWindow.Designer.cs:4900-5097): Platform 102, Category 243, Name 380, Type 110, Region 91, Version 71, Total Files 76, Date 110.
            comboPlatform.Width = 102;
            comboCategory.DropDownStyle = ComboBoxStyle.DropDownList;
            comboCategory.Width = 243;
            comboModType.DropDownStyle = ComboBoxStyle.DropDownList;
            comboModType.Width = 110;
            comboRegion.DropDownStyle = ComboBoxStyle.DropDownList;
            comboRegion.Width = 91;
            comboVersion.DropDownStyle = ComboBoxStyle.DropDownList;
            comboVersion.Width = 71;
            textName.Width = 380;

            checkTotalFiles.AutoSize = true;
            checkTotalFiles.CheckedChanged += CheckTotalFiles_CheckedChanged;
            buttonFilesMode.Width = 36;
            buttonFilesMode.Text = PageUi.ModeText(filesMode);
            buttonFilesMode.Click += ButtonFilesMode_Click;
            numberTotalFiles.Minimum = 0;
            numberTotalFiles.Maximum = 100000;
            numberTotalFiles.Width = 76;
            numberTotalFiles.Enabled = false;
            numberTotalFiles.ValueChanged += Filter_Changed;

            buttonDateMode.Width = 36;
            buttonDateMode.Text = PageUi.ModeText(dateMode);
            buttonDateMode.Click += ButtonDateMode_Click;
            // Old DateTimeInstalledFilesFilterInstalledOn (MainWindow.Designer.cs:4619-4652): MM/dd/yyyy, 110 x 33, the calendar button,
            // no value until a date is set. The check box stands for the old "Select..." null value.
            // DarkDatePicker shows MM/dd/yyyy itself (the old DisplayFormat).
            pickerDate.ShowCheckBox = true;
            pickerDate.Checked = false;
            // 110 px is the old width in Segoe UI; never narrower than the date text (see DownloadsPage).
            // +64: the check box and calendar button take about 50 px beside the text (see DownloadsPage).
            pickerDate.Width = Math.Max(110, TextRenderer.MeasureText("00/00/0000 ", pickerDate.Font).Width + 64);
            pickerDate.ValueChanged += Filter_Changed;

            // Old PanelInstalledFilesFilters (MainWindow.Designer.cs:4612) placed each filter at a fixed x in a wider page
            // (Platform -3/0 ... Version 1088/1091, Total files 1187, Installed on 1293). Those values are only in this comment now.
            // CI run 8 (1288 px window): the fixed x positions above come from a wider designer page, so Version, Total Files and
            // Installed On ran off the right edge. The filters are now a wrapping flow in the same order, with the same widths: a
            // narrow window moves the last filters onto a second row instead of clipping them. The fixed x values are not used.
            FlowLayoutPanel filters = new FlowLayoutPanel();
            filters.Dock = DockStyle.Top;
            filters.AutoSize = true;
            filters.WrapContents = true;
            filters.FlowDirection = FlowDirection.LeftToRight;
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

            AddFilter(filters, labelPlatform, comboPlatform);
            AddFilter(filters, labelCategory, comboCategory);
            AddFilter(filters, labelName, textName);
            AddFilter(filters, labelModType, comboModType);
            AddFilter(filters, labelRegion, comboRegion);
            AddFilter(filters, labelVersion, comboVersion);

            // Total files: the check box on top, the count and the mode button under it (old :4663, :4835).
            FlowLayoutPanel filesBox = new FlowLayoutPanel();
            filesBox.AutoSize = true;
            filesBox.WrapContents = false;
            filesBox.Controls.Add(numberTotalFiles);
            filesBox.Controls.Add(buttonFilesMode);
            FlowLayoutPanel filesCell = new FlowLayoutPanel();
            filesCell.FlowDirection = FlowDirection.TopDown;
            filesCell.WrapContents = false;
            filesCell.AutoSize = true;
            filesCell.Controls.Add(checkTotalFiles);
            filesCell.Controls.Add(filesBox);
            filters.Controls.Add(filesCell);

            // Installed on: the label on top, the date picker and its mode button under it (old :4619, :4871).
            FlowLayoutPanel dateBox = new FlowLayoutPanel();
            dateBox.AutoSize = true;
            dateBox.WrapContents = false;
            dateBox.Controls.Add(pickerDate);
            dateBox.Controls.Add(buttonDateMode);
            FlowLayoutPanel dateCell = new FlowLayoutPanel();
            dateCell.FlowDirection = FlowDirection.TopDown;
            dateCell.WrapContents = false;
            dateCell.AutoSize = true;
            dateCell.Controls.Add(labelDate);
            dateCell.Controls.Add(dateBox);
            filters.Controls.Add(dateCell);

            comboPlatform.SelectedIndexChanged += Filter_Changed;
            comboCategory.SelectedIndexChanged += Filter_Changed;
            comboModType.SelectedIndexChanged += Filter_Changed;
            comboRegion.SelectedIndexChanged += Filter_Changed;
            comboVersion.SelectedIndexChanged += Filter_Changed;
            textName.TextChanged += Filter_Changed;


            grid.Dock = DockStyle.Fill;
            grid.SelectionChanged += Grid_SelectionChanged;
            grid.RowActivated += Grid_RowActivated;

            Controls.Add(grid);
            Controls.Add(filters);
            Controls.Add(strip);

            ApplyTexts();
            UpdateButtons();
            ResumeLayout(true);
        }

        public IInstalledFilesDataSource DataSource
        {
            get { return dataSource; }
            set { dataSource = value; }
        }

        /// <summary>
        /// The id of the console profile the app is connected to, or null when not connected. Uninstall is only
        /// enabled while connected (ledger MW1-136, MW1-149).
        /// </summary>
        public int? ConnectedProfileId
        {
            get { return connectedProfileId; }
            set
            {
                connectedProfileId = value;
                UpdateButtons();
            }
        }

        public bool UseRelativeTimes
        {
            get { return useRelativeTimes; }
            set { useRelativeTimes = value; }
        }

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

        /// <summary>Reads the installed mods again (ledger MW1-148) and re-applies the filters.</summary>
        public void Reload()
        {
            List<InstalledRowInfo> rows = new List<InstalledRowInfo>();
            if (dataSource != null)
            {
                try
                {
                    IList<InstalledRowInfo> loaded = dataSource.GetInstalled();
                    if (loaded != null)
                    {
                        rows.AddRange(loaded);
                    }
                }
                catch (Exception ex)
                {
                    RaiseStatus("Could not load the installed files: " + ex.Message, true);
                }
            }
            allRows = rows;
            FillFilterLists();
            ApplyFilters();
        }

        // ---- filters ----

        private static void AddFilter(FlowLayoutPanel parent, Control label, Control editor)
        {
            FlowLayoutPanel cell = new FlowLayoutPanel();
            cell.FlowDirection = FlowDirection.TopDown;
            cell.WrapContents = false;
            cell.AutoSize = true;
            cell.Margin = new Padding(2);
            label.AutoSize = true;
            cell.Controls.Add(label);
            cell.Controls.Add(editor);
            parent.Controls.Add(cell);
        }

        private void ApplyTexts()
        {
            labelPlatform.Text = PageUi.Text(localizer, "PLATFORM", "Platform");
            labelCategory.Text = PageUi.Text(localizer, "CATEGORY", "Category");
            labelName.Text = PageUi.Text(localizer, "NAME", "Name");
            labelModType.Text = PageUi.Text(localizer, "MOD_TYPE", "Mod Type");
            labelRegion.Text = PageUi.Text(localizer, "REGION", "Region");
            labelVersion.Text = PageUi.Text(localizer, "VERSION", "Version");
            checkTotalFiles.Text = PageUi.Text(localizer, "TOTAL_FILES", "Total Files");
            labelDate.Text = PageUi.Text(localizer, "INSTALLED_ON", "Installed On");
            labelDate.AutoSize = true;
            buttonDelete.Text = PageUi.Text(localizer, "DELETE_ITEM", "Delete Item");
            buttonUninstall.Text = PageUi.Text(localizer, "UNINSTALL_ITEM", "Uninstall Item");
            buttonDetails.Text = PageUi.Text(localizer, "VIEW_DETAILS", "View Details");
            // Icon-only buttons keep the caption as their tooltip, so the tooltip follows the translated text.
            buttonDelete.ToolTipText = buttonDelete.Text;
            buttonUninstall.ToolTipText = buttonUninstall.Text;
            buttonDetails.ToolTipText = buttonDetails.Text;
        }

        private void FillFilterLists()
        {
            suppressFilter = true;
            try
            {
                List<string> platforms = new List<string>();
                List<string> categories = new List<string>();
                foreach (InstalledRowInfo row in allRows)
                {
                    if (!string.IsNullOrEmpty(row.PlatformText) && !platforms.Contains(row.PlatformText))
                    {
                        platforms.Add(row.PlatformText);
                    }
                    if (!string.IsNullOrEmpty(row.CategoryTitle) && !categories.Contains(row.CategoryTitle))
                    {
                        categories.Add(row.CategoryTitle);
                    }
                }
                platforms.Sort(StringComparer.CurrentCultureIgnoreCase);
                categories.Sort(StringComparer.CurrentCultureIgnoreCase);
                FillCombo(comboPlatform, platforms);
                FillCombo(comboCategory, categories);
                // Mod type, region and version choices come from the rows (ledger MW1-140 to MW1-142). The old lists were
                // never filled (MainWindow.Designer.cs has no items), so the old filters had nothing to choose from.
                List<string> modTypes = new List<string>();
                List<string> regions = new List<string>();
                List<string> versions = new List<string>();
                foreach (InstalledRowInfo row in allRows)
                {
                    modTypes.Add(row.ModType);
                    regions.AddRange(InstalledFilterRules.RegionTokens(row.Region));
                    versions.AddRange(InstalledFilterRules.VersionTokens(row.Version));
                }
                FillCombo(comboModType, InstalledFilterRules.Options(modTypes));
                FillCombo(comboRegion, InstalledFilterRules.Options(regions));
                FillCombo(comboVersion, InstalledFilterRules.Options(versions));
            }
            finally
            {
                suppressFilter = false;
            }
        }

        // Rebuilds the list without duplicating entries on every reload (ledger MW1-147) and keeps the user's choice.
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

        private void CheckTotalFiles_CheckedChanged(object sender, EventArgs e)
        {
            numberTotalFiles.Enabled = checkTotalFiles.Checked;
            ApplyFilters();
        }

        private void ButtonFilesMode_Click(object sender, EventArgs e)
        {
            filesMode = PageUi.NextMode(filesMode);
            buttonFilesMode.Text = PageUi.ModeText(filesMode);
            if (checkTotalFiles.Checked)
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

        // The old filter compared with == and so showed nothing until both combos were set (ledger MW1-149); an
        // unset filter now means "all". Settled decision Q-009 (integration/DECISIONS-SETTLED.md): the Mod Type, Region and
        // Version combos are stored only, as in the old app (MainWindow.cs:2705-2730, ledger MW1-140 to MW1-142). They are
        // filled and kept, but do not filter the rows. InstalledFilterRules.RowPasses is not called from here.
        private void ApplyFilters()
        {
            string platform = Chosen(comboPlatform);
            string category = Chosen(comboCategory);
            string name = textName.Text.Trim();

            shownRows.Clear();
            DataTable table = new DataTable();
            table.Columns.Add("Key", typeof(string));
            table.Columns.Add(PageUi.Text(localizer, "PLATFORM", "Platform"), typeof(string));
            table.Columns.Add(PageUi.Text(localizer, "CATEGORY", "Category"), typeof(string));
            table.Columns.Add(PageUi.Text(localizer, "NAME", "Name"), typeof(string));
            table.Columns.Add(PageUi.Text(localizer, "MOD_TYPE", "Mod Type"), typeof(string));
            table.Columns.Add(PageUi.Text(localizer, "REGION", "Region"), typeof(string));
            table.Columns.Add(PageUi.Text(localizer, "VERSION", "Version"), typeof(string));
            table.Columns.Add(PageUi.Text(localizer, "TOTAL_FILES", "Total Files"), typeof(string));
            table.Columns.Add(PageUi.Text(localizer, "INSTALLED_ON", "Installed On"), typeof(string));

            foreach (InstalledRowInfo row in allRows)
            {
                if (platform != null && !PageUi.EqualsIgnoreCase(row.PlatformText, platform))
                {
                    continue;
                }
                if (category != null && !PageUi.EqualsIgnoreCase(row.CategoryTitle, category))
                {
                    continue;
                }
                if (!PageUi.ContainsIgnoreCase(row.Name, name))
                {
                    continue;
                }
                if (checkTotalFiles.Checked && !PageUi.Compare(row.TotalFiles, (int)numberTotalFiles.Value, filesMode))
                {
                    continue;
                }
                if (pickerDate.Checked && !PageUi.Compare(row.DateInstalled, pickerDate.Value, dateMode))
                {
                    continue;
                }
                shownRows.Add(row);
                table.Rows.Add(
                    row.Key,
                    row.PlatformText,
                    row.CategoryTitle,
                    row.Name,
                    row.ModType,
                    row.Region,
                    row.Version,
                    // Old text (MainWindow.cs:2855): the count, then FILES when it is more than 1, otherwise FILE (so 0 reads "0 File").
                    row.TotalFiles + " " + (row.TotalFiles > 1 ? PageUi.Text(localizer, "FILES", "Files") : PageUi.Text(localizer, "FILE", "File")),
                    PageUi.FormatDate(row.DateInstalled, useRelativeTimes));
            }

            grid.HideColumn("Key");
            grid.DataSource = table;
            // Old GridViewInstalledFiles pins (MainWindow.cs:2884-2909): Platform 122, Category 250, Mod Type 132, Region 110, Version 92, Total Files 94, Installed On 100. Name fills.
            // The old grid had no Profile column (its ProfileId column was hidden), so the port's Profile column was removed.
            grid.ClearColumnWidths();
            grid.SetColumnWidth(PageUi.Text(localizer, "PLATFORM", "Platform"), 122);
            grid.SetColumnWidth(PageUi.Text(localizer, "CATEGORY", "Category"), 250);
            grid.SetColumnWidth(PageUi.Text(localizer, "MOD_TYPE", "Mod Type"), 132);
            grid.SetColumnWidth(PageUi.Text(localizer, "REGION", "Region"), 110);
            grid.SetColumnWidth(PageUi.Text(localizer, "VERSION", "Version"), 92);
            grid.SetColumnWidth(PageUi.Text(localizer, "TOTAL_FILES", "Total Files"), 94);
            grid.SetColumnWidth(PageUi.Text(localizer, "INSTALLED_ON", "Installed On"), 100);
            if (grid.RowCount > 0)
            {
                grid.SelectFirstRow();
            }
            UpdateButtons();
        }

        // ---- selection and commands ----

        private InstalledRowInfo SelectedRow()
        {
            string key = grid.GetSelectedValue("Key");
            if (key == null)
            {
                return null;
            }
            foreach (InstalledRowInfo row in shownRows)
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
            buttonDelete.Enabled = hasRow;
            buttonDetails.Enabled = hasRow;
            buttonUninstall.Enabled = hasRow && connectedProfileId.HasValue;
        }

        private void Grid_SelectionChanged(object sender, EventArgs e)
        {
            UpdateButtons();
        }

        // Double-click opens details here; in the old app it did nothing on this grid (ledger MW1-152, never wired).
        private void Grid_RowActivated(object sender, EventArgs e)
        {
            RaiseDetails();
        }

        private void ButtonDetails_Click(object sender, EventArgs e)
        {
            RaiseDetails();
        }

        private void RaiseDetails()
        {
            InstalledRowInfo row = SelectedRow();
            if (row == null)
            {
                return;
            }
            EventHandler<ItemEventArgs<InstalledRowInfo>> handler = ViewDetailsRequested;
            if (handler != null)
            {
                handler(this, new ItemEventArgs<InstalledRowInfo>(row));
            }
        }

        private void ButtonDelete_Click(object sender, EventArgs e)
        {
            InstalledRowInfo row = SelectedRow();
            if (row == null || dataSource == null)
            {
                return;
            }
            // Old TileItemInstalledFilesDeleteItem_ItemClick (MainWindow.cs:2487-2503): the keyed question, then the record is removed and
            // the keyed success message is shown (en_US: DELETE_ITEM_SUCCESS "Successfully deleted item.", caption DELETED "Deleted").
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
                dataSource.ForgetInstalled(row);
            }
            catch (Exception ex)
            {
                RaiseStatus("Could not remove the record: " + ex.Message, true);
                MessageBox.Show(this, ex.Message, PageUi.Text(localizer, "CONFIRM_DELETE", "Confirm Delete"), MessageBoxButtons.OK, MessageBoxIcon.Error);
                return;
            }
            MessageBox.Show(this,
                PageUi.Text(localizer, "DELETE_ITEM_SUCCESS", "Successfully deleted item."),
                PageUi.Text(localizer, "DELETED", "Deleted"),
                MessageBoxButtons.OK, MessageBoxIcon.Exclamation);
            EventHandler<ItemEventArgs<InstalledRowInfo>> handler = RecordForgotten;
            if (handler != null)
            {
                handler(this, new ItemEventArgs<InstalledRowInfo>(row));
            }
            Reload();
        }

        private void ButtonUninstall_Click(object sender, EventArgs e)
        {
            InstalledRowInfo row = SelectedRow();
            if (row == null)
            {
                return;
            }
            if (!connectedProfileId.HasValue)
            {
                // Old MainWindow.cs:2571: UNINSTALL_CONNECTION_REQUIREMENT (profile name and platform), caption ERROR, Exclamation icon.
                MessageBox.Show(this,
                    string.Format(PageUi.Text(localizer, "UNINSTALL_CONNECTION_REQUIREMENT", "You must be connected to: {0} ({1}) to uninstall the files."), row.ProfileName, row.PlatformText),
                    PageUi.Text(localizer, "ERROR", "Error"), MessageBoxButtons.OK, MessageBoxIcon.Exclamation);
                return;
            }
            if (connectedProfileId.Value != row.ProfileId)
            {
                // Old MainWindow.cs:2576: UNINSTALL_CONNECT_TO_REQUIRED_CONSOLE (profile name and platform), caption ERROR, Exclamation icon.
                MessageBox.Show(this,
                    string.Format(PageUi.Text(localizer, "UNINSTALL_CONNECT_TO_REQUIRED_CONSOLE", "These files were not installed on the connected console. Please connect to {0} ({1}) to uninstall them."), row.ProfileName, row.PlatformText),
                    PageUi.Text(localizer, "ERROR", "Error"), MessageBoxButtons.OK, MessageBoxIcon.Exclamation);
                return;
            }
            EventHandler<ItemEventArgs<InstalledRowInfo>> handler = UninstallRequested;
            if (handler != null)
            {
                handler(this, new ItemEventArgs<InstalledRowInfo>(row));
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
