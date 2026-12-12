using ArisenStudio.Controls;
using ArisenStudio.Localization;
using ArisenStudio.Models.Database;
using ArisenStudio.Models.Resources;
using ArisenStudio.Runtime;
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Resources;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace ArisenStudio.Forms.Tools.PS3
{
    /// <summary>
    /// Stores a region for each PS3 game title, so the installer picks the matching game folder.
    /// Stock WinForms port of the old DevExpress GameRegions form (Forms/Tools/PS3/GameRegions.Designer.cs).
    /// The control positions are the old designer's (client 438x426 at 96 dpi, Segoe UI 9pt); the list is a ListView
    /// where the old form had a GridControl.
    /// Host hooks: Settings and Categories (data), IsConsoleConnected (enables Detect Regions),
    /// and ConsoleDirectoryExists (the FTP probe used by Detect Regions; unset by default).
    /// </summary>
    public class GameRegions : Form
    {
        private const string GameDirectoryPrefix = "/dev_hdd0/game/";

        // The old grid's "Game Region" column width (Designer code-behind GridViewGameRegions.Columns[1].Width = 125).
        private const int RegionColumnWidth = 125;

        private readonly Label _labelTitle;
        private readonly Label _labelRegion;
        private readonly DarkComboBox _comboTitle;
        private readonly DarkComboBox _comboRegion;
        private readonly Button _buttonAdd;
        private readonly ListView _listRegions;
        private readonly ColumnHeader _columnTitle;
        private readonly ColumnHeader _columnRegion;
        private readonly Button _buttonDelete;
        private readonly Button _buttonDeleteAll;
        private readonly Button _buttonDetect;
        private readonly Button _buttonSaveAll;

        // Game categories in the same order as the title combo, so the selected index maps straight to a category.
        private readonly List<CategoryItem> _gameCategories = new List<CategoryItem>();

        public GameRegions()
        {
            // Old designer: Font = Segoe UI 9F (GameRegions.Designer.cs:365), AutoScaleMode.Dpi, ClientSize 438x426 (:355).
            // Segoe UI is not installed on Linux, so WinForms uses its fallback family at the same size.
            Font = AppFonts.Create(9F, FontStyle.Regular);
            AutoScaleMode = AutoScaleMode.Dpi;
            ClientSize = new Size(438, 426);
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;
            ShowIcon = false;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.CenterParent;

            _listRegions = new ListView
            {
                Location = new Point(13, 12),
                Size = new Size(412, 224),
                Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right,
                View = View.Details,
                FullRowSelect = true,
                MultiSelect = false,
                HideSelection = false,
                HeaderStyle = ColumnHeaderStyle.Nonclickable,
                GridLines = false,
                TabIndex = 0
            };
            _columnTitle = new ColumnHeader { Text = "Game Title" };
            _columnRegion = new ColumnHeader { Text = "Game Region" };
            _listRegions.Columns.AddRange(new[] { _columnTitle, _columnRegion });
            // Dark rows and header like the old DevExpress grid (see DarkListRows in Forms/Dialogs/GameUpdatesFinder.cs).
            DarkListRows.Attach(_listRegions);

            // Old: ButtonDelete at (13,242) in PanelButtonsGameRegions, 64x24, disabled at start (Designer :149-161).
            _buttonDelete = new Button
            {
                Location = new Point(13, 242),
                Size = new Size(64, 24),
                Anchor = AnchorStyles.Top | AnchorStyles.Left,
                Enabled = false,
                TabIndex = 1,
                Text = "Delete"
            };
            // Old: ButtonDeleteAll at (72,0) in the same panel, 81x24, disabled at start (Designer :166-178).
            _buttonDeleteAll = new Button
            {
                Location = new Point(85, 242),
                Size = new Size(81, 24),
                Anchor = AnchorStyles.Top | AnchorStyles.Left,
                Enabled = false,
                TabIndex = 2,
                Text = "Delete All"
            };

            // Old: LabelGameTitle (12,288) and ComboBoxGameTitle (12,308) 276x24 (Designer :183-241).
            _labelTitle = new Label
            {
                Location = new Point(12, 288),
                Size = new Size(67, 15),
                Anchor = AnchorStyles.Top | AnchorStyles.Left,
                UseMnemonic = false
            };
            _comboTitle = new DarkComboBox
            {
                Location = new Point(12, 308),
                Size = new Size(276, 24),
                Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right,
                DropDownStyle = ComboBoxStyle.DropDownList,
                TabIndex = 3
            };

            // Old: LabelGameRegion (298,288) and ComboBoxGameRegion (298,308) 130x24, anchored top/right (Designer :200-226).
            _labelRegion = new Label
            {
                Location = new Point(298, 288),
                Size = new Size(82, 15),
                Anchor = AnchorStyles.Top | AnchorStyles.Right,
                UseMnemonic = false
            };
            _comboRegion = new DarkComboBox
            {
                Location = new Point(298, 308),
                Size = new Size(130, 24),
                Anchor = AnchorStyles.Top | AnchorStyles.Right,
                DropDownStyle = ComboBoxStyle.DropDownList,
                Enabled = false,
                TabIndex = 4
            };

            // Old: ButtonAddGameRegion in PanelButtonsNewRegion at (13,340) 412x24, the button itself 123x24 (Designer :245-285).
            _buttonAdd = new Button
            {
                Location = new Point(13, 340),
                Size = new Size(123, 24),
                Anchor = AnchorStyles.Top | AnchorStyles.Left,
                TabIndex = 5,
                Text = "Add Game Region"
            };

            // Old: ButtonDetectRegions at (13,390) 106x24, disabled until a console is connected (Designer :261-274).
            _buttonDetect = new Button
            {
                Location = new Point(13, 390),
                Size = new Size(106, 24),
                Anchor = AnchorStyles.Bottom | AnchorStyles.Left,
                Enabled = false,
                TabIndex = 7,
                Text = "Detect Regions"
            };

            // Old: ButtonSaveAll at (359,390) 68x24, anchored bottom/right (Designer :75-87).
            _buttonSaveAll = new Button
            {
                Location = new Point(359, 390),
                Size = new Size(68, 24),
                Anchor = AnchorStyles.Bottom | AnchorStyles.Right,
                TabIndex = 6,
                Text = "Save All"
            };

            Controls.Add(_listRegions);
            Controls.Add(_buttonDelete);
            Controls.Add(_buttonDeleteAll);
            Controls.Add(_labelTitle);
            Controls.Add(_comboTitle);
            Controls.Add(_labelRegion);
            Controls.Add(_comboRegion);
            Controls.Add(_buttonAdd);
            Controls.Add(_buttonDetect);
            Controls.Add(_buttonSaveAll);

            _comboTitle.SelectedIndexChanged += ComboTitle_SelectedIndexChanged;
            _buttonAdd.Click += ButtonAdd_Click;
            _listRegions.SelectedIndexChanged += ListRegions_SelectedIndexChanged;
            _listRegions.Resize += (s, e) => ResizeColumns();
            _buttonDelete.Click += ButtonDelete_Click;
            _buttonDeleteAll.Click += ButtonDeleteAll_Click;
            _buttonDetect.Click += ButtonDetectRegions_Click;
            _buttonSaveAll.Click += ButtonSaveAll_Click;

            ApplyLanguage();
        }

        /// <summary>
        /// Localisation source for the dialog texts. Null (the default) shows the English texts.
        /// Set it before the form is shown.
        /// </summary>
        public ResourceManager Language { get; set; }

        /// <summary>
        /// The settings whose GameRegionsPs3 list this form edits in memory. Defaults to the shared application settings.
        /// Saving to disk is the host's job.
        /// </summary>
        public SettingsData Settings { get; set; } = AppHost.Settings;

        /// <summary>
        /// The game categories with their supported regions. Without it the title list is empty.
        /// </summary>
        public CategoriesData Categories { get; set; }

        /// <summary>
        /// Returns true when a console is connected. Detect Regions is enabled only when this returns true.
        /// The default reports no console.
        /// </summary>
        public Func<bool> IsConsoleConnected { get; set; } = () => false;

        /// <summary>
        /// Probes a console path (for example /dev_hdd0/game/BLUS30001) and returns true when it exists.
        /// Detect Regions uses it. It is unset by default, so Detect Regions shows a "no console" message.
        /// </summary>
        public Func<string, Task<bool>> ConsoleDirectoryExists { get; set; }

        protected override void OnLoad(EventArgs e)
        {
            ApplyLanguage();
            _buttonDetect.Enabled = IsConsoleConnectedNow();
            LoadGameTitles();
            LoadSavedGameRegions();
            ResizeColumns();
            base.OnLoad(e);
        }

        private bool IsConsoleConnectedNow()
        {
            return IsConsoleConnected != null && IsConsoleConnected();
        }

        private void ApplyLanguage()
        {
            Text = Lookup("LABEL_GAME_REGIONS", "Game Regions");

            _labelTitle.Text = Lookup("LABEL_GAME_TITLE", "Game Title");
            _labelRegion.Text = Lookup("LABEL_GAME_REGION", "Game Region:");

            _buttonAdd.Text = "Add Game Region";
            _buttonDelete.Text = "Delete";
            _buttonDeleteAll.Text = "Delete All";
            _buttonDetect.Text = "Detect Regions";
            _buttonSaveAll.Text = "Save All";
        }

        private void LoadGameTitles()
        {
            _gameCategories.Clear();
            _comboTitle.Items.Clear();

            if (Categories?.Categories == null)
            {
                return;
            }

            foreach (CategoryItem category in Categories.Categories)
            {
                if (category.CategoryType != CategoryType.Game)
                {
                    continue;
                }

                _gameCategories.Add(category);
                _ = _comboTitle.Items.Add(category.Title ?? category.Id ?? "");
            }
        }

        /// <summary>
        /// Rebuilds the saved-region list from Settings and selects the first row.
        /// </summary>
        public void LoadSavedGameRegions()
        {
            _listRegions.BeginUpdate();
            _listRegions.Items.Clear();

            if (Settings?.GameRegionsPs3 != null)
            {
                foreach (GameRegion gameRegion in Settings.GameRegionsPs3)
                {
                    CategoryItem category = FindCategory(gameRegion.GameId);
                    string title = category != null && category.Title != null ? category.Title : gameRegion.GameId;

                    ListViewItem item = new ListViewItem(title ?? "");
                    _ = item.SubItems.Add(gameRegion.Region ?? "");
                    item.Tag = gameRegion;
                    _ = _listRegions.Items.Add(item);
                }
            }

            _listRegions.EndUpdate();

            if (_listRegions.Items.Count > 0)
            {
                _listRegions.Items[0].Selected = true;
                _listRegions.Items[0].Focused = true;
            }

            UpdateButtons();
        }

        /// <summary>
        /// The region column keeps the old 125 px width; the game title column takes the rest.
        /// </summary>
        private void ResizeColumns()
        {
            int width = _listRegions.ClientSize.Width;
            _columnRegion.Width = RegionColumnWidth;
            _columnTitle.Width = Math.Max(0, width - RegionColumnWidth);
        }

        private void UpdateButtons()
        {
            _buttonDelete.Enabled = _listRegions.SelectedItems.Count > 0;
            _buttonDeleteAll.Enabled = _listRegions.Items.Count > 0;
        }

        private CategoryItem FindCategory(string gameId)
        {
            if (string.IsNullOrEmpty(gameId) || Categories?.Categories == null)
            {
                return null;
            }

            try
            {
                return Categories.Categories.FirstOrDefault(c => string.Equals(c.Id, gameId, StringComparison.OrdinalIgnoreCase));
            }
            catch (Exception)
            {
                // A null entry in the category list throws here; treat it as not found.
                return null;
            }
        }

        private void ListRegions_SelectedIndexChanged(object sender, EventArgs e)
        {
            if (_listRegions.SelectedItems.Count > 0)
            {
                GameRegion gameRegion = _listRegions.SelectedItems[0].Tag as GameRegion;
                if (gameRegion != null)
                {
                    SelectGameTitleAndRegion(gameRegion);
                }
            }

            UpdateButtons();
        }

        private void SelectGameTitleAndRegion(GameRegion gameRegion)
        {
            int titleIndex = _gameCategories.FindIndex(c => string.Equals(c.Id, gameRegion.GameId, StringComparison.OrdinalIgnoreCase));
            _comboTitle.SelectedIndex = titleIndex;

            int regionIndex = -1;
            if (titleIndex != -1)
            {
                regionIndex = _comboRegion.Items.IndexOf(gameRegion.Region);
            }
            _comboRegion.SelectedIndex = regionIndex;
        }

        private void ComboTitle_SelectedIndexChanged(object sender, EventArgs e)
        {
            _comboRegion.Items.Clear();

            int index = _comboTitle.SelectedIndex;
            if (index != -1)
            {
                CategoryItem category = index < _gameCategories.Count ? _gameCategories[index] : null;
                string[] regions = category?.Regions ?? new string[0];
                foreach (string region in regions)
                {
                    _ = _comboRegion.Items.Add(region);
                }
            }

            _comboRegion.Enabled = index != -1;
        }

        private void ButtonAdd_Click(object sender, EventArgs e)
        {
            if (_comboTitle.SelectedIndex == -1)
            {
                ToolFormSupport.ShowWarning(this, "No Game Title", "You must first specify a game title.");
                return;
            }

            if (_comboRegion.SelectedIndex == -1)
            {
                ToolFormSupport.ShowWarning(this, "No Game Region", "You must specify a game region for this game title.");
                return;
            }

            int titleIndex = _comboTitle.SelectedIndex;
            CategoryItem category = titleIndex >= 0 && titleIndex < _gameCategories.Count ? _gameCategories[titleIndex] : null;
            if (category == null)
            {
                _ = MessageBox.Show(this, "The selected game title could not be found.", Lookup("ERROR", "Error"), MessageBoxButtons.OK, MessageBoxIcon.Error);
                return;
            }

            Settings.UpdateGameRegion(category.Id, _comboRegion.SelectedItem.ToString());
            LoadSavedGameRegions();
        }

        private void ButtonDelete_Click(object sender, EventArgs e)
        {
            if (_listRegions.SelectedItems.Count == 0)
            {
                return;
            }

            if (MessageBox.Show(this, "Do you really want to delete the selected saved game region?", "Delete", MessageBoxButtons.YesNo, MessageBoxIcon.Warning) == DialogResult.Yes)
            {
                GameRegion gameRegion = _listRegions.SelectedItems[0].Tag as GameRegion;
                if (gameRegion != null)
                {
                    _ = Settings.GameRegionsPs3.Remove(gameRegion);
                }

                LoadSavedGameRegions();
                _ = MessageBox.Show(this, "Saved game region has now been deleted.", Lookup("SUCCESS", "Success"), MessageBoxButtons.OK, MessageBoxIcon.Information);
            }
        }

        private void ButtonDeleteAll_Click(object sender, EventArgs e)
        {
            if (MessageBox.Show(this, "Do you really want to delete all of your saved game regions?", Lookup("CONFIRM", "Confirm"), MessageBoxButtons.YesNo, MessageBoxIcon.Warning) == DialogResult.Yes)
            {
                Settings.GameRegionsPs3.Clear();
                LoadSavedGameRegions();
                _ = MessageBox.Show(this, "All saved game regions have now been deleted.", Lookup("SUCCESS", "Success"), MessageBoxButtons.OK, MessageBoxIcon.Information);
            }
        }

        private void ButtonSaveAll_Click(object sender, EventArgs e)
        {
            foreach (ListViewItem item in _listRegions.Items)
            {
                GameRegion gameRegion = item.Tag as GameRegion;
                if (gameRegion == null)
                {
                    continue;
                }

                // Rows whose game is missing from the category list are skipped; they are already stored.
                CategoryItem category = FindCategory(gameRegion.GameId);
                if (category == null)
                {
                    continue;
                }

                string[] regions = category.Regions ?? new string[0];
                if (!regions.Contains(gameRegion.Region))
                {
                    ToolFormSupport.ShowWarning(this, "Invalid Region",
                        "Game Region: " + gameRegion.Region + " is not supported for Game Title: " + item.Text + "\n\nPlease change it to one that's supported for this game.");
                    return;
                }

                Settings.UpdateGameRegion(category.Id, gameRegion.Region);
            }

            _ = MessageBox.Show(this, "All game regions have now been saved.", Lookup("SUCCESS", "Success"), MessageBoxButtons.OK, MessageBoxIcon.Information);
            Close();
        }

        private async void ButtonDetectRegions_Click(object sender, EventArgs e)
        {
            if (ConsoleDirectoryExists == null)
            {
                ToolFormSupport.ShowWarning(this, Lookup("ERROR", "Error"), "Detecting regions needs a connection to the console, which is not available in this build.");
                return;
            }

            // The original warning says saved regions will be cleared, but it never cleared them; that is preserved here.
            if (MessageBox.Show(this, "All saved game regions will be cleared. Do you want to continue?", "Game Region", MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes)
            {
                return;
            }

            _buttonDetect.Enabled = false;
            try
            {
                foreach (CategoryItem category in _gameCategories)
                {
                    foreach (string region in category.Regions ?? new string[0])
                    {
                        bool exists = await ConsoleDirectoryExists(GameDirectoryPrefix + region);
                        if (IsDisposed)
                        {
                            return;
                        }

                        if (exists)
                        {
                            Settings.UpdateGameRegion(category.Id, region);
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                AppHost.Logger?.Invoke(ex, "Unable to detect game regions.");
                if (!IsDisposed)
                {
                    _ = MessageBox.Show(this, "Detecting regions failed: " + string.Format(Lookup("ERROR_OCCURRED", "An error occurred: {0}"), ex.Message), Lookup("ERROR", "Error"), MessageBoxButtons.OK, MessageBoxIcon.Error);
                }
            }
            finally
            {
                if (!IsDisposed)
                {
                    _buttonDetect.Enabled = IsConsoleConnectedNow();
                    LoadSavedGameRegions();
                }
            }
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
