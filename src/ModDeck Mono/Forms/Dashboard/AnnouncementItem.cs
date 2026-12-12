using System;
using System.Drawing;
using System.Globalization;
using System.Text.RegularExpressions;
using System.Windows.Forms;

namespace ArisenStudio.Forms.Dashboard
{
    /// <summary>
    /// One announcement: title, message, timestamp and a dismiss button. Replaces the old AccouncementItem
    /// (ledger MW1-105). The item does not open links or save the dismissal itself; it raises events.
    /// The host sets the width (for example Dock = Top).
    /// </summary>
    public class AnnouncementItem : UserControl
    {
        private const int MaximumLinks = 30;

        private static readonly Regex UrlPattern = new Regex("https?://[^\\s<>\"']+", RegexOptions.Compiled);
        private static readonly Regex LineBreakPattern = new Regex("<br\\s*/?>|</p\\s*>", RegexOptions.IgnoreCase | RegexOptions.Compiled);
        private static readonly Regex TagPattern = new Regex("<[^>]+>", RegexOptions.Compiled);

        private readonly DateTime timeStamp;
        private readonly TableLayoutPanel layout = new TableLayoutPanel();
        private Font titleFont;
        private bool useRelativeTimes;
        private bool layingOut;

        public Label LabelTitle;
        public LinkLabel LabelMessage;
        public Label LabelTimeStamp;
        public Button ButtonDismiss;

        /// <summary>Raised when a URL inside the message is clicked. The control does not open links itself.</summary>
        public event LinkClickedEventHandler HyperlinkClick;

        /// <summary>Raised when the dismiss button is clicked. The host removes the item and remembers the dismissal.</summary>
        public event EventHandler Dismissed;

        public AnnouncementItem(int id, string title, string message, DateTime timeStamp)
        {
            SuspendLayout();

            Id = id;
            this.timeStamp = timeStamp;
            Font = SystemFonts.MessageBoxFont;
            BackColor = ArisenStudio.Controls.OldDarkSkin.SurfaceRaised;
            ForeColor = ArisenStudio.Controls.OldDarkSkin.Text;
            ArisenStudio.Controls.OldDarkSkin.MarkCustomColours(this);
            titleFont = ArisenStudio.Controls.AppFonts.Bold(Font);
            int pad = Math.Max(8, Font.Height / 2 + 2);

            Padding = new Padding(pad);
            Margin = new Padding(0, 0, 0, 8);
            DoubleBuffered = true;
            ResizeRedraw = true;

            LabelTitle = new ArisenStudio.Controls.BoldLabel
            {
                AutoSize = true,
                UseMnemonic = false,
                Font = titleFont,
                ForeColor = ArisenStudio.Controls.OldDarkSkin.Text,
                BackColor = Color.Transparent,
                Margin = new Padding(0, 0, 6, 4)
            };

            LabelTimeStamp = new Label
            {
                AutoSize = true,
                UseMnemonic = false,
                ForeColor = ArisenStudio.Controls.OldDarkSkin.TextMuted,
                BackColor = Color.Transparent,
                Margin = new Padding(6, 0, 6, 4)
            };
            ArisenStudio.Controls.OldDarkSkin.MarkCustomColours(LabelTimeStamp);

            ButtonDismiss = new Button
            {
                Text = "\u00D7",
                FlatStyle = FlatStyle.Flat,
                AutoSize = false,
                Size = new Size(22, 22),
                ForeColor = ArisenStudio.Controls.OldDarkSkin.TextMuted,
                BackColor = ArisenStudio.Controls.OldDarkSkin.SurfaceRaised,
                UseMnemonic = false,
                Margin = Padding.Empty,
                TabStop = false
            };
            ButtonDismiss.FlatAppearance.BorderSize = 0;
            ButtonDismiss.FlatAppearance.MouseOverBackColor = ArisenStudio.Controls.OldDarkSkin.Hover;
            ArisenStudio.Controls.OldDarkSkin.MarkCustomColours(ButtonDismiss);
            ButtonDismiss.AccessibleName = "Dismiss";
            ButtonDismiss.Click += ButtonDismiss_Click;

            LabelMessage = new LinkLabel
            {
                AutoSize = true,
                UseMnemonic = false,
                ForeColor = ArisenStudio.Controls.OldDarkSkin.TextMuted,
                BackColor = Color.Transparent,
                LinkColor = ArisenStudio.Controls.OldDarkSkin.Link,
                ActiveLinkColor = ArisenStudio.Controls.OldDarkSkin.Accent,
                VisitedLinkColor = ArisenStudio.Controls.OldDarkSkin.Link,
                Margin = new Padding(0, 2, 0, 2)
            };
            ArisenStudio.Controls.OldDarkSkin.MarkCustomColours(LabelMessage);
            LabelMessage.LinkClicked += LabelMessage_LinkClicked;

            layout.BackColor = ArisenStudio.Controls.OldDarkSkin.SurfaceRaised;
            ArisenStudio.Controls.OldDarkSkin.MarkCustomColours(layout);

            layout.Dock = DockStyle.Top;
            layout.AutoSize = true;
            layout.AutoSizeMode = AutoSizeMode.GrowAndShrink;
            layout.ColumnCount = 3;
            layout.RowCount = 2;
            layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
            layout.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            layout.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            layout.Controls.Add(LabelTitle, 0, 0);
            layout.Controls.Add(LabelTimeStamp, 1, 0);
            layout.Controls.Add(ButtonDismiss, 2, 0);
            layout.Controls.Add(LabelMessage, 0, 1);
            layout.SetColumnSpan(LabelMessage, 3);
            Controls.Add(layout);

            LabelTitle.Text = ToPlainText(title);
            SetLinkText(LabelMessage, ToPlainText(message));
            LabelTimeStamp.Text = FormatTimeStamp();

            ResumeLayout(true);
        }

        /// <summary>Announcement id, as given by the data source.</summary>
        public int Id { get; private set; }

        /// <summary>When true the timestamp reads as "5 minutes ago" for recent entries; otherwise MM/dd/yyyy.</summary>
        public bool UseRelativeTimes
        {
            get { return useRelativeTimes; }
            set
            {
                useRelativeTimes = value;
                if (LabelTimeStamp != null)
                {
                    LabelTimeStamp.Text = FormatTimeStamp();
                }
            }
        }

        private void ButtonDismiss_Click(object sender, EventArgs e)
        {
            Dismissed?.Invoke(this, EventArgs.Empty);
        }

        private void LabelMessage_LinkClicked(object sender, LinkLabelLinkClickedEventArgs e)
        {
            string url = e.Link.LinkData as string;
            if (!string.IsNullOrEmpty(url))
            {
                HyperlinkClick?.Invoke(this, new LinkClickedEventArgs(url));
            }
        }

        /// <summary>
        /// Converts HTML to plain text. Breaks become newlines, other tags are removed, and entities are decoded last
        /// so that escaped text is not stripped as a tag.
        /// </summary>
        private static string ToPlainText(string html)
        {
            if (string.IsNullOrEmpty(html))
            {
                return string.Empty;
            }

            string text = LineBreakPattern.Replace(html, "\n");
            text = TagPattern.Replace(text, string.Empty);
            return System.Net.WebUtility.HtmlDecode(text).Trim();
        }

        private static void SetLinkText(LinkLabel label, string text)
        {
            text = text ?? string.Empty;
            label.Links.Clear();
            label.Text = text;

            int count = 0;
            foreach (Match match in UrlPattern.Matches(text))
            {
                if (count >= MaximumLinks)
                {
                    break;
                }

                string url = match.Value.TrimEnd('.', ',', ';', ':', '!', '?', ')');
                if (url.Length == 0)
                {
                    continue;
                }

                try
                {
                    label.Links.Add(match.Index, url.Length, url);
                    count++;
                }
                catch (ArgumentException)
                {
                    // A bad range must never escape the constructor or a paint pass.
                }
            }
        }

        private string FormatTimeStamp()
        {
            string absolute = timeStamp.ToString("MM/dd/yyyy", CultureInfo.CurrentCulture);
            if (!useRelativeTimes)
            {
                return absolute;
            }

            DateTime now = timeStamp.Kind == DateTimeKind.Utc ? DateTime.UtcNow : DateTime.Now;
            TimeSpan span = now - timeStamp;
            if (span < TimeSpan.Zero)
            {
                return absolute;
            }

            // Every range is relative, as in the Windows card (15 days ago, 3 months ago, one year ago).
            if (span.TotalMinutes < 1)
            {
                return "just now";
            }

            if (span.TotalHours < 1)
            {
                return Plural((int)span.TotalMinutes, "minute");
            }

            if (span.TotalDays < 1)
            {
                return Plural((int)span.TotalHours, "hour");
            }

            if (span.TotalDays < 30)
            {
                return Plural((int)span.TotalDays, "day");
            }

            if (span.TotalDays < 365)
            {
                return Plural((int)(span.TotalDays / 30), "month");
            }

            return Plural((int)(span.TotalDays / 365), "year");
        }

        // Humanize-style text as in the Windows card: "one year ago", "2 years ago".
        private static string Plural(int count, string unit)
        {
            string number = count == 1 ? "one" : count.ToString(CultureInfo.InvariantCulture);
            return number + " " + unit + (count == 1 ? string.Empty : "s") + " ago";
        }

        protected override void OnLayout(LayoutEventArgs levent)
        {
            base.OnLayout(levent);
            if (LabelMessage == null || layingOut)
            {
                return;
            }

            int width = ClientSize.Width - Padding.Horizontal;
            if (width <= 0)
            {
                return;
            }

            layingOut = true;
            try
            {
                if (LabelMessage.MaximumSize.Width != width)
                {
                    LabelMessage.MaximumSize = new Size(width, 0);
                }

                int height = layout.GetPreferredSize(new Size(width, 0)).Height + Padding.Vertical;
                if (Height != height)
                {
                    Height = height;
                }
            }
            finally
            {
                layingOut = false;
            }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            if (e != null && e.Graphics != null && ArisenStudio.Controls.OldDarkSkin.Enabled)
            {
                ArisenStudio.Controls.SkinShapes.Outline(e.Graphics, ClientRectangle, 6, ArisenStudio.Controls.OldDarkSkin.Border);
            }
        }

        protected override void Dispose(bool disposing)
        {
            base.Dispose(disposing);
            if (disposing && titleFont != null)
            {
                titleFont.Dispose();
                titleFont = null;
            }
        }
    }
}
