using ArisenStudio.Controls;
using ArisenStudio.Localization;
using ArisenStudio.Models.Database;
using ArisenStudio.Runtime;
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Resources;
using System.Text;
using System.Windows.Forms;
using DarkSkin = ArisenStudio.Controls.OldDarkSkin;

namespace ArisenStudio.Forms.Dialogs.Details
{
    /// <summary>
    /// Colours of the old dark dialog, taken from the shared skin (Controls/Theme/OldDarkSkin.cs) so this dialog and every
    /// other ported dark dialog use one palette. The old designer sets the form to RGB(32,32,32) with RGB(241,241,241) text
    /// (GamePatchesDialog.Designer.cs:262-263). Buttons and the separator use the skin's panel and border colours.
    /// Revert: point these constants back at their own colour values.
    /// </summary>
    internal static class PatchesDialogColours
    {
        public static readonly Color Background = DarkSkin.Window;        // Designer :262, :91, :93 (32,32,32)
        public static readonly Color Foreground = DarkSkin.Text;          // Designer :263, :214 (241,241,241)
        public static readonly Color ButtonBackground = DarkSkin.Panel;   // MainWindow.Designer.cs:1795 panel colour (44,44,44)
        public static readonly Color ButtonBorder = DarkSkin.Border;      // skin border (70,70,70)
        public static readonly Color Separator = DarkSkin.Border;         // header separator, skin border
    }

    /// <summary>
    /// Lists the Xbox 360 patches for one game and applies the selected patch.
    /// Stock WinForms port of the old DevExpress GamePatchesDialog (Forms/Dialogs/Details/GamePatchesDialog.Designer.cs).
    /// The layout follows the old designer: borderless 650x400 window, X close at (613,10), header at the top, the patch
    /// list at (16,53) and the action buttons on the row at y 361. The list is a ListView where the old form had a grid.
    /// The dialog never talks to the console: Apply calls the ApplyPatch delegate and the host performs the memory writes.
    /// Set GamePatchItem, Language and ApplyPatch before the dialog is shown.
    /// </summary>
    internal class GamePatchesDialog : Form
    {
        private const string NoConsoleWriterText =
            "Applying a patch needs a connection to the console, which is not available in this build.";

        private readonly Label _labelGame;
        private readonly Label _labelTitleId;
        private readonly ListView _listPatches;
        private readonly ColumnHeader _columnName;
        private readonly ColumnHeader _columnAuthor;
        private readonly Button _buttonApply;
        private readonly Button _buttonReport;

        public GamePatchesDialog()
        {
            // Old designer: Font Segoe UI 9.25pt (:275), ClientSize 650x400 (:270), FormBorderStyle None (:277),
            // CenterParent (:288), Text "Game Cheats" (:289). Dark colours from PatchesDialogColours.
            Font = AppFonts.Create(9.25F, FontStyle.Regular);
            AutoScaleMode = AutoScaleMode.Dpi;
            Text = "Game Cheats";
            FormBorderStyle = FormBorderStyle.None;
            MaximizeBox = false;
            MinimizeBox = false;
            ShowIcon = false;
            StartPosition = FormStartPosition.CenterParent;
            ClientSize = new Size(650, 400);
            BackColor = PatchesDialogColours.Background;
            ForeColor = PatchesDialogColours.Foreground;

            // Header: LabelGame at (16,13) bold (LabelGame :171-182 with PanelRegion at (16,12), offset (0,1)).
            // LabelRegion (the TitleId text) at (57,15) (:186-198, offset (41,3)).
            // The labels are never 0 wide: LoadPatches empties them when there is no GamePatchItem, and a zero-width control cannot be drawn on Mono.
            _labelGame = new Label
            {
                Location = new Point(16, 13),
                AutoSize = true,
                UseMnemonic = false,
                Font = AppFonts.Create(9.75F, FontStyle.Bold),
                ForeColor = PatchesDialogColours.Foreground,
                MinimumSize = new Size(1, 0),
                Text = "Game"
            };
            _labelTitleId = new Label
            {
                Location = new Point(57, 15),
                AutoSize = true,
                UseMnemonic = false,
                Font = AppFonts.Create(9F, FontStyle.Bold),
                ForeColor = PatchesDialogColours.Foreground,
                MinimumSize = new Size(1, 0),
                Text = "(TitleId)"
            };

            // The old form's separator under the header (SeparatorHeader at y 40, :132-138), drawn as a 1px line.
            Panel separator = new Panel
            {
                Location = new Point(16, 45),
                Size = new Size(618, 1),
                Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right,
                BackColor = PatchesDialogColours.Separator
            };

            // Old: PanelDetails at (0,50) and GridControlCheats at (16,3) inside it, so (16,53) 620x297 (:64-83).
            _columnName = new ColumnHeader { Text = "Name", Width = Font.Height * 20 };
            _columnAuthor = new ColumnHeader { Text = "Author", Width = 130 };   // Old grid column 1: MinWidth and MaxWidth 130 (GamePatchesDialog.cs:60-61)
            _listPatches = new ListView
            {
                Location = new Point(16, 53),
                Size = new Size(620, 297),
                Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right,
                View = View.Details,
                FullRowSelect = true,
                MultiSelect = false,
                HideSelection = false,
                HeaderStyle = ColumnHeaderStyle.Nonclickable,
                GridLines = false,
                BackColor = PatchesDialogColours.Background,
                ForeColor = PatchesDialogColours.Foreground,
                BorderStyle = BorderStyle.None,
                TabIndex = 0
            };
            _listPatches.Columns.AddRange(new[] { _columnName, _columnAuthor });
            _listPatches.SelectedIndexChanged += ListPatches_SelectedIndexChanged;
            _listPatches.Resize += (s, e) => ResizeColumns();

            // Action row at y 361 (old PanelActions at y 350, buttons at y 11 :204-257). Apply (12) 123x28, Report Issue (143) 127x28.
            _buttonApply = new Button
            {
                Location = new Point(12, 361),
                Size = new Size(123, 28),
                Anchor = AnchorStyles.Bottom | AnchorStyles.Left,
                Enabled = false,
                Font = AppFonts.Create(9F, FontStyle.Bold),
                Text = "Apply Cheat",
                TabIndex = 1
            };
            _buttonApply.Click += ButtonApply_Click;

            _buttonReport = new Button
            {
                Location = new Point(143, 361),
                Size = new Size(127, 28),
                Anchor = AnchorStyles.Bottom | AnchorStyles.Left,
                Font = AppFonts.Create(9F, FontStyle.Bold),
                Text = "Report Issue",
                TabIndex = 2
            };
            _buttonReport.Click += ButtonReport_Click;
            StyleButton(_buttonApply);
            StyleButton(_buttonReport);

            // Close: the old form's ImageClose at (613,10) 26x26 (:143-154). The image resource is not used here, so the X is drawn as text.
            Button buttonClose = new Button
            {
                Location = new Point(613, 10),
                Size = new Size(26, 26),
                Anchor = AnchorStyles.Top | AnchorStyles.Right,
                Text = "X",
                TabIndex = 3
            };
            StyleButton(buttonClose);
            // The Windows dialog's close mark is a plain glyph with no frame (MainWindow-style chrome): no border.
            buttonClose.FlatAppearance.BorderSize = 0;
            buttonClose.BackColor = PatchesDialogColours.Background;
            buttonClose.Click += (s, e) => Close();

            Controls.Add(_labelGame);
            Controls.Add(_labelTitleId);
            Controls.Add(buttonClose);
            Controls.Add(separator);
            Controls.Add(_listPatches);
            Controls.Add(_buttonApply);
            Controls.Add(_buttonReport);
        }

        /// <summary>
        /// The game and its patches. Set it before the dialog is shown. A null value or an empty patch list shows an empty list.
        /// </summary>
        public GamePatchItemData GamePatchItem { get; set; }

        /// <summary>
        /// Localisation source for the dialog texts. Null (the default) shows the English texts.
        /// </summary>
        public ResourceManager Language { get; set; }

        /// <summary>
        /// Applies one patch to the console and returns true when the console accepted every write.
        /// The host performs the Be8, Be16 and Be32 writes (WriteByte, WriteUInt16, WriteUInt32), each list null-checked.
        /// Null (the default) means no console writer is attached: Apply then shows a message and never reports success.
        /// </summary>
        public Func<Patch, bool> ApplyPatch { get; set; }

        private Patch SelectedPatchItem { get; set; }

        protected override void OnLoad(EventArgs e)
        {
            ApplyLanguage();
            LoadPatches();
            ResizeColumns();
            base.OnLoad(e);
        }

        protected override bool ProcessDialogKey(Keys keyData)
        {
            if (ModifierKeys == Keys.None && keyData == Keys.Escape)
            {
                Close();
                return true;
            }

            return base.ProcessDialogKey(keyData);
        }

        /// <summary>
        /// Flat, dark button so the colours from <see cref="PatchesDialogColours"/> show on stock WinForms.
        /// </summary>
        private static void StyleButton(Button button)
        {
            button.FlatStyle = FlatStyle.Flat;
            button.BackColor = PatchesDialogColours.ButtonBackground;
            button.ForeColor = PatchesDialogColours.Foreground;
            button.FlatAppearance.BorderColor = PatchesDialogColours.ButtonBorder;
        }

        private void ApplyLanguage()
        {
            _buttonApply.Text = Lookup("LABEL_APPLY_CHEAT", "Apply Cheat");
            _buttonReport.Text = Lookup("LABEL_REPORT_ISSUE", "Report Issue");
        }

        private void LoadPatches()
        {
            GamePatchItemData game = GamePatchItem;
            List<Patch> patches = game?.Patch ?? new List<Patch>();

            _labelGame.Text = game?.TitleName ?? string.Empty;
            _labelTitleId.Text = game == null ? string.Empty : "(" + game.TitleId + ")";

            _listPatches.BeginUpdate();
            _listPatches.Items.Clear();
            foreach (Patch patch in patches)
            {
                string[] values = { patch.Name ?? string.Empty, patch.Author ?? string.Empty };
                _listPatches.Items.Add(new ListViewItem(values) { Tag = patch });
            }
            _listPatches.EndUpdate();

            // Select the first patch explicitly, so Apply and the selection agree when the dialog opens.
            SelectedPatchItem = patches.Count > 0 ? patches[0] : null;
            if (_listPatches.Items.Count > 0)
            {
                _listPatches.Items[0].Selected = true;
            }

            UpdateActionState();
        }

        private void UpdateActionState()
        {
            _buttonApply.Enabled = SelectedPatchItem != null;
        }

        /// <summary>
        /// Keeps the Name column filling the list width after the fixed Author column.
        /// </summary>
        private void ResizeColumns()
        {
            _columnName.Width = Math.Max(Font.Height * 8, _listPatches.ClientSize.Width - _columnAuthor.Width - 4);
        }

        private void ListPatches_SelectedIndexChanged(object sender, EventArgs e)
        {
            SelectedPatchItem = _listPatches.SelectedItems.Count > 0
                ? _listPatches.SelectedItems[0].Tag as Patch
                : null;
            UpdateActionState();
        }

        private void ButtonApply_Click(object sender, EventArgs e)
        {
            if (SelectedPatchItem == null)
            {
                _ = MessageBox.Show(this, Lookup("CHOOSE_PATCH_FIRST", "Choose a patch first."), Lookup("ERROR", "Error"), MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }

            if (ApplyPatch == null)
            {
                _ = MessageBox.Show(this, NoConsoleWriterText, Lookup("ERROR", "Error"), MessageBoxButtons.OK, MessageBoxIcon.Exclamation);
                return;
            }

            try
            {
                if (ApplyPatch(SelectedPatchItem))
                {
                    _ = MessageBox.Show(this, Lookup("CHEAT_APPLIED", "Successfully applied cheat to game."), Lookup("SUCCESS", "Success"), MessageBoxButtons.OK, MessageBoxIcon.Information);
                }
                else
                {
                    _ = MessageBox.Show(this, string.Format(Lookup("CHEAT_NOT_APPLIED", "Unable to apply cheat to game. Error: {0}"), "The console did not accept the patch."), Lookup("ERROR", "Error"), MessageBoxButtons.OK, MessageBoxIcon.Exclamation);
                }
            }
            catch (Exception ex)
            {
                AppHost.Logger?.Invoke(ex, "Unable to apply patch for Xbox 360.");
                _ = MessageBox.Show(this, string.Format(Lookup("CHEAT_NOT_APPLIED", "Unable to apply cheat to game. Error: {0}"), ex.Message), Lookup("ERROR", "Error"), MessageBoxButtons.OK, MessageBoxIcon.Exclamation);
            }
        }

        private void ButtonReport_Click(object sender, EventArgs e)
        {
            // Same text as the old form. It opens nothing; the issue link is handled by the host.
            StringBuilder message = new StringBuilder()
                .Append("You will now be redirected to our GitHub Issues page for ArisenStudio. All details will be automatically filled for you. Please provide information about the issue to help us fix your problem.\n")
                .AppendLine("Click the 'Submit' button to open a new issue which can help us fix any problems.");

            _ = MessageBox.Show(message.ToString(), "Opening GitHub Issues", MessageBoxButtons.OK, MessageBoxIcon.Information);

            // Kirchner sweep (board 292): the host opens the issue page. Same pattern as GameCheatsDialog.ReportIssueRequested.
            // The subscription is made in Forms/Shell/Wiring/DialogLauncher.cs (shell owner; requested on the board).
            ReportIssueRequested?.Invoke(this, EventArgs.Empty);
        }

        /// <summary>Raised after the user has read the notice, so the host can open the GitHub Issues page.</summary>
        public event EventHandler ReportIssueRequested;

        /// <summary>
        /// Returns the localised text for a key, or the English fallback when there is no language source or no value.
        /// </summary>
        private string Lookup(string key, string fallback)
        {
            return DialogText.Get(Language, key, fallback);
        }
    }
}
