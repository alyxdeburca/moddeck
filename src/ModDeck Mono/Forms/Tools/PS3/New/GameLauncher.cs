using System;
using System.Collections.Generic;
using System.Drawing;
using System.Resources;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using ArisenStudio.Services.Adapters;

namespace ArisenStudio.Forms.Tools.PS3
{
    /// <summary>
    /// The PS3 Game Launcher (old Forms/Tools/PS3/GameLauncher.cs): the webMAN games listing of the console, so a game can be
    /// mounted and started. The old form showed the listing page in WebView2 and hid its search box and menu; it went
    /// game link → mount.ps3 → play.ps3 and closed. The port reads the same listing over HTTP (WebManGamesPage), shows the
    /// games in a list, and does the same steps with buttons:
    ///  - Mount: the game's mount address (what the old link opened).
    ///  - Play: the play address (old play.ps3), then the form closes, as the old one did.
    ///  - Double-click a game: Mount, then Play, then close (the old click).
    /// Status lines: the old texts (Loading games..., Successfully loaded games., the load error) and port-only texts for the
    /// mount and play steps. Requests run asynchronously with a timeout; closing the form cancels them.
    /// Threading: every async method takes its cancellation token once, at its start, so a request never reads a disposed
    /// source. Every async event handler runs through <see cref="RunSafely"/>, so no exception leaves an async void method.
    /// UNVERIFIED: needs a PS3 running webMAN (see the morning checklist).
    /// </summary>
    public class GameLauncher : Form
    {
        /// <summary>Set by FullShellIntegration.BuildDialogContext: true in smoke runs, so the listing is not requested.</summary>
        internal static bool NetworkDisabled { get; set; }

        private readonly ListView _list;
        private readonly ColumnHeader _columnName;
        private readonly Button _buttonMount;
        private readonly Button _buttonPlay;
        private readonly Button _buttonClose;
        private readonly ToolStripStatusLabel _status;
        private readonly List<WebManGameEntry> _games = new List<WebManGameEntry>();
        private readonly CancellationTokenSource _cts = new CancellationTokenSource();
        private string _mountedTitle;
        private bool _busy;

        public GameLauncher()
        {
            // Old designer (GameLauncher.Designer.cs:270-303): FixedDialog, not sizable, client 705 x 414, the page at 705 x 385 (:273).
            ToolFormSupport.ConfigureForm(this, false);
            Text = "Game Launcher (webMAN)";
            ClientSize = new Size(705, 414);

            _columnName = new ColumnHeader { Text = "Name", Width = 680 };
            _list = new ListView
            {
                Dock = DockStyle.Fill,
                View = View.Details,
                FullRowSelect = true,
                MultiSelect = false,
                HideSelection = false,
                HeaderStyle = ColumnHeaderStyle.Nonclickable,
                GridLines = false,
                TabIndex = 0
            };
            _list.Columns.Add(_columnName);
            _list.SelectedIndexChanged += (s, e) => UpdateButtons();
            _list.DoubleClick += (s, e) => RunSafely(ActivateSelectedAsync);
            _list.Resize += (s, e) => ResizeColumns();

            _buttonMount = new Button { Text = "Mount", Size = new Size(120, 28), Enabled = false, TabIndex = 1, Margin = new Padding(8, 4, 8, 4) };
            _buttonMount.Click += (s, e) => RunSafely(MountSelectedAsync);
            _buttonPlay = new Button { Text = "Play", Size = new Size(120, 28), Enabled = false, TabIndex = 2, Margin = new Padding(0, 4, 8, 4) };
            _buttonPlay.Click += (s, e) => RunSafely(PlayAsync);
            _buttonClose = new Button { Text = "Close", Size = new Size(120, 28), TabIndex = 3, Margin = new Padding(0, 4, 8, 4) };
            _buttonClose.Click += (s, e) => Close();

            FlowLayoutPanel buttonRow = new FlowLayoutPanel
            {
                Dock = DockStyle.Bottom,
                Height = 40,
                FlowDirection = FlowDirection.LeftToRight,
                WrapContents = false,
                Padding = new Padding(4, 0, 0, 0)
            };
            buttonRow.Controls.Add(_buttonMount);
            buttonRow.Controls.Add(_buttonPlay);
            buttonRow.Controls.Add(_buttonClose);

            Controls.Add(_list);
            Controls.Add(buttonRow);
            _status = ToolFormSupport.AddStatusBar(this);
            _status.Text = "Idle"; // old LabelStatus.Caption = "Idle" (GameLauncher.Designer.cs:130)
        }

        /// <summary>
        /// Localisation source for the texts. Null (the default) shows the English texts. Set it before the form is shown.
        /// </summary>
        public ResourceManager Language { get; set; }

        /// <summary>
        /// Address (IP) of the console running webMAN. Required; the form shows an error and closes without it.
        /// </summary>
        public string ConsoleAddress { get; set; }

        /// <summary>
        /// Kept for the host (DialogLauncher sets it). The native list does not use an embedded browser, so this is not read.
        /// </summary>
        public IPs3GameBrowser Browser { get; set; }

        protected override void OnLoad(EventArgs e)
        {
            base.OnLoad(e);
            RunSafely(LoadGamesAsync);
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            CancelRequests();
            base.OnFormClosing(e);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                CancelRequests();
                _cts.Dispose();
            }

            base.Dispose(disposing);
        }

        private void CancelRequests()
        {
            try
            {
                _cts.Cancel();
            }
            catch (ObjectDisposedException)
            {
                // Already disposed: nothing is running.
            }
        }

        /// <summary>
        /// Runs an async step from an event handler. An exception that is not handled inside the step is logged and shown in
        /// the status line; it never leaves the async void handler.
        /// </summary>
        private async void RunSafely(Func<Task> step)
        {
            try
            {
                await step();
            }
            catch (Exception ex)
            {
                ToolFormSupport.LogError(ex, "Game Launcher (PS3): unexpected error");
                if (!IsDisposed)
                {
                    SetStatus("Game Launcher (PS3): unexpected error");
                }
            }
        }

        private async Task LoadGamesAsync()
        {
            SetStatus("Loading games..."); // old GameLauncher.cs:25

            if (NetworkDisabled)
            {
                SetStatus("Downloads are off in smoke mode (no network).");
                return;
            }

            CancellationToken token = _cts.Token;

            try
            {
                if (string.IsNullOrWhiteSpace(ConsoleAddress))
                {
                    throw new InvalidOperationException("ConsoleAddress is not set.");
                }

                string html = await WebManGamesClient.GetTextAsync(WebManGamesPage.GamesListUrl(ConsoleAddress), token);
                List<WebManGameEntry> games = WebManGamesPage.Parse(html, ConsoleAddress);

                _games.Clear();
                _games.AddRange(games);
                FillList();

                if (games.Count == 0)
                {
                    SetStatus("No games were found on the console's games list.");
                }
                else
                {
                    SetStatus("Successfully loaded games."); // old GameLauncher.cs:29
                }
            }
            catch (Exception ex)
            {
                if (token.IsCancellationRequested || IsDisposed)
                {
                    return;
                }

                ToolFormSupport.LogError(ex, "Game Launcher (PS3): unable to load games");
                SetStatus("Game Launcher (PS3): Unable to load games"); // old GameLauncher.cs:33
                ToolFormSupport.ShowError(this, ToolFormSupport.Lookup(Language, "ERROR", "Error"), "Unable to load games"); // old :34
                Close();
            }
        }

        private void FillList()
        {
            _list.BeginUpdate();
            _list.Items.Clear();

            foreach (WebManGameEntry game in _games)
            {
                _list.Items.Add(new ListViewItem(game.Title) { Tag = game });
            }

            _list.EndUpdate();

            if (_list.Items.Count > 0)
            {
                _list.Items[0].Selected = true;
            }

            UpdateButtons();
        }

        private void ResizeColumns()
        {
            _columnName.Width = Math.Max(120, _list.ClientSize.Width - 4);
        }

        private WebManGameEntry SelectedGame()
        {
            return _list.SelectedItems.Count > 0 ? _list.SelectedItems[0].Tag as WebManGameEntry : null;
        }

        private void UpdateButtons()
        {
            if (IsDisposed)
            {
                return;
            }

            bool hasSelection = SelectedGame() != null;
            _buttonMount.Enabled = hasSelection && !_busy && !NetworkDisabled;
            _buttonPlay.Enabled = _mountedTitle != null && !_busy && !NetworkDisabled;
        }

        private void SetBusy(bool busy)
        {
            _busy = busy;
            UpdateButtons();
        }

        private async Task ActivateSelectedAsync()
        {
            WebManGameEntry game = SelectedGame();
            if (game == null || _busy || NetworkDisabled)
            {
                return;
            }

            // Old click behaviour: the game link mounted the game, the page then went to play.ps3 and the form closed.
            if (await MountAsync(game))
            {
                await PlayAsync();
            }
        }

        private async Task MountSelectedAsync()
        {
            WebManGameEntry game = SelectedGame();
            if (game != null)
            {
                _ = await MountAsync(game);
            }
        }

        private async Task<bool> MountAsync(WebManGameEntry game)
        {
            CancellationToken token = _cts.Token;
            SetBusy(true);
            try
            {
                SetStatus("Mounting " + game.Title + "...");
                await WebManGamesClient.SendAsync(game.Url, token);
                _mountedTitle = game.Title;
                SetStatus("Mounted " + game.Title + ". Press Play to start it.");
                return true;
            }
            catch (Exception ex)
            {
                if (token.IsCancellationRequested || IsDisposed)
                {
                    return false;
                }

                ToolFormSupport.LogError(ex, "Game Launcher (PS3): unable to mount " + game.Title);
                SetStatus("Unable to mount " + game.Title);
                ToolFormSupport.ShowError(this, ToolFormSupport.Lookup(Language, "ERROR", "Error"), "Unable to mount the game. Error: " + ex.Message);
                return false;
            }
            finally
            {
                if (!IsDisposed)
                {
                    SetBusy(false);
                }
            }
        }

        private async Task PlayAsync()
        {
            if (_mountedTitle == null)
            {
                SetStatus("Mount a game first.");
                return;
            }

            CancellationToken token = _cts.Token;
            string title = _mountedTitle;
            SetBusy(true);
            try
            {
                SetStatus("Starting " + title + "...");
                await WebManGamesClient.SendAsync(WebManGamesPage.PlayUrl(ConsoleAddress), token);
                SetStatus("Game started.");

                // Old: the form closed once the play page was reached (GameLauncher.cs:59-62).
                if (!IsDisposed)
                {
                    Close();
                }
            }
            catch (Exception ex)
            {
                if (token.IsCancellationRequested || IsDisposed)
                {
                    return;
                }

                ToolFormSupport.LogError(ex, "Game Launcher (PS3): unable to start the game");
                SetStatus("Unable to start " + title);
                ToolFormSupport.ShowError(this, ToolFormSupport.Lookup(Language, "ERROR", "Error"), "Unable to start the game. Error: " + ex.Message);
            }
            finally
            {
                if (!IsDisposed)
                {
                    SetBusy(false);
                }
            }
        }

        private void SetStatus(string text)
        {
            ToolFormSupport.SetStatusText(this, _status, text);
        }
    }
}
