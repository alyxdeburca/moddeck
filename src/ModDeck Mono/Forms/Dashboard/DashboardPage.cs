using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Windows.Forms;
using ArisenStudio.Controls;

namespace ArisenStudio.Forms.Dashboard
{
    /// <summary>
    /// The dashboard page (slice S2): favourite games and mods tiles, latest news, announcements, change log and
    /// statistics. The ad banner and the poll web view are not ported (decisions D3, D4).
    ///
    /// Use: create the page, set <see cref="DataSource"/> (and optionally <see cref="Platform"/>,
    /// <see cref="UseRelativeTimes"/>, <see cref="Localizer"/>), subscribe to the events, add it to the shell's page
    /// host, then call <see cref="ReloadAll"/>. Call <see cref="Platform"/> again whenever the connected profile
    /// changes (ledger MW3-149). Every <c>Load*</c> method is safe to call again at any time.
    /// The page never opens links, dialogs or other pages itself; it raises events and the shell acts.
    /// </summary>
    public class DashboardPage : UserControl
    {
        private const string GamesGroup = "games";
        private const string ModsGroup = "mods";

        private const string RefreshText = "Refresh";

        // ModDeck hardware dashboard card tokens: matte #141518 card surface with crisp 1 px #26292e machined border on #0c0d0f ground.
        private static readonly Color CardBack = OldDarkSkin.Panel;
        private const int CardRadius = 8;
        private const int CardPadding = 14;
        private static readonly Color CardMuted = OldDarkSkin.TextMuted;
        private static readonly Color ModTilePsAccent = OldDarkSkin.Accent;
        private static readonly Color ModTileXboxAccent = OldDarkSkin.StatusSuccess;
        private const string PreviousText = "Previous";
        private const string NextText = "Next";

        private IDashboardDataSource dataSource = new StubDashboardDataSource();
        private DashboardPlatform? platform;
        private bool useRelativeTimes;
        private Func<string, string> localizer;

        private readonly Panel favouritesHost = new Panel();
        private TilePanel favourites;
        // D2 (visual plan, CI run 16): "Our Favorite Mods" is its own card, as the old designer's PanelOurFavoriteMods.
        private readonly Panel favouriteModsHost = new Panel();
        private TilePanel favouriteMods;
        private readonly List<Image> ownedImages = new List<Image>();

        private readonly Label headerFavoriteGames = new BoldLabel();
        private readonly Label headerFavoriteMods = new BoldLabel();
        private readonly Label headerStatistics = new BoldLabel();
        private readonly Label headerChangeLog = new BoldLabel();
        private readonly Button buttonPrevious = new Button();
        private readonly Button buttonNext = new Button();

        private readonly DarkScrollPanel statsScroll = new DarkScrollPanel();
        private readonly FlowLayoutPanel statsHost = new FlowLayoutPanel();
        private readonly Label labelStatsSource = new Label();
        private readonly Label labelStatsSummary = new Label();
        private readonly DarkScrollPanel changeLogHost = new DarkScrollPanel();

        private IList<ReleaseInfo> releases = new List<ReleaseInfo>();
        private int releaseIndex;
        private Font headerFont;

        /// <summary>A favourite game tile was clicked. The shell opens the matching page and filter (ledger MW1-097).</summary>
        public event EventHandler<FavoriteGameEventArgs> FavoriteGameClicked;

        /// <summary>A favourite mod tile was clicked. The shell opens the mod details dialog (ledger MW1-100, MW3-113).</summary>
        public event EventHandler<FavoriteModEventArgs> FavoriteModClicked;

#pragma warning disable 67
        /// <summary>
        /// Retained for compatibility; upstream announcements are not displayed on the ModDeck dashboard.
        /// </summary>
        public event EventHandler<AnnouncementDismissedEventArgs> AnnouncementDismissed;
#pragma warning restore 67

        /// <summary>A URL in the ModDeck change log was clicked. The shell opens it (LinkText is the URL).</summary>
        public event LinkClickedEventHandler LinkClicked;

        /// <summary>A load failed or similar. The shell may show Message in its status bar.</summary>
        public event EventHandler<DashboardStatusEventArgs> StatusMessage;

        public DashboardPage()
        {
            SuspendLayout();

            Font = SystemFonts.MessageBoxFont;
            // Bold from the requested family when it has a bold face (AppFonts.Bold; Mono's message font has none, so new Font(Font, Bold) rendered regular).
            headerFont = AppFonts.Bold(Font);
            int gap = Math.Max(4, Font.Height / 2);
            Padding = new Padding(gap);

            // The page colour the cards are measured against (one step darker than CardBack, visual plan D1).
            BackColor = OldDarkSkin.Window;
            OldDarkSkin.MarkCustomColours(this);

            // Favourites: pinned card headers above responsive dark-scrolling tile grids.
            ConfigureHeader(headerFavoriteGames);
            ConfigureHeader(headerFavoriteMods);
            favouritesHost.Dock = DockStyle.Fill;
            favouritesHost.BackColor = CardBack;
            OldDarkSkin.MarkCustomColours(favouritesHost);
            favouriteModsHost.Dock = DockStyle.Fill;
            favouriteModsHost.BackColor = CardBack;
            OldDarkSkin.MarkCustomColours(favouriteModsHost);

            // Statistics card: uses DarkScrollPanel so even on compact screens there is never a light native scrollbar.
            ConfigureHeader(headerStatistics);
            ConfigureDarkHost(statsScroll);
            statsHost.AutoSize = true;
            statsHost.AutoSizeMode = AutoSizeMode.GrowAndShrink;
            statsHost.Dock = DockStyle.Top;
            statsHost.AutoScroll = false;
            statsHost.BorderStyle = BorderStyle.None;
            statsHost.Padding = Padding.Empty;
            statsHost.Margin = Padding.Empty;
            statsHost.FlowDirection = FlowDirection.TopDown;
            statsHost.WrapContents = false;
            statsHost.BackColor = CardBack;
            OldDarkSkin.MarkCustomColours(statsHost);
            statsScroll.Content.Controls.Add(statsHost);
            statsHost.SizeChanged += delegate { statsScroll.RefreshLayout(); };

            labelStatsSource.AutoSize = true;
            labelStatsSource.UseMnemonic = false;
            labelStatsSource.Dock = DockStyle.Fill;
            labelStatsSource.Margin = new Padding(0, 0, 0, 6);
            labelStatsSource.Font = Font;
            labelStatsSource.ForeColor = OldDarkSkin.TextSubtle;
            labelStatsSource.BackColor = CardBack;
            labelStatsSource.Text = "Source: Arisen Studio Database (db.arisen.studio)";
            OldDarkSkin.MarkCustomColours(labelStatsSource);

            labelStatsSummary.AutoSize = true;
            labelStatsSummary.UseMnemonic = false;
            labelStatsSummary.Dock = DockStyle.Fill;
            labelStatsSummary.Margin = new Padding(0, 0, 0, 6);
            labelStatsSummary.Font = headerFont;
            labelStatsSummary.ForeColor = OldDarkSkin.AccentHover;
            labelStatsSummary.BackColor = CardBack;
            OldDarkSkin.MarkCustomColours(labelStatsSummary);

            TableLayoutPanel statsBody = new TableLayoutPanel();
            statsBody.ColumnCount = 1;
            statsBody.RowCount = 3;
            statsBody.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
            statsBody.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            statsBody.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            statsBody.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));
            statsBody.Controls.Add(labelStatsSource, 0, 0);
            statsBody.Controls.Add(labelStatsSummary, 0, 1);
            statsBody.Controls.Add(statsScroll, 0, 2);

            // Change log card (ModDeck releases only).
            ConfigureHeader(headerChangeLog);
            buttonPrevious.Text = PreviousText;
            buttonPrevious.AutoSize = true;
            buttonPrevious.Click += ButtonPrevious_Click;
            buttonNext.Text = NextText;
            buttonNext.AutoSize = true;
            buttonNext.Click += ButtonNext_Click;
            ConfigureDarkHost(changeLogHost);
            changeLogHost.Content.Padding = new Padding(11);

            // Clean 2x2 ModDeck dashboard layout (upstream Arisen Studio news, announcements, and poll removed):
            // Left column (68%): Our Favorite Games (54%) above Our Favorite Mods (46%).
            // Right column (32%): Statistics (54%) above ModDeck Change Log (46%).
            TableLayoutPanel root = new TableLayoutPanel();
            root.Dock = DockStyle.Fill;
            root.BackColor = OldDarkSkin.Window;
            OldDarkSkin.MarkCustomColours(root);
            root.ColumnCount = 2;
            root.RowCount = 2;
            root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 68F));
            root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 32F));
            root.RowStyles.Add(new RowStyle(SizeType.Percent, 54F));
            root.RowStyles.Add(new RowStyle(SizeType.Percent, 46F));

            Control favouriteGamesSection = MakeSection(MakeHeaderRow(headerFavoriteGames), favouritesHost, gap);
            Control favouriteModsSection = MakeSection(MakeHeaderRow(headerFavoriteMods), favouriteModsHost, gap);
            Control statsSection = MakeSection(MakeHeaderRow(headerStatistics), statsBody, gap);
            Control changeLogSection = MakeSection(MakeHeaderRow(headerChangeLog, buttonPrevious, buttonNext), changeLogHost, gap);

            root.Controls.Add(favouriteGamesSection, 0, 0);
            root.Controls.Add(favouriteModsSection, 0, 1);
            root.Controls.Add(statsSection, 1, 0);
            root.Controls.Add(changeLogSection, 1, 1);
            Controls.Add(root);

            ApplyHeaderTexts();
            ShowEmptyChangeLog();

            ResumeLayout(true);
        }

        /// <summary>
        /// Where the page reads its data. Setting null installs the empty <see cref="StubDashboardDataSource"/>.
        /// Setting it does not reload; call <see cref="ReloadAll"/>.
        /// </summary>
        public IDashboardDataSource DataSource
        {
            get { return dataSource; }
            set { dataSource = value ?? new StubDashboardDataSource(); }
        }

        /// <summary>
        /// Platform of the connected profile. Favourites are filtered by it; null shows every platform.
        /// Setting it reloads the favourites and the games header (ledger MW3-149).
        /// </summary>
        public DashboardPlatform? Platform
        {
            get { return platform; }
            set
            {
                platform = value;
                LoadFavourites();
            }
        }

        /// <summary>
        /// Show "5 minutes ago" style times (the old Settings.UseRelativeTimes). Takes effect on the next load.
        /// </summary>
        public bool UseRelativeTimes
        {
            get { return useRelativeTimes; }
            set { useRelativeTimes = value; }
        }

        /// <summary>
        /// Optional text lookup, called with the old resource keys (OUR_FAVORITE_GAMES, OUR_FAVORITE_CATEGORIES,
        /// OUR_FAVORITE_MODS, LATEST_NEWS, ANNOUNCEMENTS, CHANGE_LOG, STATISTICS, STATS_DOWNLOADS, LAST_UPDATED,
        /// NO_ANNOUNCEMENTS). A null or empty answer falls back to the English text. Call <see cref="ApplyLanguage"/>
        /// after changing it.
        /// </summary>
        public Func<string, string> Localizer
        {
            get { return localizer; }
            set { localizer = value; }
        }

        /// <summary>
        /// Loads everything: favourites, announcements, change log, statistics and (in the background) the news
        /// (the old InitializeFinished calls, ledger MW1-105 to MW1-109).
        /// </summary>
        public void ReloadAll()
        {
            LoadFavourites();
            LoadAnnouncements();
            LoadChangeLog();
            LoadStatistics();
            StartNewsLoad();
        }

        /// <summary>Re-applies the captions from <see cref="Localizer"/> and reloads the parts that carry text (ledger MW2-029).</summary>
        public void ApplyLanguage()
        {
            ApplyHeaderTexts();
            LoadFavourites();
            LoadAnnouncements();
            LoadChangeLog();
            LoadStatistics();
            StartNewsLoad();
        }

        /// <summary>
        /// Rebuilds the "Our Favorite Games" and "Our Favorite Mods" tiles from the data source
        /// (ledger MW1-095 to MW1-100).
        /// </summary>
        public void LoadFavourites()
        {
            DisposeFavourites();

            headerFavoriteGames.Text = GamesHeaderText();
            headerFavoriteMods.Text = Localize("OUR_FAVORITE_MODS", "Our Favorite Mods");

            // One tile panel per card with pinned card headers above, so the TilePanel omits its own duplicate heading.
            TilePanel panel = new TilePanel();
            panel.Dock = DockStyle.Fill;
            panel.BackColor = CardBack;
            panel.AddGroup(GamesGroup, string.Empty);
            favourites = panel;
            favouritesHost.Controls.Add(panel);

            TilePanel modsPanel = new TilePanel();
            modsPanel.Dock = DockStyle.Fill;
            modsPanel.BackColor = CardBack;
            modsPanel.AddGroup(ModsGroup, string.Empty);
            favouriteMods = modsPanel;
            favouriteModsHost.Controls.Add(modsPanel);

            // The old app loads these tiles only when a console profile is set (MainWindow.cs:10384-10385, SetStatusConsole), and
            // filters them by that console's platform. With no console there are no tiles, as in the old app at start-up.
            if (!platform.HasValue)
            {
                return;
            }

            IList<FavoriteGameInfo> games = null;
            try
            {
                games = dataSource.GetFavoriteGames(platform);
            }
            catch (Exception ex)
            {
                ReportStatus("Could not load favourite games: " + ex.Message, ex);
            }

            if (games != null)
            {
                foreach (FavoriteGameInfo game in games)
                {
                    FavoriteGameInfo captured = game;
                    string subtitle = captured.TotalCount.ToString("N0") + (captured.Platform == DashboardPlatform.PS4 ? " Total Homebrew" : " Total Game Mods");
                    // Game tiles are wide, as the Windows "Our Favorite Games" banners (windows-readme-dashboard.png, about 248 x 120 px).
                    TileCard card = panel.AddTile(GamesGroup, captured.CategoryTitle, subtitle, TileSize.Wide, null,
                        delegate { FavoriteGameClicked?.Invoke(this, new FavoriteGameEventArgs(captured)); });
                    if (!string.IsNullOrWhiteSpace(captured.ImageUrl))
                    {
                        LoadTileImage(card, captured.ImageUrl, panel);
                    }
                }
            }

            IList<FavoriteModInfo> mods = null;
            try
            {
                mods = dataSource.GetFavoriteMods(platform);
            }
            catch (Exception ex)
            {
                ReportStatus("Could not load favourite mods: " + ex.Message, ex);
            }

            if (mods != null)
            {
                foreach (FavoriteModInfo mod in mods)
                {
                    FavoriteModInfo captured = mod;
                    TileCard modTile = modsPanel.AddTile(ModsGroup, captured.CategoryTitle, captured.ModName, TileSize.Normal, null,
                        delegate { FavoriteModClicked?.Invoke(this, new FavoriteModEventArgs(captured)); });
                    modTile.BackColor = OldDarkSkin.SurfaceRaised;
                    modTile.ForeColor = OldDarkSkin.Text;
                    modTile.AccentBarColor = captured.Platform == DashboardPlatform.Xbox360 ? ModTileXboxAccent : ModTilePsAccent;
                }
            }
        }

        /// <summary>
        /// Upstream Arisen Studio news feed is removed from the ModDeck dashboard; kept as a no-op for caller compatibility.
        /// </summary>
        public Task LoadNewsAsync()
        {
            return Task.CompletedTask;
        }

        /// <summary>
        /// Upstream Arisen Studio announcements are removed from the ModDeck dashboard; kept as a no-op for caller compatibility.
        /// </summary>
        public void LoadAnnouncements()
        {
        }

        /// <summary>Shows the newest ModDeck release on the change log card and resets the Previous and Next buttons.</summary>
        public void LoadChangeLog()
        {
            IList<ReleaseInfo> loaded = null;
            try
            {
                loaded = dataSource.GetReleases();
            }
            catch (NotSupportedException)
            {
                loaded = null;
            }
            catch (Exception ex)
            {
                ReportStatus("Could not load the change log: " + ex.Message, ex);
            }

            releases = loaded ?? new List<ReleaseInfo>();
            releaseIndex = 0;
            ShowRelease();
        }

        /// <summary>Rebuilds the statistics card (ledger MW1-107).</summary>
        public void LoadStatistics()
        {
            ClearHost(statsHost);

            DashboardStats stats = null;
            try
            {
                stats = dataSource.GetStatistics();
            }
            catch (Exception ex)
            {
                ReportStatus("Could not load statistics: " + ex.Message, ex);
            }

            if (stats == null)
            {
                labelStatsSummary.Text = string.Empty;
                return;
            }

            statsHost.SuspendLayout();
            foreach (StatGroup group in stats.Groups)
            {
                Label title = new BoldLabel();
                title.AutoSize = true;
                title.UseMnemonic = false;
                title.Font = headerFont;
                title.ForeColor = OldDarkSkin.Text;
                title.BackColor = CardBack;
                OldDarkSkin.MarkCustomColours(title);
                title.Margin = new Padding(0, Math.Max(4, Font.Height / 3), 0, 1);
                title.Text = group.Title ?? string.Empty;
                statsHost.Controls.Add(title);

                foreach (StatLine line in group.Lines)
                {
                    Label row = new Label();
                    row.AutoSize = true;
                    row.UseMnemonic = false;
                    row.Font = Font;
                    row.ForeColor = OldDarkSkin.TextMuted;
                    row.BackColor = CardBack;
                    OldDarkSkin.MarkCustomColours(row);
                    row.Margin = new Padding(0, 0, 0, 1);
                    row.Text = line.Count.ToString("N0") + " " + line.Label;
                    statsHost.Controls.Add(row);
                }
            }
            statsHost.ResumeLayout(true);
            statsScroll.RefreshLayout();

            string summary = string.Format(Localize("STATS_DOWNLOADS", "{0} Downloads"), stats.TotalDownloads.ToString("N0")) + " (Arisen Studio)";
            if (stats.LastUpdated.HasValue)
            {
                summary += Environment.NewLine + Localize("LAST_UPDATED", "Last Updated") + ": " + stats.LastUpdated.Value.ToLocalTime().ToShortDateString();
            }
            labelStatsSummary.Text = summary;
        }

        // ---- Header, section and host helpers -------------------------------------------------------------

        private void ConfigureHeader(Label label)
        {
            label.AutoSize = true;
            label.UseMnemonic = false;
            label.Font = headerFont;
            label.Anchor = AnchorStyles.Left;
        }

        // A text block with Balthus's dark owner-drawn scroll bar (DarkScrollPanel): the native bar is not used, the card colour
        // and border are the Windows card look. Items go into host.Content, not into the scroll panel itself.
        private static void ConfigureDarkHost(DarkScrollPanel host)
        {
            host.Dock = DockStyle.Fill;
            host.BorderStyle = BorderStyle.None;
            host.BackColor = CardBack;
            host.Content.BackColor = CardBack;
        }


        /// <summary>The height of every card header strip (the refresh button is 28 px).</summary>
        private const int HeaderRowHeight = 28;

        /// <summary>A one-row strip: the title takes the free width, the extras sit at the right edge.</summary>
        private static Control MakeHeaderRow(Label title, params Control[] extras)
        {
            TableLayoutPanel row = new TableLayoutPanel();
            row.AutoSize = false;
            row.Margin = Padding.Empty;
            row.Height = HeaderRowHeight;
            row.ColumnCount = 1 + extras.Length;
            row.RowCount = 1;
            row.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
            row.RowStyles.Add(new RowStyle(SizeType.Absolute, HeaderRowHeight));
            // The title fills its cell and is vertically centred, so the text is never clipped by the card edge (CI run 7: "Announcements"
            // and "Change Log" were cut off when the label was sized once).
            title.AutoSize = false;
            title.Dock = DockStyle.Fill;
            title.TextAlign = ContentAlignment.MiddleLeft;
            row.Controls.Add(title, 0, 0);
            for (int i = 0; i < extras.Length; i++)
            {
                row.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
                extras[i].Anchor = AnchorStyles.Right;
                row.Controls.Add(extras[i], i + 1, 0);
            }
            return row;
        }

        /// <summary>A header strip above a body. A null header gives a body-only section.</summary>
        private static Control MakeSection(Control headerRow, Control body, int gap)
        {
            // ModDeck machined card: #141518 surface with anti-aliased rounded fill + 1 px #26292e border on #0c0d0f ground.
            Panel frame = new Panel();
            frame.Dock = DockStyle.Fill;
            frame.Margin = new Padding(gap);
            frame.Padding = new Padding(5);
            frame.BackColor = OldDarkSkin.Window;
            OldDarkSkin.MarkCustomColours(frame);
            frame.Paint += delegate (object sender, PaintEventArgs e)
            {
                Rectangle r = frame.ClientRectangle;
                SkinShapes.Fill(e.Graphics, r, CardRadius, CardBack);
                SkinShapes.Outline(e.Graphics, r, CardRadius, OldDarkSkin.Border);
            };
            frame.Resize += delegate { frame.Invalidate(); };

            TableLayoutPanel section = new TableLayoutPanel();
            section.Dock = DockStyle.Fill;
            section.Margin = Padding.Empty;
            section.Padding = new Padding(CardPadding - 5);
            section.BackColor = CardBack;
            OldDarkSkin.MarkCustomColours(section);
            section.ColumnCount = 1;
            section.RowCount = 2;
            section.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
            if (headerRow != null)
            {
                headerRow.Dock = DockStyle.Fill;
                section.RowStyles.Add(new RowStyle(SizeType.Absolute, HeaderRowHeight + 6));
                section.Controls.Add(headerRow, 0, 0);
            }
            else
            {
                section.RowStyles.Add(new RowStyle(SizeType.Absolute, 0F));
            }
            body.Dock = DockStyle.Fill;
            section.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));
            section.Controls.Add(body, 0, 1);
            frame.Controls.Add(section);
            return frame;
        }

        /// <summary>
        /// Adds a Dock = Top item below the ones already there. Each new item is sent to the back of the z-order,
        /// which for docked controls means the bottom, so items read top to bottom in the order they were added.
        /// </summary>
        private static void AddStacked(Panel host, Control item)
        {
            host.Controls.Add(item);
            item.BringToFront();
        }

        private static void ClearHost(Control host)
        {
            host.SuspendLayout();
            for (int i = host.Controls.Count - 1; i >= 0; i--)
            {
                Control child = host.Controls[i];
                host.Controls.RemoveAt(i);
                child.Dispose();
            }
            host.ResumeLayout(true);
        }

        private string Localize(string key, string fallback)
        {
            if (localizer != null)
            {
                string value = localizer(key);
                if (!string.IsNullOrEmpty(value))
                {
                    return value;
                }
            }
            return fallback;
        }

        private string GamesHeaderText()
        {
            // PS4 favourites are categories of homebrew, not games (ledger MW1-095).
            if (platform == DashboardPlatform.PS4)
            {
                return Localize("OUR_FAVORITE_CATEGORIES", "Our Favorite Categories");
            }
            return Localize("OUR_FAVORITE_GAMES", "Our Favorite Games");
        }

        private void ApplyHeaderTexts()
        {
            headerFavoriteGames.Text = GamesHeaderText();
            headerFavoriteMods.Text = Localize("OUR_FAVORITE_MODS", "Our Favorite Mods");
            headerStatistics.Text = "Arisen Studio " + Localize("STATISTICS", "Statistics");
            headerChangeLog.Text = Localize("CHANGE_LOG", "Change Log");
            buttonPrevious.Text = Localize("LABEL_PREVIOUS", "Previous");
            buttonNext.Text = Localize("LABEL_NEXT", "Next");
        }

        private void ReportStatus(string message, Exception exception)
        {
            StatusMessage?.Invoke(this, new DashboardStatusEventArgs(message, exception));
        }

        private void ForwardLink(object sender, LinkClickedEventArgs e)
        {
            LinkClicked?.Invoke(this, e);
        }

        // ---- Favourites images ----------------------------------------------------------------------------

        /// <summary>Loads a tile cover in the background and sets it when it arrives, unless the tile is already gone.</summary>
        private async void LoadTileImage(TileCard card, string url, TilePanel owner)
        {
            try
            {
                Image image = await dataSource.LoadImageAsync(url);
                if (image == null)
                {
                    return;
                }

                if (IsDisposed || (owner != favourites && owner != favouriteMods) || card.IsDisposed)
                {
                    image.Dispose();
                    return;
                }

                ownedImages.Add(image);
                card.Image = image;
            }
            catch (Exception ex)
            {
                ReportStatus("Could not load a favourite image: " + ex.Message, ex);
            }
        }

        private void DisposeFavourites()
        {
            if (favourites != null)
            {
                favouritesHost.Controls.Remove(favourites);
                favourites.Dispose();
                favourites = null;
            }

            if (favouriteMods != null)
            {
                favouriteModsHost.Controls.Remove(favouriteMods);
                favouriteMods.Dispose();
                favouriteMods = null;
            }

            foreach (Image image in ownedImages)
            {
                image.Dispose();
            }
            ownedImages.Clear();
        }

        // ---- News, announcements, change log events -------------------------------------------------------

        private void StartNewsLoad()
        {
        }

        private void ButtonPrevious_Click(object sender, EventArgs e)
        {
            if (releaseIndex < releases.Count - 1)
            {
                releaseIndex++;
                ShowRelease();
            }
        }

        private void ButtonNext_Click(object sender, EventArgs e)
        {
            if (releaseIndex > 0)
            {
                releaseIndex--;
                ShowRelease();
            }
        }

        private void ShowRelease()
        {
            ClearHost(changeLogHost.Content);

            if (releases.Count == 0)
            {
                ShowEmptyChangeLog();
                return;
            }

            ReleaseInfo release = releases[releaseIndex];
            ChangeLogItem item = new ChangeLogItem(release.Name, FormatReleaseBody(release.Body), release.PublishedAt);
            item.LabelTimeStamp.Visible = false;
            item.UseRelativeTimes = useRelativeTimes;
            item.Dock = DockStyle.Top;
            item.HyperlinkClick += ForwardLink;
            changeLogHost.Content.Controls.Add(item);
            changeLogHost.RefreshLayout();

            buttonPrevious.Enabled = releaseIndex < releases.Count - 1;
            buttonNext.Enabled = releaseIndex > 0;
        }

        private void ShowEmptyChangeLog()
        {
            ClearHost(changeLogHost.Content);
            Label empty = new Label();
            empty.AutoSize = true;
            empty.Dock = DockStyle.Top;
            empty.UseMnemonic = false;
            empty.Padding = new Padding(Math.Max(4, Font.Height / 2));
            empty.ForeColor = OldDarkSkin.TextMuted;
            empty.BackColor = CardBack;
            OldDarkSkin.MarkCustomColours(empty);
            empty.Text = "No ModDeck release information is available.";
            changeLogHost.Content.Controls.Add(empty);
            changeLogHost.RefreshLayout();
            buttonPrevious.Enabled = false;
            buttonNext.Enabled = false;
        }

        private static readonly Regex MarkdownLinkPattern = new Regex(@"\[([^\]]+)\]\((https?://[^)\s]+)\)", RegexOptions.Compiled);
        private static readonly Regex MarkdownHeadingPattern = new Regex(@"^#{1,6}\s+", RegexOptions.Compiled | RegexOptions.Multiline);
        private static readonly Regex MarkdownFencePattern = new Regex(@"```[a-zA-Z0-9_-]*\s*", RegexOptions.Compiled);

        /// <summary>Formats ModDeck GitHub release Markdown into clean readable plain text with clickable URLs.</summary>
        private static string FormatReleaseBody(string body)
        {
            string text = (body ?? string.Empty).Replace("\r\n", "\n").Trim();
            text = MarkdownLinkPattern.Replace(text, "$1 ($2)");
            text = MarkdownHeadingPattern.Replace(text, string.Empty);
            text = MarkdownFencePattern.Replace(text, string.Empty);
            text = text.Replace("**", string.Empty).Replace("`", string.Empty);
            text = Regex.Replace(text, @"^- ", "\u2022 ", RegexOptions.Multiline);
            return text.Trim();
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                DisposeFavourites();
                if (headerFont != null)
                {
                    headerFont.Dispose();
                    headerFont = null;
                }
            }
            base.Dispose(disposing);
        }
    }
}
