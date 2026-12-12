using System;
using System.Diagnostics;
using System.Drawing;
using System.Windows.Forms;
using ArisenStudio.Services.Extra;

namespace ArisenStudio.Forms.Dialogs
{
    /// <summary>
    /// Shows a title and a read-only block of text (for example release notes) with clickable links.
    /// Stock WinForms port of the old DevExpress DataViewDialog form.
    /// The form Text is the window title; <see cref="LabelTitle"/> is the subtitle; <see cref="Body"/> is the text.
    /// </summary>
    public class DataViewDialog : Form
    {
        private readonly System.Drawing.Font _titleFont;
        private readonly Label _labelTitle;
        private readonly RichTextBox _body;
        private readonly System.Windows.Forms.Panel _divider;

        public DataViewDialog()
        {
            Font = SystemFonts.MessageBoxFont;
            Text = "Title";
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;
            ShowIcon = false;
            ShowInTaskbar = false;
            SizeGripStyle = SizeGripStyle.Hide;
            StartPosition = FormStartPosition.CenterParent;

            int h = Font.Height;
            // Old PanelDetails sits at (13, 13) (DataViewDialog.Designer.cs:PanelDetails Location), about two thirds of a line.
            int pad = h * 2 / 3;

            _titleFont = new System.Drawing.Font(Font, FontStyle.Bold);

            _labelTitle = new Label
            {
                AutoSize = true,
                UseMnemonic = false,
                Font = _titleFont,
                Text = "Title",
                Margin = new Padding(0, 0, 0, pad / 2)
            };

            // The old title has a horizontal rule under it (DataViewDialog.Designer.cs LabelTitle LineOrientation Horizontal).
            _divider = new System.Windows.Forms.Panel
            {
                Dock = DockStyle.Fill,
                BackColor = ArisenStudio.Controls.OldDarkSkin.Border,
                Margin = new Padding(0)
            };

            // The old body is a dark document area with light text (DataViewDialog.Designer.cs LabelBody; skin DocumentBack and Text).
            _body = new RichTextBox
            {
                Dock = DockStyle.Fill,
                ReadOnly = true,
                DetectUrls = true,
                ScrollBars = RichTextBoxScrollBars.Vertical,
                BorderStyle = BorderStyle.None,
                BackColor = ArisenStudio.Controls.OldDarkSkin.Enabled ? ArisenStudio.Controls.OldDarkSkin.DocumentBack : SystemColors.Window,
                ForeColor = ArisenStudio.Controls.OldDarkSkin.Enabled ? ArisenStudio.Controls.OldDarkSkin.Text : SystemColors.WindowText,
                Text = "Body",
                Margin = new Padding(0)
            };
            _body.LinkClicked += (s, e) =>
            {
                Uri uri;
                if (OpenUrl != null && WebLinks.TryGetWebUri(e.LinkText, out uri))
                {
                    OpenUrl(uri.AbsoluteUri);
                }
            };

            TableLayoutPanel root = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = 1,
                RowCount = 4,
                Padding = new Padding(pad),
                Margin = new Padding(0)
            };
            root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
            root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            root.RowStyles.Add(new RowStyle(SizeType.Absolute, 1F));
            root.RowStyles.Add(new RowStyle(SizeType.Absolute, pad));
            root.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));
            root.Controls.Add(_labelTitle, 0, 0);
            root.Controls.Add(_divider, 0, 1);
            root.Controls.Add(_body, 0, 3);
            Controls.Add(root);

            // Old form width is 418 px (DataViewDialog.Designer.cs ClientSize 418, 90), about 22 text heights.
            Rectangle work = Screen.FromControl(this).WorkingArea;
            int width = Math.Min(h * 22, (int)(work.Width * 0.9));
            ClientSize = new Size(width, h * 10);
        }

        /// <summary>
        /// Localisation source for the dialog's own text (D-46). Null (the default) keeps the English text, the same as before
        /// this property existed. Set it before the form is shown; the other dialogs use the same pattern (DialogText.Get).
        /// </summary>
        public System.Resources.ResourceManager Language { get; set; }

        /// <summary>
        /// Opens a link clicked in the body in the default browser. Replaceable so tests never start a browser.
        /// </summary>
        public Action<string> OpenUrl { get; set; } = url =>
        {
            _ = WebLinks.OpenWebLink(url);
        };

        /// <summary>
        /// Subtitle shown in bold above the body.
        /// </summary>
        public Label LabelTitle
        {
            get { return _labelTitle; }
        }

        /// <summary>
        /// The text shown in the read-only body. Shown as given (markdown or markup is not rendered).
        /// Line breaks are kept as typed.
        /// </summary>
        public string Body
        {
            get { return _body.Text; }
            set { _body.Text = value ?? string.Empty; }
        }

        protected override void OnLoad(EventArgs e)
        {
            base.OnLoad(e);

            // Size the form to the body text, within limits, so the whole text is visible where possible.
            int h = Font.Height;
            int pad = h / 2;
            int wrapWidth = ClientSize.Width - (pad * 2) - SystemInformation.VerticalScrollBarWidth;
            Size measured = TextRenderer.MeasureText(_body.Text, _body.Font, new Size(wrapWidth, int.MaxValue), TextFormatFlags.WordBreak);

            // Title, rule and spacer rows plus the root padding at top and bottom, then a line of slack.
            int wanted = measured.Height + _labelTitle.PreferredHeight + (pad * 4) + h;
            int maxHeight = (int)(Screen.FromControl(this).WorkingArea.Height * 0.9);
            int height = Math.Max(h * 6, Math.Min(wanted, maxHeight));
            ClientSize = new Size(ClientSize.Width, height);

            // Centre last, after the final size, as the old form did in its Load handler.
            CenterToParent();
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                _titleFont.Dispose();
            }
            base.Dispose(disposing);
        }
    }
}
