using System;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Windows.Forms;
using ArisenStudio.Constants;
using ArisenStudio.Controls;
using ArisenStudio.Extensions;
using ArisenStudio.Forms.Dashboard;
using ArisenStudio.Forms.Dialogs;
using ArisenStudio.Io;
using ArisenStudio.Services.Extra;

namespace ArisenStudio.Shell
{
    /// <summary>
    /// Main window shell (S0, S1 and S6): a menu strip, an action strip holding the ribbon replacement commands, a status
    /// strip, and a split with the left navigation list and the page host. Stock WinForms defaults, no palette (D7/D8).
    /// Page keys are ShellPageKeys values. Host hooks not wired yet are listed in the S0S1 result file.
    /// UI thread only.
    /// </summary>
    internal sealed class ShellForm : Form
    {
        internal const string GroupGeneral = "general";
        internal const string GroupLibrary = "library";

        private readonly SplitContainer _split;
        private readonly NavListPanel _nav;
        private readonly PageHost _pages;
        private readonly RibbonHost _ribbonHost;
        private readonly RibbonBar _ribbon;
        private readonly DashboardPage _dashboard;
        private readonly AboutPage _about;
        private readonly StatusStrip _status;
        private readonly ToolStripStatusLabel _statusText;
        private readonly ToolStripStatusLabel _connectionText;
        private readonly ToolStripStatusLabel _currentGameHeader;
        private readonly ToolStripStatusLabel _currentGame;

        public ShellForm()
        {
            // Old MainWindow.Designer.cs:14604 Text = "Arisen Studio [Beta v3.0.0]". UpdateExtensions.CurrentVersionName gives the
            // same "Beta vX" form from the assembly version (may show four parts: UNVERIFIED until built).
            Text = "ModDeck [" + UpdateExtensions.CurrentVersionName + "]";
            // Old MainWindow.Designer.cs:14599 MinimumSize, :14581 ClientSize, :14602 CenterScreen. Fitted to the working area so
            // that a 1280 pixel wide display is not clipped. Strict parity would set the old values directly (see REPORT.md).
            Screen primary = Screen.PrimaryScreen;
            Rectangle work = primary == null ? Rectangle.Empty : primary.WorkingArea;
            Size chrome = new Size(SystemInformation.FrameBorderSize.Width * 2, SystemInformation.CaptionHeight + SystemInformation.FrameBorderSize.Height * 2);
            MinimumSize = WindowSizeDefaults.FitMinimumSize(WindowSizeDefaults.OldMinimumSize, work);
            ClientSize = WindowSizeDefaults.FitClientSize(WindowSizeDefaults.OldClientSize, work, chrome);
            StartPosition = FormStartPosition.CenterScreen;
            // The area behind the status strip: the window colour, not the stock control colour (CI run 18).
            BackColor = OldDarkSkin.Window;

            _nav = new NavListPanel { Dock = DockStyle.Fill };
            _pages = new PageHost { Dock = DockStyle.Fill };
            _split = new SplitContainer
            {
                Dock = DockStyle.Fill,
                FixedPanel = FixedPanel.Panel1,
                SplitterWidth = 1,
                BackColor = OldDarkSkin.Border
            };
            OldDarkSkin.MarkCustomColours(_split);
            _split.Panel1.Controls.Add(_nav);
            _split.Panel2.Controls.Add(_pages);
            _split.Panel1.BackColor = OldDarkSkin.Chrome;
            _split.Panel2.BackColor = OldDarkSkin.Window;
            OldDarkSkin.MarkCustomColours(_split.Panel1);
            OldDarkSkin.MarkCustomColours(_split.Panel2);

            _ribbonHost = new RibbonHost();
            _ribbon = new RibbonBar(_ribbonHost);
            _ribbon.CommandInvoked += OnRibbonCommand;

            _status = new StatusStrip
            {
                MinimumSize = new Size(0, 30),
                SizingGrip = false,
                Renderer = new StatusBarRenderer(() => _connected),
                BackColor = OldDarkSkin.Chrome,
                ForeColor = OldDarkSkin.TextMuted
            };
            OldDarkSkin.MarkCustomColours(_status);
            ToolStripStatusLabel headerStatus = new ToolStripStatusLabel("STATUS")
            {
                Name = "StatusLabelHeaderStatus",
                Margin = Padding.Empty,
                Padding = new Padding(12, 0, 4, 0),
                ForeColor = OldDarkSkin.TextSubtle
            };
            _statusText = new ToolStripStatusLabel("Idling...")
            {
                Name = "StatusLabelStatus",
                Spring = true,
                TextAlign = ContentAlignment.MiddleLeft,
                ForeColor = OldDarkSkin.TextMuted
            };
            _connectionText = new ToolStripStatusLabel("Not Connected")
            {
                Name = "StatusLabelHeaderIsConnected",
                Padding = new Padding(14, 0, 14, 0),
                ForeColor = OldDarkSkin.TextMuted
            };
            _currentGameHeader = new ToolStripStatusLabel("Current Game:")
            {
                Name = "StatusLabelHeaderCurrentGame",
                Visible = false,
                ForeColor = OldDarkSkin.TextSubtle
            };
            _currentGame = new ToolStripStatusLabel("None")
            {
                Name = "StatusLabelCurrentGame",
                Visible = false,
                Padding = new Padding(0, 0, 12, 0),
                ForeColor = OldDarkSkin.Text
            };
            _ = _status.Items.Add(headerStatus);
            _ = _status.Items.Add(_statusText);
            _ = _status.Items.Add(_currentGameHeader);
            _ = _status.Items.Add(_currentGame);
            _ = _status.Items.Add(_connectionText);

            // The "..." top-info dropdown (old barButtonItem1 / MenuTopInfo, MainWindow.Designer.cs:7297-7344) is removed: the
            // Windows main window (integration/visual-guide/windows-readme-dashboard.png) shows nothing at the top right except the
            // window controls, and its Send Feedback, Open Log Folder and About commands are in the ribbon's Help group now.

            _nav.LeafSelected += (s, e) => ShowResolvedPage(e.LeafKey);
            AddNavLeaf(null, ShellPageKeys.Dashboard, "Dashboard");
            _nav.AddGroup(GroupGeneral, "General");
            AddNavLeaf(GroupGeneral, ShellPageKeys.Downloads, "Downloads");
            AddNavLeaf(GroupGeneral, ShellPageKeys.InstalledFiles, "Installed Files");
            AddNavLeaf(GroupGeneral, ShellPageKeys.FileManager, "File Manager");
            AddNavLeaf(GroupGeneral, ShellPageKeys.Settings, "Settings");
            _nav.AddGroup(GroupLibrary, "Library");
            AddNavLeaf(GroupLibrary, ShellPageKeys.CustomMods, "Custom Mods");
            AddNavLeaf(GroupLibrary, ShellPageKeys.GameMods, "Game Mods");
            AddNavLeaf(GroupLibrary, ShellPageKeys.Homebrew, "Homebrew");
            AddNavLeaf(GroupLibrary, ShellPageKeys.Trainers, "Trainers");
            AddNavLeaf(GroupLibrary, ShellPageKeys.Resources, "Resources");
            AddNavLeaf(GroupLibrary, ShellPageKeys.PkgStore, "PKG Store");
            AddNavLeaf(GroupLibrary, ShellPageKeys.Games, "Games");
            AddNavLeaf(GroupLibrary, ShellPageKeys.GameSaves, "Game Saves");
            AddNavLeaf(GroupLibrary, ShellPageKeys.GameCheats, "Game Cheats");
            _about = new AboutPage();
            _pages.RegisterPage(ShellPageKeys.About, _about);

            // The real dashboard replaces the placeholder registered above under the same key (S2). It reads from the
            // empty stub data source until the shell supplies a real one (set _dashboard.DataSource, then ReloadAll).
            _dashboard = new DashboardPage();
            _dashboard.StatusMessage += (s, e) => SetStatusText(e.Message);
            _pages.RegisterPage(ShellPageKeys.Dashboard, _dashboard);

            Load += (s, e) =>
            {
                if (_split.Width >= 500)
                {
                    _split.SplitterDistance = 224;
                    _split.Panel1MinSize = 188;
                }
                _dashboard.ReloadAll();
                ShowPage(ShellPageKeys.Dashboard);
            };

            // Fill control first, then the strips, then the menu (the order the spike verified).
            Controls.Add(_split);
            Controls.Add(_ribbonHost);
            Controls.Add(_status);

            OldDarkSkin.Attach(this);

            _ribbonHost.UseBorderlessRenderers();
            _ribbonHost.ReportRibbonBorders();
            _status.Renderer = new StatusBarRenderer(() => _connected);
            _status.Padding = Padding.Empty;
            foreach (ToolStripItem item in _status.Items)
            {
                item.BackColor = Color.Transparent;
            }
            _status.Items["StatusLabelHeaderStatus"].ForeColor = OldDarkSkin.TextSubtle;
            _statusText.ForeColor = OldDarkSkin.TextMuted;
            _connectionText.ForeColor = OldDarkSkin.TextMuted;
        }

        /// <summary>
        /// The navigation list. Its SetLeafVisible, SetLeafCaption and SetGroupCaption are the platform and language hooks.
        /// </summary>
        public NavListPanel Navigation
        {
            get { return _nav; }
        }

        /// <summary>
        /// The page host. A slice replaces a placeholder with Pages.RegisterPage under the same key.
        /// </summary>
        public PageHost Pages
        {
            get { return _pages; }
        }

        /// <summary>
        /// The top action strip. It holds the ribbon replacement commands (S6); use Ribbon to change them.
        /// </summary>
        public ActionStrip Actions
        {
            get { return _ribbonHost.HeaderStrip; }
        }

        /// <summary>
        /// The ribbon replacement. Its SetCaption, SetEnabled, SetVisible, SetChecked and ApplyConsoleState are the
        /// language, platform and settings hooks.
        /// </summary>
        internal RibbonBar Ribbon
        {
            get { return _ribbon; }
        }

        /// <summary>
        /// The About page (S7). Call its SetVersion with the release date once the release list is loaded (MW3-137).
        /// </summary>
        internal AboutPage About
        {
            get { return _about; }
        }

        /// <summary>
        /// Raised for a ribbon command the shell does not carry out itself (connection, profiles, downloads folder, the
        /// PS3 and Xbox tools and webMAN/XBDM commands, update) and for the two check commands (Discord Presence and
        /// Install Mods to USB) after the shell has shown the Settings page. Without a subscriber an unhandled command only
        /// sets the status text. UI thread only.
        /// </summary>
        internal event EventHandler<RibbonCommandEventArgs> RibbonCommandRequested;

        /// <summary>
        /// Shows or hides the "New Update Available" button (old UpdateAvailable, MW1-027). UI thread only.
        /// </summary>
        public void SetUpdateAvailable(bool available)
        {
            _ribbon.SetUpdateAvailable(available);
        }

        /// <summary>
        /// Applies the connected platform and state to the tool commands (old EnableConsoleActions, MW3-148). A null platform
        /// means no console profile and hides every console tool. UI thread only.
        /// </summary>
        public void SetConsoleState(Platform? platform, bool connected, bool webManInstalled)
        {
            SetConnectionState(connected);
            _ribbon.ApplyConsoleState(platform, connected, webManInstalled);
        }

        /// <summary>
        /// Maps a nav leaf key to the page key shown for it (the platform choice for Game Mods and Homebrew, MW1-087 and MW1-088).
        /// Null means the page key is the leaf key.
        /// </summary>
        public Func<string, string> ResolvePageKey { get; set; }

        /// <summary>
        /// Shows a page. A nav leaf key selects its leaf (and so shows the page). Any other registered key, such as About,
        /// clears the nav selection and shows the page. Returns false for an unknown key. UI thread only.
        /// </summary>
        public bool ShowPage(string key)
        {
            if (_nav.SelectLeaf(key))
            {
                return true;
            }
            _nav.ClearLeafSelection();
            return _pages.ShowPage(key);
        }

        /// <summary>
        /// Sets the status text in the status strip. Null becomes an empty string. UI thread only.
        /// </summary>
        public void SetStatusText(string text)
        {
            _statusText.Text = text == null ? string.Empty : text;
        }

        private bool _connected;
        private string _connectedText = "Connected";
        private string _notConnectedText = "Not Connected";

        /// <summary>
        /// Sets the words the connection label shows. The old label used CONNECTED and NOT_CONNECTED (MainWindow.cs:10411-10416),
        /// so the shell passes the localised text. Null or empty keeps the English word. UI thread only.
        /// </summary>
        public void SetConnectionLabels(string connectedText, string notConnectedText)
        {
            _connectedText = string.IsNullOrEmpty(connectedText) ? "Connected" : connectedText;
            _notConnectedText = string.IsNullOrEmpty(notConnectedText) ? "Not Connected" : notConnectedText;
            _connectionText.Text = _connected ? _connectedText : _notConnectedText;
        }

        /// <summary>
        /// Shows the connection state with the current labels (SetConnectionLabels). Also sets the Connect and Disconnect
        /// commands. UI thread only.
        /// </summary>
        public void SetConnectionState(bool connected)
        {
            _connected = connected;
            _connectionText.Text = connected ? _connectedText : _notConnectedText;
            _connectionText.ForeColor = connected ? OldDarkSkin.Text : OldDarkSkin.TextMuted;
            _status.Invalidate();
            _ribbon.SetConnected(connected);
        }

        /// <summary>Shows the console profile name in the ribbon (old application button text). Null or empty clears it. UI thread only.</summary>
        public void SetProfileName(string name)
        {
            _ribbonHost.SetProfileName(name);
        }

        /// <summary>
        /// Sets the current game text. Null or empty becomes "None" (D-69). UI thread only.
        /// </summary>
        public void SetCurrentGame(string gameName)
        {
            _currentGame.Text = string.IsNullOrEmpty(gameName) ? "None" : gameName;
        }

        /// <summary>
        /// Shows or hides the current-game header and value. Hidden by default, as in the old app (MW2-039). UI thread only.
        /// </summary>
        public void SetCurrentGameVisible(bool visible)
        {
            _currentGameHeader.Visible = visible;
            _currentGame.Visible = visible;
        }

        private void AddNavLeaf(string groupKey, string leafKey, string caption)
        {
            _nav.AddLeaf(groupKey, leafKey, caption);
            _pages.RegisterPage(leafKey, new PlaceholderPage(caption));
        }

        /// <summary>Opens a web link only when WebLinks accepts it (http or https, no user info, within the length limit).</summary>
        private void OpenWebLink(string url)
        {
            if (!WebLinks.TryGetWebUri(url, out Uri uri))
            {
                SetStatusText("Link not opened: " + url);
                return;
            }

            OpenExternal(uri.AbsoluteUri);
        }

        private void OnRibbonCommand(object sender, RibbonCommandEventArgs e)
        {
            switch (e.CommandId)
            {
                case RibbonCommandIds.HeaderDonate:
                    OpenWebLink(Urls.DonatePatreon);
                    return;
                case RibbonCommandIds.SendFeedback:
                    OpenWebLink(AboutPage.ModDeckRepoUrl + "/issues/new/choose");
                    return;
                case RibbonCommandIds.HowToGuides:
                    if (MessageBox.Show(this, "Our How-To-Guides have been moved to our website at https://arisen.studio/guide\n\nWould you like to open the link in your browser?.", "How-To Guides", MessageBoxButtons.YesNo, MessageBoxIcon.Information) == DialogResult.Yes)
                    {
                        OpenWebLink(Urls.ProjectWebsite);
                    }
                    return;
                case RibbonCommandIds.RequestMods:
                    using (RequestModsDialog dialog = new RequestModsDialog()) { _ = dialog.ShowDialog(this); }
                    return;
                case RibbonCommandIds.AdvancedSettings:
                    _ = ShowPage(ShellPageKeys.Settings);
                    return;
                case RibbonCommandIds.About:
                    _ = ShowPage(ShellPageKeys.About);
                    return;
                case RibbonCommandIds.OpenLogFile:
                    OpenLogFile();
                    return;
                case RibbonCommandIds.OpenLogFolder:
                    SetStatusText("Opening Log folder...");
                    if (!Directory.Exists(UserFolders.Logs))
                    {
                        _ = Directory.CreateDirectory(UserFolders.Logs);
                    }
                    OpenExternal(UserFolders.Logs);
                    return;
                case RibbonCommandIds.DiscordPresence:
                case RibbonCommandIds.InstallModsToUsb:
                    // The old check items only jumped to the Settings page (MW1-038, MW1-039); the tab is not selected yet
                    // because SettingsPage has no public way to select a tab. The host may write the setting from the event.
                    _ = ShowPage(ShellPageKeys.Settings);
                    break;
            }

            EventHandler<RibbonCommandEventArgs> handler = RibbonCommandRequested;
            if (handler != null)
            {
                handler(this, e);
            }
            else if (!e.IsCheck)
            {
                SetStatusText(e.Caption + ": not available yet.");
            }
        }

        private void OpenLogFile()
        {
            SetStatusText("Opening Log file...");
            string logFile = Path.Combine(UserFolders.Logs, "latest.log");
            if (File.Exists(logFile))
            {
                try
                {
                    _ = Process.Start(new ProcessStartInfo(logFile) { UseShellExecute = true });
                }
                catch (Exception ex)
                {
                    SetStatusText("Failed to open Log file... " + ex.Message);
                    _ = MessageBox.Show(this, "Failed to open the log file.\nIt may have been deleted, that's ok.", "Error", MessageBoxButtons.OK, MessageBoxIcon.Error);
                }
            }
            else
            {
                SetStatusText("Failed to find Log file...");
                _ = MessageBox.Show(this, "Failed to find the log file.\nIt may have been deleted, that's ok.", "No Log File.", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        private void OpenExternal(string target)
        {
            try
            {
                _ = Process.Start(new ProcessStartInfo(target) { UseShellExecute = true });
            }
            catch (Exception ex)
            {
                SetStatusText("Could not open " + target + ": " + ex.Message);
            }
        }

        private void ShowResolvedPage(string leafKey)
        {
            string pageKey = ResolvePageKey == null ? leafKey : ResolvePageKey(leafKey);
            if (!_pages.ShowPage(pageKey))
            {
                _pages.ShowPage(leafKey);
            }
        }

        private sealed class StatusBarRenderer : ToolStripRenderer
        {
            private readonly Func<bool> _isConnected;

            public StatusBarRenderer(Func<bool> isConnected)
            {
                _isConnected = isConnected;
            }

            protected override void OnRenderToolStripBackground(ToolStripRenderEventArgs e)
            {
                using (SolidBrush brush = new SolidBrush(OldDarkSkin.Chrome))
                {
                    e.Graphics.FillRectangle(brush, e.AffectedBounds);
                }
            }

            protected override void OnRenderToolStripBorder(ToolStripRenderEventArgs e)
            {
                if (e == null || e.Graphics == null)
                {
                    return;
                }
                using (Pen pen = new Pen(OldDarkSkin.Border))
                {
                    e.Graphics.DrawLine(pen, 0, 0, e.AffectedBounds.Width, 0);
                }
            }

            protected override void OnRenderItemText(ToolStripItemTextRenderEventArgs e)
            {
                if (e == null || string.IsNullOrEmpty(e.Text))
                {
                    return;
                }

                if (e.Item != null && e.Item.Name == "StatusLabelHeaderIsConnected")
                {
                    bool connected = _isConnected != null && _isConnected();
                    Color dotColor = connected ? OldDarkSkin.StatusSuccess : OldDarkSkin.TextSubtle;
                    int dotSize = 7;
                    int dotX = Math.Max(2, e.TextRectangle.X - 12);
                    int dotY = e.TextRectangle.Y + (e.TextRectangle.Height - dotSize) / 2;
                    var prev = e.Graphics.SmoothingMode;
                    e.Graphics.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
                    try
                    {
                        using (SolidBrush dot = new SolidBrush(dotColor))
                        {
                            e.Graphics.FillEllipse(dot, dotX, dotY, dotSize, dotSize);
                        }
                    }
                    finally
                    {
                        e.Graphics.SmoothingMode = prev;
                    }
                }

                TextRenderer.DrawText(e.Graphics, e.Text, e.TextFont, e.TextRectangle, e.TextColor, e.TextFormat);
            }
        }
    }
}
