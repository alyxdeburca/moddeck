using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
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

        private readonly Label headerNews = new BoldLabel();
        private readonly Label headerAnnouncements = new BoldLabel();
        private readonly Label headerChangeLog = new BoldLabel();
        private readonly Label headerStatistics = new BoldLabel();
        private readonly Label headerPoll = new BoldLabel();
        private readonly Label labelPollNote = new Label();
        private readonly Button linkRefreshNews = new Button();
        private readonly ToolTip refreshTip = new ToolTip();
        private Font pollNoteFont;
        private readonly Button buttonPrevious = new Button();
        private readonly Button buttonNext = new Button();

        private readonly DarkScrollPanel newsHost = new DarkScrollPanel();
        private readonly DarkScrollPanel announcementsItemsHost = new DarkScrollPanel();
        private readonly NoAnnouncementsItem noAnnouncements = new NoAnnouncementsItem();
        private readonly DarkScrollPanel changeLogHost = new DarkScrollPanel();
        private readonly FlowLayoutPanel statsHost = new FlowLayoutPanel();
        private readonly Label labelStatsSummary = new Label();

        private IList<ReleaseInfo> releases = new List<ReleaseInfo>();
        private int releaseIndex;
        private int newsTicket;
        private Font headerFont;

        /// <summary>A favourite game tile was clicked. The shell opens the matching page and filter (ledger MW1-097).</summary>
        public event EventHandler<FavoriteGameEventArgs> FavoriteGameClicked;

        /// <summary>A favourite mod tile was clicked. The shell opens the mod details dialog (ledger MW1-100, MW3-113).</summary>
        public event EventHandler<FavoriteModEventArgs> FavoriteModClicked;

        /// <summary>
        /// An announcement was dismissed. The page has already told <see cref="DataSource"/>; this is a notification
        /// so the shell can save its settings.
        /// </summary>
        public event EventHandler<AnnouncementDismissedEventArgs> AnnouncementDismissed;

        /// <summary>A URL in a news item, announcement or the change log was clicked. The shell opens it (LinkText is the URL).</summary>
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

            // Favourites: tile groups are rebuilt on every load.
            favouritesHost.Dock = DockStyle.Fill;
            favouriteModsHost.Dock = DockStyle.Fill;

            // News card.
            ConfigureHeader(headerNews);
            // The Refresh control is the Windows refresh icon (windows-readme-dashboard.png, top right of Latest News); its
            // caption is the tooltip and the accessible name.
            linkRefreshNews.FlatStyle = FlatStyle.Flat;
            linkRefreshNews.FlatAppearance.BorderSize = 0;
            linkRefreshNews.Size = new Size(28, 28);
            linkRefreshNews.Image = ArisenStudio.Forms.Pages.PageIcons.Get(ArisenStudio.Forms.Pages.PageIcons.Refresh);
            if (linkRefreshNews.Image == null)
            {
                linkRefreshNews.AutoSize = true;
                linkRefreshNews.Text = RefreshText;
            }
            linkRefreshNews.Text = linkRefreshNews.Image == null ? RefreshText : string.Empty;
            linkRefreshNews.Click += LinkRefreshNews_LinkClicked;
            ConfigureDarkHost(newsHost);

            // Announcements card: the placeholder shows when there are no items.
            ConfigureHeader(headerAnnouncements);
            ConfigureDarkHost(announcementsItemsHost);
            noAnnouncements.Dock = DockStyle.Fill;
            Panel announcementsBody = new Panel();
            announcementsBody.BorderStyle = BorderStyle.None;
            announcementsBody.BackColor = CardBack;
            announcementsBody.Controls.Add(announcementsItemsHost);
            announcementsBody.Controls.Add(noAnnouncements);
            announcementsItemsHost.BorderStyle = BorderStyle.None;
            // This host is hidden while there are no announcements (UpdateAnnouncementsEmptyState), and a hidden
            // Dock = Fill control is not laid out again, so it keeps the 36x0 it got inside the still-empty body.
            // Mono's DrawToBitmap then asks GDI+ for a 36x0 Bitmap (InvalidParameter). A 1 px minimum is invisible
            // and has no effect once the host is shown and docked to its full area.
            announcementsItemsHost.MinimumSize = new Size(1, 1);

            // Change log card.
            ConfigureHeader(headerChangeLog);
            buttonPrevious.Text = PreviousText;
            buttonPrevious.AutoSize = true;
            buttonPrevious.Click += ButtonPrevious_Click;
            buttonNext.Text = NextText;
            buttonNext.AutoSize = true;
            buttonNext.Click += ButtonNext_Click;
            ConfigureDarkHost(changeLogHost);
            // Text inset: 11 px inside the card frame, so the text sits 12 px from the card's outer edge (windows-readme-dashboard.png:
            // card edge at x 1109, text at x 1121-1122 in the Announcements card).
            changeLogHost.Content.Padding = new Padding(11);

            // Statistics card.
            ConfigureHeader(headerStatistics);
            // Plain text lines, one group after another, as the Windows statistics card (windows-readme-dashboard.png): no nested
            // boxes and no scroll bar (CI run 7 showed a light native bar and a boxed sub-list). The card has room for the three groups.
            statsHost.Dock = DockStyle.Fill;
            // CI run 18: the platform lists were taller than the card and the last line was cut. The list scrolls inside the card.
            statsHost.AutoScroll = true;
            // D5 (visual plan, CI run 16): no frame or rule around the list (the summary-to-list rule was the host's own border).
            statsHost.BorderStyle = BorderStyle.None;
            statsHost.Padding = Padding.Empty;
            statsHost.FlowDirection = FlowDirection.TopDown;
            statsHost.WrapContents = false;
            labelStatsSummary.AutoSize = true;
            labelStatsSummary.UseMnemonic = false;
            labelStatsSummary.Dock = DockStyle.Fill;
            // D5: 6 px between the summary (downloads, last updated) and the platform block.
            labelStatsSummary.Margin = new Padding(0, 0, 0, 6);
            labelStatsSummary.Font = headerFont;
            labelStatsSummary.ForeColor = OldDarkSkin.AccentHover;
            labelStatsSummary.BackColor = CardBack;
            OldDarkSkin.MarkCustomColours(labelStatsSummary);
            statsHost.BackColor = CardBack;
            OldDarkSkin.MarkCustomColours(statsHost);
            TableLayoutPanel statsBody = new TableLayoutPanel();
            statsBody.ColumnCount = 1;
            statsBody.RowCount = 2;
            statsBody.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
            // The summary (downloads and last-updated lines) sits above the platform groups, as in the Windows card.
            statsBody.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            statsBody.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));
            statsBody.Controls.Add(labelStatsSummary, 0, 0);
            statsBody.Controls.Add(statsHost, 0, 1);

            // Old layout (MainWindow.Designer.cs:3566-3681, 3364-3372, 3670-3677): a 1420 px page.
            // Left block 949 px: Our Favorite Games / Mods on top (949 x 443), Latest News (592 px) and Statistics (345 px) below.
            // Right block 459 px: Announcements (459 x 443) and Current Poll (459 x 442); Change Log (459 x 386) under the right block.
            ConfigureHeader(headerPoll);
            // The note wraps inside the card. It was AutoSize with no width limit, so its text ran past the card edge (the cut-off
            // poll text in mono-current-dashboard-BAD.png).
            labelPollNote.AutoSize = false;
            labelPollNote.Dock = DockStyle.Fill;
            labelPollNote.UseMnemonic = false;
            labelPollNote.Padding = new Padding(gap);
            labelPollNote.ForeColor = CardMuted;
            // The settled poll text note (decision 8) is a little larger than the body text, so the question area reads as the Windows card.
            if (pollNoteFont != null)
            {
                pollNoteFont.Dispose();
            }
            pollNoteFont = new Font(Font.FontFamily, Font.Size + 1.5F, FontStyle.Regular);
            labelPollNote.Font = pollNoteFont;
            Panel pollBody = new Panel();
            pollBody.Dock = DockStyle.Fill;
            pollBody.BackColor = CardBack;
            pollBody.BorderStyle = BorderStyle.None;
            labelPollNote.BackColor = CardBack;
            pollBody.Controls.Add(labelPollNote);

            TableLayoutPanel newsStats = new TableLayoutPanel();
            newsStats.Dock = DockStyle.Fill;
            newsStats.BackColor = OldDarkSkin.Window;
            OldDarkSkin.MarkCustomColours(newsStats);
            newsStats.Margin = Padding.Empty;
            newsStats.ColumnCount = 2;
            newsStats.RowCount = 1;
            newsStats.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 63F));
            newsStats.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 37F));
            newsStats.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));

            TableLayoutPanel root = new TableLayoutPanel();
            root.Dock = DockStyle.Fill;
            // The layout panel behind the cards is the page colour (Window), marked so the skin keeps it (CI run 19).
            root.BackColor = OldDarkSkin.Window;
            OldDarkSkin.MarkCustomColours(root);
            root.ColumnCount = 2;
            root.RowCount = 3;
            root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 67F));
            root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 33F));
            // Row heights from the Designer: top 443 px, middle 442 px, change log 386 px (MainWindow.Designer.cs:3689-3691, 3004),
            // i.e. 443 : 442 : 386 of 1271 = 35 : 35 : 30 percent.
            root.RowStyles.Add(new RowStyle(SizeType.Percent, 35F));
            root.RowStyles.Add(new RowStyle(SizeType.Percent, 35F));
            root.RowStyles.Add(new RowStyle(SizeType.Percent, 30F));

            // D2 (visual plan, CI run 16): two cards stacked, Our Favorite Games above Our Favorite Mods, 50% each (the old
            // TableDashboard1 rows 50/50, MainWindow.Designer.cs:3566-3681). Each card has its own frame; its header is the tile
            // group's header, so the header is inside the card even with no data.
            TableLayoutPanel favouriteCards = new TableLayoutPanel();
            favouriteCards.Dock = DockStyle.Fill;
            favouriteCards.BackColor = OldDarkSkin.Window;
            OldDarkSkin.MarkCustomColours(favouriteCards);
            favouriteCards.Margin = Padding.Empty;
            favouriteCards.ColumnCount = 1;
            favouriteCards.RowCount = 2;
            favouriteCards.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
            favouriteCards.RowStyles.Add(new RowStyle(SizeType.Percent, 50F));
            favouriteCards.RowStyles.Add(new RowStyle(SizeType.Percent, 50F));
            favouriteCards.Controls.Add(MakeSection(null, favouritesHost, gap), 0, 0);
            favouriteCards.Controls.Add(MakeSection(null, favouriteModsHost, gap), 0, 1);
            Control newsSection = MakeSection(MakeHeaderRow(headerNews, linkRefreshNews), newsHost, gap);
            Control announcementsSection = MakeSection(MakeHeaderRow(headerAnnouncements), announcementsBody, gap);
            Control changeLogSection = MakeSection(MakeHeaderRow(headerChangeLog, buttonPrevious, buttonNext), changeLogHost, gap);
            Control statsSection = MakeSection(MakeHeaderRow(headerStatistics), statsBody, gap);
            Control pollSection = MakeSection(MakeHeaderRow(headerPoll), pollBody, gap);

            newsStats.Controls.Add(newsSection, 0, 0);
            newsStats.Controls.Add(statsSection, 1, 0);

            root.Controls.Add(favouriteCards, 0, 0);
            root.Controls.Add(newsStats, 0, 1);
            // The news and statistics cards run down to the bottom of the page, as the Windows cards do, so the statistics card
            // has room for its content (CI run 16 showed it much shorter than the Windows card). The change log stays in column 1.
            root.SetRowSpan(newsStats, 2);
            root.Controls.Add(announcementsSection, 1, 0);
            root.Controls.Add(pollSection, 1, 1);
            root.Controls.Add(changeLogSection, 1, 2);
            Controls.Add(root);

            ApplyHeaderTexts();
            ShowEmptyChangeLog();
            UpdateAnnouncementsEmptyState();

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

            // One tile panel per card (D2): the games panel and the mods panel each show their own group header.
            TilePanel panel = new TilePanel();
            panel.Dock = DockStyle.Fill;
            panel.AddGroup(GamesGroup, GamesHeaderText());
            favourites = panel;
            favouritesHost.Controls.Add(panel);

            TilePanel modsPanel = new TilePanel();
            modsPanel.Dock = DockStyle.Fill;
            modsPanel.AddGroup(ModsGroup, Localize("OUR_FAVORITE_MODS", "Our Favorite Mods"));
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
        /// Reloads the news feed. The feed is read in the background; the list is replaced when it arrives and is left
        /// as it was if the read fails (ledger MW1-106, MW1-112). Awaiting the task is optional.
        /// </summary>
        public async Task LoadNewsAsync()
        {
            int ticket = ++newsTicket;

            // The old app cleared the news list before it downloaded (MainWindow.cs:1850). It has no empty-state item
            // for news, so an empty or failed feed leaves the list empty with no status text.
            ClearHost(newsHost.Content);

            IList<NewsEntry> entries;
            try
            {
                entries = await dataSource.GetNewsAsync();
            }
            catch (InvalidOperationException)
            {
                // The feed loader throws for an empty or failed feed. Treat that as an empty list and report nothing.
                entries = null;
            }
            catch (NotSupportedException)
            {
                // Smoke mode has no feed loader (DashboardDataSource). Report nothing, the same as an empty feed (Q-121).
                entries = null;
            }
            catch (Exception ex)
            {
                ReportStatus("Could not load the news feed: " + ex.Message, ex);
                return;
            }

            // A newer load started, or the page is gone: drop this result.
            if (ticket != newsTicket || IsDisposed)
            {
                return;
            }

            if (entries == null)
            {
                return;
            }

            newsHost.SuspendLayout();
            foreach (NewsEntry entry in entries)
            {
                NewsItem item = new NewsItem(entry.Title, entry.Description, entry.Published);
                item.UseRelativeTimes = useRelativeTimes;
                item.Dock = DockStyle.Top;
                item.HyperlinkClick += ForwardLink;
                AddStacked(newsHost.Content, item);
            }
            newsHost.ResumeLayout(true);
        }

        /// <summary>
        /// Rebuilds the announcements list: newest first, skipping dismissed ones and ones outside their date window
        /// (ledger MW1-105, MW1-110, MW1-111).
        /// </summary>
        public void LoadAnnouncements()
        {
            ClearHost(announcementsItemsHost.Content);

            IList<AnnouncementInfo> all = null;
            try
            {
                all = dataSource.GetAnnouncements();
            }
            catch (Exception ex)
            {
                ReportStatus("Could not load announcements: " + ex.Message, ex);
            }

            if (all != null)
            {
                // The old code reversed the data source's own list in place, so the order flipped on every call.
                // This reverses a copy, so the order is the same every time.
                List<AnnouncementInfo> ordered = new List<AnnouncementInfo>(all);
                ordered.Reverse();

                DateTime now = DateTime.Now;
                announcementsItemsHost.SuspendLayout();
                foreach (AnnouncementInfo announcement in ordered)
                {
                    if (dataSource.IsAnnouncementDismissed(announcement.Id))
                    {
                        continue;
                    }

                    if (now < announcement.DateStart || now > announcement.DateEnd)
                    {
                        continue;
                    }

                    AnnouncementItem item = new AnnouncementItem(announcement.Id, announcement.Title, announcement.Message, announcement.DateStart);
                    item.UseRelativeTimes = useRelativeTimes;
                    item.Dock = DockStyle.Top;
                    item.HyperlinkClick += ForwardLink;
                    item.Dismissed += AnnouncementItem_Dismissed;
                    AddStacked(announcementsItemsHost.Content, item);
                }
                announcementsItemsHost.ResumeLayout(true);
            }

            UpdateAnnouncementsEmptyState();
        }

        /// <summary>Shows the newest release on the change log card and resets the Previous and Next buttons (ledger MW1-109).</summary>
        public void LoadChangeLog()
        {
            IList<ReleaseInfo> loaded = null;
            try
            {
                loaded = dataSource.GetReleases();
            }
            catch (NotSupportedException)
            {
                // No release list (smoke mode, offline, or the fetch failed). The card stays silent, as in the old app.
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
                title.Margin = new Padding(0, Font.Height / 2, 0, 2);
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
                    row.Margin = new Padding(0, 0, 0, 2);
                    row.Text = line.Count.ToString("N0") + " " + line.Label;
                    statsHost.Controls.Add(row);
                }
            }
            statsHost.ResumeLayout(true);

            string summary = string.Format(Localize("STATS_DOWNLOADS", "{0} Downloads"), stats.TotalDownloads.ToString("N0"));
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
            headerNews.Text = Localize("LATEST_NEWS", "Latest News");
            headerAnnouncements.Text = Localize("ANNOUNCEMENTS", "Announcements");
            headerChangeLog.Text = Localize("CHANGE_LOG", "Change Log");
            headerStatistics.Text = Localize("STATISTICS", "Statistics");
            // The Windows app shows this card as a WebView2 control; that web view is not available here (see the ledger).
            headerPoll.Text = Localize("CURRENT_POLL", "Current Poll");
            labelPollNote.Text = Localize("CURRENT_POLL_UNAVAILABLE", "The current poll is shown in a web view in the Windows app. That web view is not available in this build.");
            string refreshText = Localize("LABEL_REFRESH", "Refresh");
            linkRefreshNews.AccessibleName = refreshText;
            refreshTip.SetToolTip(linkRefreshNews, refreshText);
            linkRefreshNews.Text = linkRefreshNews.Image == null ? refreshText : string.Empty;
            buttonPrevious.Text = Localize("LABEL_PREVIOUS", "Previous");
            buttonNext.Text = Localize("LABEL_NEXT", "Next");
            noAnnouncements.TitleText = Localize("NO_ANNOUNCEMENTS", "NO ANNOUNCEMENTS");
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
            // LoadNewsAsync reports its own failures, so the task does not fault. A Task (not async void) so a fault would
            // reach the unobserved-task handler instead of crashing the process (Delaunay compile review, board 278).
            _ = LoadNewsAsync();
        }

        private void LinkRefreshNews_LinkClicked(object sender, EventArgs e)
        {
            StartNewsLoad();
        }

        private void AnnouncementItem_Dismissed(object sender, EventArgs e)
        {
            AnnouncementItem item = sender as AnnouncementItem;
            if (item == null)
            {
                return;
            }

            try
            {
                dataSource.DismissAnnouncement(item.Id);
            }
            catch (Exception ex)
            {
                ReportStatus("Could not dismiss the announcement: " + ex.Message, ex);
                return;
            }

            int id = item.Id;
            announcementsItemsHost.Content.Controls.Remove(item);

            // The click came from a button inside the item, so dispose it after the handler returns.
            if (IsHandleCreated)
            {
                BeginInvoke(new Action(item.Dispose));
            }
            else
            {
                item.Dispose();
            }

            UpdateAnnouncementsEmptyState();
            AnnouncementDismissed?.Invoke(this, new AnnouncementDismissedEventArgs(id));
        }

        private void UpdateAnnouncementsEmptyState()
        {
            bool empty = announcementsItemsHost.Content.Controls.Count < 1;
            noAnnouncements.Visible = empty;
            announcementsItemsHost.Visible = !empty;

            // CI runs 28 and 30: the two children are both Dock = Fill in the same panel, so while both were visible the card width was
            // split between them (placeholder left, announcement clipped on the right). Exactly one of them is visible and docked: the
            // placeholder when there is nothing to show, the item list otherwise. A hidden control takes no room in the docking.
            if (empty)
            {
                announcementsItemsHost.Visible = false;
                noAnnouncements.Dock = DockStyle.Fill;
                noAnnouncements.Visible = true;
                noAnnouncements.BringToFront();
            }
            else
            {
                noAnnouncements.Visible = false;
                announcementsItemsHost.Dock = DockStyle.Fill;
                announcementsItemsHost.Visible = true;
                announcementsItemsHost.BringToFront();
            }

            // CI run 32 (PAGE-CAPTURE-ANN): the control tree is right (placeholder hidden, host docked over the full body) but the
            // screen still showed the old placeholder pixels on the left, with the item only painted where it had been invalidated
            // on the right. Mono does not repaint the area of a control that was just hidden, so repaint the whole body.
            // CI run 33: the invalidate did not help either, so the placeholder is also taken out of the body while there are items
            // (a removed control cannot leave pixels behind) and put back, behind the host, when the list is empty again.
            Control body = announcementsItemsHost.Parent;
            if (body != null)
            {
                if (empty)
                {
                    if (noAnnouncements.Parent != body)
                    {
                        body.Controls.Add(noAnnouncements);
                    }
                    noAnnouncements.BringToFront();
                }
                else if (noAnnouncements.Parent == body)
                {
                    body.Controls.Remove(noAnnouncements);
                }

                body.PerformLayout();
                body.Invalidate(true);
                body.Update();
            }
        }

        private void ButtonPrevious_Click(object sender, EventArgs e)
        {
            // Older release. The old code did not check the bounds and relied on the button being disabled.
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

            // Newest release shows its whole body. Older ones lose their last line (the old code did this for
            // Previous and Next but not for the first load, so going back to the newest changed the text; here the
            // newest always shows the whole body).
            ChangeLogItem item = new ChangeLogItem(release.Name, FormatReleaseBody(release.Body, releaseIndex != 0), release.PublishedAt);
            // The old change log shows the version heading and the body only: no date label (MainWindow.cs:1977-1978, 2008-2009).
            item.LabelTimeStamp.Visible = false;
            item.UseRelativeTimes = useRelativeTimes;
            item.Dock = DockStyle.Top;
            item.HyperlinkClick += ForwardLink;
            changeLogHost.Content.Controls.Add(item);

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
            empty.Text = "No release information is available.";
            changeLogHost.Content.Controls.Add(empty);
            buttonPrevious.Enabled = false;
            buttonNext.Enabled = false;
        }

        /// <summary>Replaces "- " list markers with bullets and optionally drops the last line, without throwing on a one-line body.</summary>
        private static string FormatReleaseBody(string body, bool dropLastLine)
        {
            string text = (body ?? string.Empty).Trim();
            if (dropLastLine)
            {
                int cut = text.LastIndexOf('\n');
                if (cut > 0)
                {
                    text = text.Substring(0, cut).TrimEnd('\r', '\n');
                }
            }
            return text.Replace("- ", "\u2022 ");
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                newsTicket++;
                DisposeFavourites();
                if (headerFont != null)
                {
                    headerFont.Dispose();
                    headerFont = null;
                }
                // The poll note font and the refresh tooltip are owned here (Delaunay compile review, board 278).
                if (pollNoteFont != null)
                {
                    pollNoteFont.Dispose();
                    pollNoteFont = null;
                }
                refreshTip.Dispose();
            }
            base.Dispose(disposing);
        }
    }
}
