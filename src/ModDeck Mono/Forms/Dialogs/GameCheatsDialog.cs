using ArisenStudio.Controls;
using ArisenStudio.Constants;
using ArisenStudio.Database;
using ArisenStudio.Localization;
using ArisenStudio.Models.GameData.PS3;
using ArisenStudio.Runtime;
using Newtonsoft.Json;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Net.Http;
using System.Resources;
using System.Threading.Tasks;
using System.Windows.Forms;
using DarkSkin = ArisenStudio.Controls.OldDarkSkin;

namespace ArisenStudio.Forms.Dialogs.Details
{
    /// <summary>
    /// Lists the PS3 cheats for one game and applies the selected cheat.
    /// Stock WinForms port of the old DevExpress GameCheatsDialog (Forms/Dialogs/Details/GameCheatsDialog.Designer.cs).
    /// The layout follows the old designer: borderless 630x432 window, X close at (594,10), header at the top,
    /// the cheat list at (16,64), and the action buttons on the row at y 393. The list is a ListView where the old form had a grid.
    /// The dialog never talks to the console: Apply calls the ApplyCheat delegate and the host performs the writes.
    /// Set GameItem, Language and the delegates before the dialog is shown.
    /// </summary>
    internal class GameCheatsDialog : Form
    {
        private const string CheatsBaseUrl = "https://raw.githubusercontent.com/OhhSoWzrd/game-cheats/refs/heads/main/PS3/";
        private const string NoConsoleWriterText =
            "Applying a cheat needs a connection to the console, which is not available in this build.";

        private static readonly HttpClient HttpClient = ArisenStudio.Extensions.HttpExtensions.CreateStrictHttpClient();

        /// <summary>Set by FullShellIntegration.BuildDialogContext: true in smoke mode, so GetGameCheatsPS3 makes no request.</summary>
        internal static bool NetworkDisabled { get; set; }

        private readonly Label _labelGame;
        private readonly Label _labelVersion;
        private readonly Label _labelRegion;
        private readonly ListView _listCheats;
        private readonly ColumnHeader _columnName;
        private readonly Button _buttonConnect;
        private readonly Button _buttonApply;
        private readonly Button _buttonReport;
        private readonly Button _buttonHelp;

        private bool _isClosed;
        private Cheats _selectedCheatItem;

        public GameCheatsDialog()
        {
            // Old designer: Font Segoe UI 9.25pt (GameCheatsDialog.Designer.cs:356), ClientSize 630x432 (:351),
            // FormBorderStyle None (:358), IconOptions.ShowIcon false (:362), CenterParent (:369), Text "Game Cheats" (:370).
            Font = AppFonts.Create(9.25F, FontStyle.Regular);
            AutoScaleMode = AutoScaleMode.Dpi;
            Text = "Game Cheats";
            FormBorderStyle = FormBorderStyle.None;
            MaximizeBox = false;
            MinimizeBox = false;
            ShowIcon = false;
            StartPosition = FormStartPosition.CenterParent;
            ClientSize = new Size(630, 432);

            // Header: LabelGame bold 9.75 at (16,13) (LabelGame :186-197 with PanelTitle at (16,12) and offset (0,1));
            // LabelVersion bold 9 at (57,15) (:201-212, offset (41,3)); LabelRegion bold 9 at (113,15) (:216-228, offset (97,3)).
            // The label is never 0 wide: LoadHeader empties it when there is no GameItem, and a zero-width control cannot be drawn on Mono.
            _labelGame = new Label
            {
                Location = new Point(16, 13),
                AutoSize = true,
                UseMnemonic = false,
                Font = AppFonts.Create(9.75F, FontStyle.Bold),
                MinimumSize = new Size(1, 0),
                Text = "Game"
            };
            _labelVersion = new Label
            {
                Location = new Point(57, 15),
                AutoSize = true,
                UseMnemonic = false,
                Font = AppFonts.Create(9F, FontStyle.Bold),
                Text = "- Version"
            };
            _labelRegion = new Label
            {
                Location = new Point(113, 15),
                AutoSize = true,
                UseMnemonic = false,
                Font = AppFonts.Create(9F, FontStyle.Bold),
                Text = "(REGION)"
            };

            // The old form's separator under the header (SeparatorHeader at y 40, :232-239), drawn as a 1px line.
            Panel separator = new Panel
            {
                Location = new Point(16, 45),
                Size = new Size(598, 1),
                Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right,
                BackColor = DarkSkin.Border
            };

            // Old: GridControlCheats at (16,14) inside PanelAppsDetails at (0,50), so (16,64) 599x315 (:75-86).
            _columnName = new ColumnHeader { Text = "Name", Width = Font.Height * 20 };
            _listCheats = new ListView
            {
                Location = new Point(16, 64),
                Size = new Size(599, 315),
                Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right,
                View = View.Details,
                FullRowSelect = true,
                MultiSelect = false,
                HideSelection = false,
                HeaderStyle = ColumnHeaderStyle.Nonclickable,
                GridLines = false,
                TabIndex = 0
            };
            _listCheats.Columns.Add(_columnName);
            _listCheats.SelectedIndexChanged += ListCheats_SelectedIndexChanged;
            _listCheats.Resize += (s, e) => ResizeColumns();

            // Close: the old form's ImageClose at (594,10) 26x26 (:243-254). The image resource is not used here, so the X is drawn as text.
            Button buttonClose = new Button
            {
                Location = new Point(594, 10),
                Size = new Size(26, 26),
                Anchor = AnchorStyles.Top | AnchorStyles.Right,
                Text = "X",
                TabIndex = 4
            };
            // Dark, frameless close mark (the Windows dialog shows a plain glyph, not a bordered button).
            buttonClose.FlatStyle = FlatStyle.Flat;
            buttonClose.FlatAppearance.BorderSize = 0;
            buttonClose.BackColor = DarkSkin.Window;
            buttonClose.ForeColor = DarkSkin.Text;
            buttonClose.Click += (s, e) => Close();

            // Action row at y 393 (old PanelAppsItemActions at y 382, buttons at y 11 :262-337).
            // Apply (12) 123x28, Report Issue (142) 127x28, Help & Support (276) 152x28, all bold 9pt (:270-337).
            _buttonApply = new Button
            {
                Location = new Point(12, 393),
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
                Location = new Point(142, 393),
                Size = new Size(127, 28),
                Anchor = AnchorStyles.Bottom | AnchorStyles.Left,
                Font = AppFonts.Create(9F, FontStyle.Bold),
                Text = "Report Issue",
                TabIndex = 2
            };
            _buttonReport.Click += ButtonReport_Click;

            _buttonHelp = new Button
            {
                Location = new Point(276, 393),
                Size = new Size(152, 28),
                Anchor = AnchorStyles.Bottom | AnchorStyles.Left,
                Font = AppFonts.Create(9F, FontStyle.Bold),
                Text = "Help && Support",
                TabIndex = 3
            };
            _buttonHelp.Click += ButtonHelp_Click;

            // Port only: the old form connected on open (Release builds, GameCheatsDialog.cs:58-72). The port connects on click instead.
            _buttonConnect = new Button
            {
                Location = new Point(440, 393),
                Size = new Size(150, 28),
                Anchor = AnchorStyles.Bottom | AnchorStyles.Left,
                Font = AppFonts.Create(9F, FontStyle.Bold),
                Text = "Connect Console",
                TabIndex = 5
            };
            _buttonConnect.Click += ButtonConnect_Click;

            Controls.Add(_labelGame);
            Controls.Add(_labelVersion);
            Controls.Add(_labelRegion);
            Controls.Add(buttonClose);
            Controls.Add(separator);
            Controls.Add(_listCheats);
            Controls.Add(_buttonApply);
            Controls.Add(_buttonReport);
            Controls.Add(_buttonHelp);
            Controls.Add(_buttonConnect);
        }

        /// <summary>
        /// The game to show: its file name, title, region and version. Set it before the dialog is shown.
        /// </summary>
        public GameItemData GameItem { get; set; }

        /// <summary>
        /// The cheats for the game. Filled from the cheat file when the dialog loads; read it after the dialog has loaded.
        /// </summary>
        public GameCheatsData GameCheats { get; set; }

        /// <summary>
        /// Localisation source for the dialog texts. Null (the default) shows the English texts.
        /// </summary>
        public ResourceManager Language { get; set; }

        /// <summary>
        /// Starts the console connection flow. Called only when the user clicks Connect Console, never on open.
        /// Null (the default) makes Connect Console do nothing. Throw to report a failure: the dialog then shows the message and stays open.
        /// </summary>
        public Action ConnectConsole { get; set; }

        /// <summary>
        /// Applies one cheat to the console and returns true when every write succeeded.
        /// The host performs the writes: for each Offsets entry with Opcode "00002000", write the Value to the Offset as a 32-bit integer,
        /// where a zero Offset means the previous result. The AOB (byte array) branch of the old code was unreachable and is not ported.
        /// Null (the default) means no console writer is attached: Apply then shows a message and never reports success.
        /// </summary>
        public Func<Cheats, bool> ApplyCheat { get; set; }

        /// <summary>
        /// Raised when Report Issue is clicked. The host opens the issue report.
        /// </summary>
        public event EventHandler ReportIssueRequested;

        /// <summary>
        /// Opens a web address. Null (the default) uses Process.Start.
        /// </summary>
        public Action<string> OpenUrl { get; set; }

        protected override async void OnLoad(EventArgs e)
        {
            base.OnLoad(e);
            ApplyLanguage();
            ResizeColumns();

            try
            {
                _listCheats.Enabled = false;
                UseWaitCursor = true;

                GameCheats = await GetGameCheatsPS3(GameItem?.File);

                if (_isClosed)
                {
                    return;
                }

                // No console connection here: the dialog only lists the cheats. Connect Console starts the connection on click.
                LoadHeader();
                LoadCheats();
            }
            catch (Exception ex)
            {
                if (_isClosed)
                {
                    return;
                }

                AppHost.Logger?.Invoke(ex, "Unable to load game cheats.");
                _ = MessageBox.Show(this, string.Format("Unable to load game cheats. Error: {0}", ex.Message), Lookup("ERROR", "Error"), MessageBoxButtons.OK, MessageBoxIcon.Error);
                Close();
            }
            finally
            {
                if (!_isClosed && !IsDisposed)
                {
                    UseWaitCursor = false;
                    _listCheats.Enabled = true;
                }
            }
        }

        protected override void OnFormClosed(FormClosedEventArgs e)
        {
            _isClosed = true;
            base.OnFormClosed(e);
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

        public async Task<GameCheatsData> GetGameCheatsPS3(string fileName)
        {
            if (string.IsNullOrEmpty(fileName) || NetworkDisabled)
            {
                return new GameCheatsData { Cheats = new List<Cheats>() };
            }

            string response = await HttpClient.GetStringAsync(CheatsBaseUrl + fileName);
            return JsonConvert.DeserializeObject<GameCheatsData>(response) ?? new GameCheatsData { Cheats = new List<Cheats>() };
        }

        private void ApplyLanguage()
        {
            _buttonConnect.Text = Lookup("CONNECT_CONSOLE", "Connect Console");
            _buttonConnect.Enabled = ConnectConsole != null;
            _buttonApply.Text = Lookup("LABEL_APPLY_CHEAT", "Apply Cheat");
            _buttonReport.Text = Lookup("LABEL_REPORT_ISSUE", "Report Issue");
            _buttonHelp.Text = Lookup("LABEL_HELP_SUPPORT", "Help && Support");
        }

        private void LoadHeader()
        {
            _labelGame.Text = GameItem?.Game ?? string.Empty;
            _labelVersion.Text = "- " + (GameItem?.Version ?? string.Empty);
            _labelRegion.Text = "(" + (GameItem?.Region ?? string.Empty) + ")";
        }

        private void LoadCheats()
        {
            List<Cheats> cheats = GameCheats?.Cheats ?? new List<Cheats>();

            _listCheats.BeginUpdate();
            _listCheats.Items.Clear();
            foreach (Cheats cheat in cheats)
            {
                _listCheats.Items.Add(new ListViewItem(cheat.Name ?? string.Empty) { Tag = cheat });
            }
            _listCheats.EndUpdate();

            // Select the first cheat explicitly, so Apply and the selection agree when the dialog opens.
            _selectedCheatItem = cheats.Count > 0 ? cheats[0] : null;
            if (_listCheats.Items.Count > 0)
            {
                _listCheats.Items[0].Selected = true;
            }

            UpdateActionState();
        }

        private void UpdateActionState()
        {
            _buttonApply.Enabled = _selectedCheatItem != null;
        }

        /// <summary>
        /// Keeps the Name column filling the list width.
        /// </summary>
        private void ResizeColumns()
        {
            _columnName.Width = Math.Max(Font.Height * 8, _listCheats.ClientSize.Width - 4);
        }

        private void ListCheats_SelectedIndexChanged(object sender, EventArgs e)
        {
            _selectedCheatItem = _listCheats.SelectedItems.Count > 0
                ? _listCheats.SelectedItems[0].Tag as Cheats
                : null;
            UpdateActionState();
        }

        private void ButtonApply_Click(object sender, EventArgs e)
        {
            if (_selectedCheatItem == null)
            {
                return;
            }

            if (ContainsUnimplementedOpcodes(_selectedCheatItem))
            {
                _ = MessageBox.Show(this, Lookup("CHEAT_NOT_SUPPORTED", "This cheat can't be applied because it contains opcode that hasn't been implemented yet."), Lookup("ERROR", "Error"), MessageBoxButtons.OK, MessageBoxIcon.Exclamation);
                return;
            }

            if (ApplyCheat == null)
            {
                _ = MessageBox.Show(this, NoConsoleWriterText, Lookup("ERROR", "Error"), MessageBoxButtons.OK, MessageBoxIcon.Exclamation);
                return;
            }

            try
            {
                if (ApplyCheat(_selectedCheatItem))
                {
                    _ = MessageBox.Show(this, Lookup("CHEAT_APPLIED", "Successfully applied cheat to game."), Lookup("SUCCESS", "Success"), MessageBoxButtons.OK, MessageBoxIcon.Information);
                }
                else
                {
                    _ = MessageBox.Show(this, string.Format(Lookup("CHEAT_NOT_APPLIED", "Unable to apply cheat to game. Error: {0}"), "The console did not accept the cheat."), Lookup("ERROR", "Error"), MessageBoxButtons.OK, MessageBoxIcon.Exclamation);
                }
            }
            catch (Exception ex)
            {
                AppHost.Logger?.Invoke(ex, "Unable to apply cheat.");
                _ = MessageBox.Show(this, string.Format(Lookup("CHEAT_NOT_APPLIED", "Unable to apply cheat to game. Error: {0}"), ex.Message), Lookup("ERROR", "Error"), MessageBoxButtons.OK, MessageBoxIcon.Exclamation);
            }
        }

        /// <summary>
        /// The only place the dialog starts a console connection. It runs once per click; a failure shows the message and keeps the dialog open so the user can retry.
        /// </summary>
        private void ButtonConnect_Click(object sender, EventArgs e)
        {
            if (ConnectConsole == null)
            {
                return;
            }

            try
            {
                ConnectConsole();
            }
            catch (Exception ex)
            {
                AppHost.Logger?.Invoke(ex, "Unable to connect or attach using webMAN API.");
                _ = MessageBox.Show(this, string.Format("Unable to connect or attach using webMAN. You must have PS3MAPI enabled in your webMAN settings. Error: {0}", ex.Message), Lookup("ERROR", "Error"), MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        private void ButtonReport_Click(object sender, EventArgs e)
        {
            ReportIssueRequested?.Invoke(this, EventArgs.Empty);
        }

        private void ButtonHelp_Click(object sender, EventArgs e)
        {
            try
            {
                if (OpenUrl != null)
                {
                    OpenUrl(Urls.WebsiteHelp);
                }
                else
                {
                    _ = Process.Start(Urls.WebsiteHelp);
                }
            }
            catch (Exception ex)
            {
                AppHost.Logger?.Invoke(ex, "Unable to open the help page.");
            }
        }

        private static bool ContainsUnimplementedOpcodes(Cheats cheat)
        {
            return cheat.Offsets != null && cheat.Offsets.Exists(x => x != null && x.ContainsUnimplementedOpcodes());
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
