using System;
using System.Drawing;
using System.Threading;
using System.Windows.Forms;
using ArisenStudio.Controls;
using ArisenStudio.Extensions;
using ArisenStudio.Runtime.Startup;

namespace ArisenStudio.Forms.Dialogs
{
    /// <summary>
    /// ModDeck auto-update dialog: displays version comparison, release notes, download/verify progress,
    /// and triggers safe staging + restart on Linux/Mono.
    /// </summary>
    public sealed class UpdateDialog : Form
    {
        private readonly ModDeckReleaseInfo _release;
        private readonly Action<string> _openLink;
        private readonly Label _titleLabel;
        private readonly Label _versionLabel;
        private readonly TextBox _notesBox;
        private readonly Label _statusLabel;
        private readonly ProgressBar _progressBar;
        private readonly Button _installButton;
        private readonly Button _githubButton;
        private readonly Button _cancelButton;

        private Font _titleFont;
        private Font _versionFont;
        private CancellationTokenSource _cts;
        private bool _installing;

        /// <summary>
        /// True when the update has been staged and the swap-and-relaunch helper was started.
        /// Caller should close the main window cleanly so the helper can complete the update.
        /// </summary>
        public bool RestartRequested { get; private set; }

        public UpdateDialog(ModDeckReleaseInfo release, Action<string> openLink)
        {
            if (release == null)
            {
                throw new ArgumentNullException("release");
            }

            _release = release;
            _openLink = openLink;

            Text = "ModDeck Update";
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.CenterParent;
            ClientSize = new Size(560, 420);
            BackColor = OldDarkSkin.Window;
            ForeColor = OldDarkSkin.Text;
            Font = SystemFonts.MessageBoxFont;

            _titleFont = new Font(Font.FontFamily, Font.Size + 3.0F, FontStyle.Bold);
            _versionFont = AppFonts.Bold(Font);

            TableLayoutPanel root = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = 1,
                RowCount = 6,
                Padding = new Padding(18),
                BackColor = OldDarkSkin.Window
            };
            OldDarkSkin.MarkCustomColours(root);
            root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
            root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            root.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));
            root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            root.RowStyles.Add(new RowStyle(SizeType.AutoSize));

            _titleLabel = new Label
            {
                AutoSize = true,
                Font = _titleFont,
                ForeColor = OldDarkSkin.Text,
                BackColor = OldDarkSkin.Window,
                Text = string.IsNullOrWhiteSpace(release.Name) ? "ModDeck Update Available" : release.Name,
                Margin = new Padding(0, 0, 0, 4)
            };
            OldDarkSkin.MarkCustomColours(_titleLabel);

            _versionLabel = new Label
            {
                AutoSize = true,
                Font = _versionFont,
                ForeColor = OldDarkSkin.AccentHover,
                BackColor = OldDarkSkin.Window,
                Text = string.Format("Installed: {0}   \u2192   Latest: {1}", UpdateExtensions.CurrentVersionName, release.TagName ?? ("v" + release.Version)),
                Margin = new Padding(0, 0, 0, 12)
            };
            OldDarkSkin.MarkCustomColours(_versionLabel);

            string notes = string.IsNullOrWhiteSpace(release.Body)
                ? "No release notes provided for this release."
                : release.Body.Replace("\r\n", "\n").Replace("\n", Environment.NewLine);

            _notesBox = new TextBox
            {
                Dock = DockStyle.Fill,
                Multiline = true,
                ReadOnly = true,
                ScrollBars = ScrollBars.Vertical,
                WordWrap = true,
                BorderStyle = BorderStyle.FixedSingle,
                BackColor = OldDarkSkin.Panel,
                ForeColor = OldDarkSkin.Text,
                Text = notes,
                Margin = new Padding(0, 0, 0, 12),
                TabStop = false
            };
            OldDarkSkin.MarkCustomColours(_notesBox);

            _statusLabel = new Label
            {
                AutoSize = true,
                ForeColor = OldDarkSkin.TextMuted,
                BackColor = OldDarkSkin.Window,
                Text = BuildInitialStatus(release),
                Margin = new Padding(0, 0, 0, 6)
            };
            OldDarkSkin.MarkCustomColours(_statusLabel);

            _progressBar = new ProgressBar
            {
                Dock = DockStyle.Fill,
                Height = 14,
                Minimum = 0,
                Maximum = 100,
                Value = 0,
                Visible = false,
                Margin = new Padding(0, 0, 0, 12)
            };

            FlowLayoutPanel buttons = new FlowLayoutPanel
            {
                Dock = DockStyle.Fill,
                AutoSize = true,
                FlowDirection = FlowDirection.RightToLeft,
                WrapContents = false,
                Margin = new Padding(0, 4, 0, 0),
                BackColor = OldDarkSkin.Window
            };
            OldDarkSkin.MarkCustomColours(buttons);

            _installButton = new Button
            {
                Text = "Download && Install",
                AutoSize = true,
                MinimumSize = new Size(148, 34),
                FlatStyle = FlatStyle.Flat,
                BackColor = OldDarkSkin.Accent,
                ForeColor = Color.White,
                Margin = new Padding(8, 0, 0, 0),
                Enabled = !string.IsNullOrEmpty(release.AssetDownloadUrl)
            };
            _installButton.FlatAppearance.BorderSize = 0;
            OldDarkSkin.MarkCustomColours(_installButton);
            _installButton.Click += OnInstallClick;

            _githubButton = new Button
            {
                Text = "View on GitHub",
                AutoSize = true,
                MinimumSize = new Size(124, 34),
                FlatStyle = FlatStyle.Flat,
                BackColor = OldDarkSkin.SurfaceRaised,
                ForeColor = OldDarkSkin.Text,
                Margin = new Padding(8, 0, 0, 0)
            };
            _githubButton.FlatAppearance.BorderColor = OldDarkSkin.BorderStrong;
            _githubButton.FlatAppearance.BorderSize = 1;
            OldDarkSkin.MarkCustomColours(_githubButton);
            _githubButton.Click += OnGithubClick;

            _cancelButton = new Button
            {
                Text = "Later",
                AutoSize = true,
                MinimumSize = new Size(92, 34),
                FlatStyle = FlatStyle.Flat,
                BackColor = OldDarkSkin.SurfaceRaised,
                ForeColor = OldDarkSkin.TextMuted,
                Margin = Padding.Empty
            };
            _cancelButton.FlatAppearance.BorderColor = OldDarkSkin.BorderStrong;
            _cancelButton.FlatAppearance.BorderSize = 1;
            OldDarkSkin.MarkCustomColours(_cancelButton);
            _cancelButton.Click += OnCancelClick;

            buttons.Controls.Add(_installButton);
            buttons.Controls.Add(_githubButton);
            buttons.Controls.Add(_cancelButton);

            root.Controls.Add(_titleLabel, 0, 0);
            root.Controls.Add(_versionLabel, 0, 1);
            root.Controls.Add(_notesBox, 0, 2);
            root.Controls.Add(_statusLabel, 0, 3);
            root.Controls.Add(_progressBar, 0, 4);
            root.Controls.Add(buttons, 0, 5);

            Controls.Add(root);
            AcceptButton = _installButton;
            CancelButton = _cancelButton;

            OldDarkSkin.Apply(this);
        }

        private static string BuildInitialStatus(ModDeckReleaseInfo release)
        {
            if (string.IsNullOrEmpty(release.AssetDownloadUrl))
            {
                return "No Linux/Mono zip package was attached to this release. Use View on GitHub to download manually.";
            }

            if (release.AssetSize > 0)
            {
                double mb = release.AssetSize / (1024.0 * 1024.0);
                return string.Format("Ready to download {0} ({1:0.0} MB).", release.AssetName, mb);
            }

            return "Ready to download " + release.AssetName + ".";
        }

        private async void OnInstallClick(object sender, EventArgs e)
        {
            if (_installing)
            {
                return;
            }

            _installing = true;
            _installButton.Enabled = false;
            _cancelButton.Text = "Cancel";
            _progressBar.Value = 0;
            _progressBar.Visible = true;

            _cts = new CancellationTokenSource();
            Progress<ModDeckUpdateProgress> progress = new Progress<ModDeckUpdateProgress>(p =>
            {
                if (IsDisposed)
                {
                    return;
                }
                _statusLabel.ForeColor = OldDarkSkin.TextMuted;
                _statusLabel.Text = p.Stage ?? string.Empty;
                _progressBar.Value = Math.Max(_progressBar.Minimum, Math.Min(_progressBar.Maximum, p.Percent));
            });

            try
            {
                string installDir = ModDeckUpdater.GetInstallDirectory();
                await ModDeckUpdater.DownloadVerifyAndLaunchInstallerAsync(_release, installDir, progress, _cts.Token);
                RestartRequested = true;
                DialogResult = DialogResult.OK;
                Close();
            }
            catch (OperationCanceledException)
            {
                _statusLabel.ForeColor = OldDarkSkin.TextMuted;
                _statusLabel.Text = "Update download cancelled.";
                _progressBar.Visible = false;
                _installButton.Enabled = true;
                _cancelButton.Text = "Later";
                _installing = false;
            }
            catch (Exception ex)
            {
                _statusLabel.ForeColor = OldDarkSkin.AccentHover;
                _statusLabel.Text = "Update failed: " + ex.Message;
                _progressBar.Visible = false;
                _installButton.Enabled = !string.IsNullOrEmpty(_release.AssetDownloadUrl);
                _cancelButton.Text = "Close";
                _installing = false;
            }
            finally
            {
                if (_cts != null)
                {
                    _cts.Dispose();
                    _cts = null;
                }
            }
        }

        private void OnGithubClick(object sender, EventArgs e)
        {
            string url = string.IsNullOrWhiteSpace(_release.HtmlUrl)
                ? Constants.Urls.ModDeckReleasesPage
                : _release.HtmlUrl;
            _openLink?.Invoke(url);
        }

        private void OnCancelClick(object sender, EventArgs e)
        {
            if (_installing && _cts != null)
            {
                _cts.Cancel();
                return;
            }

            DialogResult = DialogResult.Cancel;
            Close();
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            if (_installing && !RestartRequested && _cts != null)
            {
                _cts.Cancel();
            }
            base.OnFormClosing(e);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                if (_cts != null)
                {
                    _cts.Dispose();
                    _cts = null;
                }
                if (_titleFont != null)
                {
                    _titleFont.Dispose();
                    _titleFont = null;
                }
                if (_versionFont != null)
                {
                    _versionFont.Dispose();
                    _versionFont = null;
                }
            }
            base.Dispose(disposing);
        }
    }
}
