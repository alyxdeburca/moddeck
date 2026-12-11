using ArisenStudio.Controls;
using System;
using System.Diagnostics;
using System.Drawing;
using System.Windows.Forms;
using ArisenStudio.Constants;
using ArisenStudio.Extensions;
using ArisenStudio.Forms.Dialogs;

namespace ArisenStudio.Shell
{
    /// <summary>
    /// The About page (S7; old PageAbout, MW3-137 to MW3-147): logo, title, version, licence line, social links, Donate button and
    /// the credits (third-party libraries, contributors, translators). Positions are the old designer's (MainWindow.Designer.cs
    /// PageAbout, 1420x630): logo (22,21) 72x72, title (22,99), version (22,140), subtitle (22,177), Credits header (22,240),
    /// credits panel (22,277) 1381x352, Donate at the top right (106x31, y 62), social links in one row at the top right (y 21).
    /// The old social icons (SVG) are text links here (D7/D8). Clicking the title opens the easter egg, as the old logo did.
    /// Links open through OpenUrl. UI thread only.
    /// </summary>
    internal sealed class AboutPage : UserControl, IShellPage
    {
        internal const string LicenseUrl = "https://github.com/alyxdeburca/moddeck/blob/main/LICENSE-UPSTREAM.md";
        internal const string ModDeckRepoUrl = "https://github.com/alyxdeburca/moddeck";

        // Old designer positions (MainWindow.Designer.cs:10599, :10609-10611, :10624-10679, :10587, :10718-10720).
        private const int LeftMargin = 22;
        private const int RightMargin = 25;
        private const int DonateWidth = 106;
        private const int DonateHeight = 31;
        private const int DonateTop = 62;
        private const int SocialTop = 21;

        // Credit lists copied from the old MainWindow resources (LabelCredits*.Text). An empty address means plain text.
        private static readonly string[][] Libraries =
        {
            new[] { "AutoUpdater.NET", "https://github.com/ravibpatel/AutoUpdater.NET/" },
            new[] { "CodeHollow.FeedReader", "https://github.com/arminreiter/FeedReader/" },
            new[] { "Discord RPC", "https://github.com/Lachee/discord-rpc-csharp" },
            new[] { "DevExpress", "https://devexpress.com/" },
            new[] { "FluentFTP", "https://github.com/robinrodricks/FluentFTP" },
            new[] { "HtmlAgilityPack", "https://html-agility-pack.net/" },
            new[] { "Humanizer", "https://github.com/Humanizr/Humanizer" },
            new[] { "Icons8", "https://icons8.com/" },
            new[] { "INI File Parser", "https://github.com/rickyah/ini-parser" },
            new[] { "ISOLib", "https://github.com/PureIso" },
            new[] { "Newtonsoft.Json", "https://newtonsoft.com/json" },
            new[] { "NLog", "https://nlog-project.org/" },
            new[] { "PARAM.SFO", "https://www.aldostools.org/" },
            new[] { "PS3Lib", "https://github.com/iMCSx/PS3Lib" },
            new[] { "webMAN MOD", "https://github.com/aldostools/webMAN-MOD" },
            new[] { "WebView2", "https://aka.ms/webview" },
            new[] { "XDevkit", "https://microsoft.com/" }
        };

        private static readonly string[][] Contributors =
        {
            new[] { "ambientdisplay", "" },
            new[] { "asen0776", "" },
            new[] { "basimahmed", "https://www.instagram.com/basimahmed114" },
            new[] { "crystall1nedev", "https://github.com/crystall1nedev" },
            new[] { "EgoMaw", "https://github.com/EgoMaw" },
            new[] { "goldug", "http://djopposite.se/" },
            new[] { "NCKwolf", "https://twitter.com/NCKwolf" },
            new[] { "TheHiddenHour", "https://github.com/TheHiddenHour/" },
            new[] { "oSerenity", "https://github.com/oSerenity" },
            new[] { "tsuiarts", "mailto:nurishafa26@gmail.com" }
        };

        private static readonly string[][] Translators =
        {
            new[] { "goldug", "http://djopposite.se/" },
            new[] { "Kloido", "mailto:jaortiz2026@gmail.com" },
            new[] { "NCKwolf", "https://twitter.com/NCKwolf/" },
            new[] { "Serdar Sağlam", "mailto:serdarsaglam@msn.com" },
            new[] { "z1burg3", "https://twitter.com/Z1bUrG3/" }
        };

        private readonly PictureBox _logo;
        private readonly Label _title;
        private readonly Label _version;
        private readonly FlowLayoutPanel _social;
        private readonly Button _donate;
        private readonly Panel _credits;
        private readonly FlowLayoutPanel _creditsFlow;

        public AboutPage()
        {
            // Old page font: Segoe UI 9pt (the form's default, MainWindow.Designer.cs PageAbout). Segoe UI is not installed on Linux;
            // WinForms then uses its fallback family at the same size.
            Font = AppFonts.Create(9F, FontStyle.Regular);
            AutoScroll = true;
            BackColor = OldDarkSkin.Window;

            _logo = new PictureBox
            {
                Name = "ImageLogo",
                Location = new Point(LeftMargin, 21),
                Size = new Size(72, 72),
                SizeMode = PictureBoxSizeMode.StretchImage,
                Image = LogoBitmap(72),
                Cursor = Cursors.Hand
            };
            _logo.Click += (s, e) => ShowEasterEgg();

            _title = new Label
            {
                Name = "LabelAboutTitle",
                Text = "ModDeck",
                AutoSize = true,
                Location = new Point(LeftMargin, 99),
                // Old: Segoe UI Semibold 19pt bold (MainWindow.Designer.cs:10684-10710).
                Font = AppFonts.Create(19F, FontStyle.Bold),
                Cursor = Cursors.Hand
            };
            _title.Click += (s, e) => ShowEasterEgg();

            _version = new Label
            {
                Name = "LabelAboutVersion",
                Text = UpdateExtensions.CurrentVersionName,
                AutoSize = true,
                Location = new Point(LeftMargin, 140),
                // Old: Segoe UI Semibold 11pt bold (Designer :10597, :10599).
                Font = AppFonts.Create(11F, FontStyle.Bold)
            };

            Label subtitle = new Label
            {
                Name = "LabelAboutSubTitle",
                Text = "Independent Linux/Mono port (not affiliated with Arisen Studio)",
                AutoSize = true,
                Location = new Point(LeftMargin, 177),
                // Old: Segoe UI Semibold 10.25pt bold (Designer :10685, :10696).
                Font = AppFonts.Create(10.25F, FontStyle.Bold)
            };

            LinkLabel license = new LinkLabel { Name = "LabelAboutLicense", Text = "Upstream code under GNU AGPL-3.0 (LICENSE-UPSTREAM.md)", AutoSize = true, Location = new Point(LeftMargin, 199) };
            license.LinkArea = new LinkArea("Upstream code under ".Length, "GNU AGPL-3.0".Length);
            license.LinkClicked += (s, e) => Open(LicenseUrl);

            // Social links in one row at the top right.
            _social = new FlowLayoutPanel
            {
                Name = "PanelSocial",
                AutoSize = true,
                AutoSizeMode = AutoSizeMode.GrowAndShrink,
                WrapContents = false,
                FlowDirection = FlowDirection.LeftToRight,
                Margin = Padding.Empty
            };
            AddSocial(_social, "ImageSocialGitHub", "ModDeck GitHub", ModDeckRepoUrl);
            AddSocial(_social, "ImageSocialWebsite", "Upstream Project", Urls.GitHubRepo);

            // Old: Donate at the top right, Segoe UI 9pt bold, 106x31 (Designer :10575, :10577-10579 and the top-right anchor).
            _donate = new Button
            {
                Name = "ButtonDonate",
                Text = "Donate",
                Size = new Size(DonateWidth, DonateHeight),
                Font = AppFonts.Create(9F, FontStyle.Bold),
                Anchor = AnchorStyles.Top | AnchorStyles.Right
            };
            _donate.Click += (s, e) => Open(Urls.DonatePatreon);

            Label creditsHeader = new Label
            {
                Name = "LabelHeaderAboutCredits",
                Text = "Credits",
                AutoSize = true,
                Location = new Point(LeftMargin, 240),
                // Old: Segoe UI Semibold 10.25pt bold (Designer :10581, :10587).
                Font = AppFonts.Create(10.25F, FontStyle.Bold)
            };

            // Old PanelCredits: (22,277) 1381x352, scrollable (Designer :10718-10720). The entries are 9.75pt (Designer :10740, :10768, :10796).
            _creditsFlow = new FlowLayoutPanel
            {
                Dock = DockStyle.Top,
                FlowDirection = FlowDirection.TopDown,
                WrapContents = false,
                AutoSize = true,
                AutoSizeMode = AutoSizeMode.GrowAndShrink,
                Padding = new Padding(0, 0, 0, 0)
            };
            AddCredits(_creditsFlow, "Third-Party Libraries", Libraries);
            AddCredits(_creditsFlow, "Contributors", Contributors);
            AddCredits(_creditsFlow, "Translators", Translators);

            _credits = new Panel
            {
                Name = "PanelCredits",
                Location = new Point(LeftMargin, 277),
                Size = new Size(1381, 352),
                Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right,
                AutoScroll = true,
                Font = AppFonts.Create(9.75F, FontStyle.Regular)
            };
            _credits.Controls.Add(_creditsFlow);

            Controls.Add(_logo);
            Controls.Add(_title);
            Controls.Add(_version);
            Controls.Add(subtitle);
            Controls.Add(license);
            Controls.Add(_social);
            Controls.Add(_donate);
            Controls.Add(creditsHeader);
            Controls.Add(_credits);

            PositionTopRight();
        }

        /// <summary>
        /// Opens an address (http, https or mailto). Replaceable so tests never start a browser.
        /// </summary>
        public Action<string> OpenUrl { get; set; } = url =>
        {
            _ = Process.Start(new ProcessStartInfo(url) { UseShellExecute = true });
        };

        /// <summary>
        /// Sets the version line: "Beta v3.0.0 (21/11/2026)" with a release date, "Beta v3.0.0" without (MW3-137). UI thread only.
        /// </summary>
        public void SetVersion(string versionName, DateTime? releaseDate)
        {
            string name = string.IsNullOrEmpty(versionName) ? UpdateExtensions.CurrentVersionName : versionName;
            _version.Text = releaseDate.HasValue ? name + " (" + releaseDate.Value.ToShortDateString() + ")" : name;
        }

        public void OnPageShown()
        {
            // Nothing to load: the version line is set by the host through SetVersion.
        }

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            PositionTopRight();
        }

        /// <summary>
        /// Keeps the Donate button and the social row at the old top-right positions as the page is resized.
        /// </summary>
        private void PositionTopRight()
        {
            int right = ClientSize.Width - RightMargin;
            _donate.Location = new Point(Math.Max(0, right - DonateWidth), DonateTop);
            _social.Location = new Point(Math.Max(0, right - _social.PreferredSize.Width), SocialTop);
        }

        /// <summary>
        /// The application icon as a bitmap of the given size, for the logo. Null when the icon resource is missing.
        /// </summary>
        private static Image LogoBitmap(int size)
        {
            Icon icon = ArisenStudio.Forms.Pages.AppIcons.Load();
            if (icon == null)
            {
                return null;
            }

            Bitmap bitmap = new Bitmap(size, size);
            using (Graphics graphics = Graphics.FromImage(bitmap))
            using (Bitmap source = icon.ToBitmap())
            {
                graphics.Clear(Color.Transparent);
                graphics.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic;
                graphics.DrawImage(source, 0, 0, size, size);
            }
            return bitmap;
        }

        private void AddSocial(FlowLayoutPanel panel, string name, string text, string url)
        {
            LinkLabel link = new LinkLabel { Name = name, Text = text, AutoSize = true, Margin = new Padding(3, 3, 14, 3) };
            link.LinkClicked += (s, e) => Open(url);
            panel.Controls.Add(link);
        }

        private void AddCredits(FlowLayoutPanel flow, string header, string[][] entries)
        {
            flow.Controls.Add(new Label { Text = header, AutoSize = true, Font = AppFonts.Create(9.75F, FontStyle.Bold), Margin = new Padding(3, 11, 3, 3) });
            foreach (string[] entry in entries)
            {
                string url = entry[1];
                if (url.Length == 0)
                {
                    flow.Controls.Add(new Label { Text = entry[0], AutoSize = true, Margin = new Padding(3, 0, 3, 0) });
                    continue;
                }
                LinkLabel link = new LinkLabel { Text = entry[0], AutoSize = true, Margin = new Padding(3, 0, 3, 0) };
                link.LinkClicked += (s, e) => Open(url);
                flow.Controls.Add(link);
            }
        }

        private void Open(string url)
        {
            Action<string> open = OpenUrl;
            if (open == null)
            {
                return;
            }
            try
            {
                open(url);
            }
            catch (Exception ex)
            {
                _ = MessageBox.Show(this, "Could not open " + url + ": " + ex.Message, "About", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        private void ShowEasterEgg()
        {
            using (EasterEgg dialog = new EasterEgg())
            {
                _ = dialog.ShowDialog(FindForm());
            }
        }
    }
}
