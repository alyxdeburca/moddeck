using System;
using System.Drawing;
using System.Windows.Forms;

namespace ArisenStudio.Controls
{
    /// <summary>
    /// The shared shell of the detail dialogs: a header (section / category (region) crumbs, a bold name and a separator),
    /// a body that the host fills with its own control, and an action row of buttons ending with Close.
    /// Stock WinForms port of the old DevExpress detail dialog shell. The control opens no other form and
    /// raises CloseRequested; the host decides what to do.
    /// Set the crumbs, name, body and actions before the control is shown.
    /// </summary>
    internal class DetailLayout : UserControl
    {
        private readonly Font _boldFont;
        private readonly Font _titleFont;
        private readonly TableLayoutPanel _root;
        private readonly TableLayoutPanel _headerTable;
        private readonly FlowLayoutPanel _crumbs;
        private readonly Label _labelSection;
        private readonly Label _labelSlash;
        private readonly Label _labelCategory;
        private readonly Label _labelRegion;
        private readonly Label _labelName;
        private readonly Panel _separator;
        private readonly Panel _bodyHost;
        private readonly Panel _footerDivider;
        private readonly FlowLayoutPanel _actionRow;
        private readonly Button _closeButton;
        private readonly Button _headerClose;
        private readonly int _separatorHeight;

        /// <summary>The machined 1 px header separator colour (#26292e). Checked by VisualWaveA1Checks.</summary>
        internal static readonly Color SeparatorColour = OldDarkSkin.Border;
        private Control _body;
        private bool _showSeparator = true;
        private string _closeText = "Close";

        public DetailLayout()
        {
            Font = SystemFonts.MessageBoxFont;

            int h = Font.Height;
            int pad = Math.Max(10, h * 3 / 4);

            BackColor = OldDarkSkin.Window;
            Padding = new Padding(1, 3, 1, 1);

            _boldFont = AppFonts.Bold(Font);
            _titleFont = AppFonts.Bold(new Font(AppFonts.Family, 13F, FontStyle.Regular, GraphicsUnit.Point));
            _separatorHeight = 1;

            // Crumbs: "section / category (region)". Muted off-white hardware hierarchy.
            _labelSection = CreateLabel(new Padding(0, 0, h / 4, 0));
            _labelSlash = CreateLabel(new Padding(0, 0, h / 4, 0));
            _labelSlash.Text = "/";
            _labelSlash.ForeColor = OldDarkSkin.TextSubtle;
            OldDarkSkin.MarkCustomColours(_labelSlash);
            _labelCategory = CreateLabel(new Padding(0, 0, h / 4, 0));
            _labelRegion = CreateLabel(Padding.Empty);

            _crumbs = new FlowLayoutPanel
            {
                AutoSize = true,
                FlowDirection = FlowDirection.LeftToRight,
                WrapContents = false,
                BackColor = OldDarkSkin.Chrome,
                Margin = new Padding(0, 0, 0, 4),
                Padding = Padding.Empty
            };
            OldDarkSkin.MarkCustomColours(_crumbs);
            _crumbs.Controls.Add(_labelSection);
            _crumbs.Controls.Add(_labelSlash);
            _crumbs.Controls.Add(_labelCategory);
            _crumbs.Controls.Add(_labelRegion);

            // UseMnemonic stays on for the name: the doubled "&&" in SetName then shows as one "&".
            _labelName = new BoldLabel
            {
                AutoSize = true,
                UseMnemonic = true,
                Font = _titleFont,
                ForeColor = OldDarkSkin.Text,
                BackColor = Color.Transparent,
                Text = string.Empty,
                Margin = new Padding(0, 0, 0, pad),
                // Same reason as in CreateLabel: an empty name must not be 0 wide.
                MinimumSize = new Size(1, 0)
            };

            _separator = new Panel
            {
                Dock = DockStyle.Fill,
                BackColor = SeparatorColour,
                Margin = Padding.Empty
            };
            OldDarkSkin.MarkCustomColours(_separator);

            // Header close button (×): clean machined flat icon button with vermilion hover.
            _headerClose = new Button
            {
                AutoSize = false,
                Size = new Size(30, 30),
                FlatStyle = FlatStyle.Flat,
                Text = "×",
                Font = _titleFont,
                ForeColor = OldDarkSkin.TextMuted,
                BackColor = OldDarkSkin.Chrome,
                TabStop = false,
                Visible = false,
                Margin = new Padding(8, 0, 0, 0)
            };
            _headerClose.FlatAppearance.BorderSize = 0;
            _headerClose.FlatAppearance.MouseOverBackColor = OldDarkSkin.AccentTint;
            _headerClose.FlatAppearance.MouseDownBackColor = OldDarkSkin.Accent;
            _headerClose.MouseEnter += (s, e) => _headerClose.ForeColor = OldDarkSkin.Accent;
            _headerClose.MouseLeave += (s, e) => _headerClose.ForeColor = OldDarkSkin.TextMuted;
            OldDarkSkin.MarkCustomColours(_headerClose);
            _headerClose.Click += CloseButton_Click;

            _headerTable = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                AutoSize = true,
                ColumnCount = 2,
                RowCount = 3,
                BackColor = OldDarkSkin.Chrome,
                Padding = new Padding(pad + 6, pad, pad + 6, 0),
                Margin = Padding.Empty
            };
            OldDarkSkin.MarkCustomColours(_headerTable);
            _ = _headerTable.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
            _ = _headerTable.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            _ = _headerTable.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            _ = _headerTable.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            _ = _headerTable.RowStyles.Add(new RowStyle(SizeType.Absolute, _separatorHeight));
            _headerTable.Controls.Add(_crumbs, 0, 0);
            _headerTable.Controls.Add(_labelName, 0, 1);
            _headerTable.Controls.Add(_separator, 0, 2);
            _headerTable.SetColumnSpan(_separator, 2);
            _headerTable.Controls.Add(_headerClose, 1, 0);
            _headerTable.SetRowSpan(_headerClose, 2);

            // Body: the host's control is docked into this panel; the panel fills the middle row.
            _bodyHost = new Panel
            {
                Dock = DockStyle.Fill,
                BackColor = OldDarkSkin.Window,
                Margin = Padding.Empty,
                Padding = Padding.Empty
            };
            OldDarkSkin.MarkCustomColours(_bodyHost);

            _footerDivider = new Panel
            {
                Dock = DockStyle.Fill,
                BackColor = SeparatorColour,
                Margin = Padding.Empty
            };
            OldDarkSkin.MarkCustomColours(_footerDivider);

            // Action row: right to left, so the first button added sits at the right. Close is added first.
            _closeButton = CreateButton(_closeText);
            _closeButton.Click += CloseButton_Click;

            _actionRow = new FlowLayoutPanel
            {
                Dock = DockStyle.Fill,
                AutoSize = true,
                FlowDirection = FlowDirection.RightToLeft,
                WrapContents = false,
                BackColor = OldDarkSkin.Chrome,
                Margin = Padding.Empty,
                Padding = new Padding(pad + 4, pad - 2, pad + 4, pad - 2)
            };
            OldDarkSkin.MarkCustomColours(_actionRow);
            _actionRow.Controls.Add(_closeButton);

            // Root: header (auto), body (fills), 1px footer divider, action row (auto).
            _root = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = 1,
                RowCount = 4,
                BackColor = OldDarkSkin.Window,
                Margin = Padding.Empty,
                Padding = Padding.Empty
            };
            OldDarkSkin.MarkCustomColours(_root);
            _ = _root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
            _ = _root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            _ = _root.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));
            _ = _root.RowStyles.Add(new RowStyle(SizeType.Absolute, 1F));
            _ = _root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            _root.Controls.Add(_headerTable, 0, 0);
            _root.Controls.Add(_bodyHost, 0, 1);
            _root.Controls.Add(_footerDivider, 0, 2);
            _root.Controls.Add(_actionRow, 0, 3);
            Controls.Add(_root);
        }

        /// <summary>
        /// Raised when the Close button in the action row is clicked. The host closes the dialog or hides the control.
        /// </summary>
        public event EventHandler CloseRequested;

        /// <summary>
        /// The text of the Close button. Defaults to "Close". Changing it updates the button at once.
        /// </summary>
        public string CloseText
        {
            get { return _closeText; }
            set
            {
                _closeText = value ?? string.Empty;
                _closeButton.Text = _closeText;
            }
        }

        /// <summary>
        /// Shows a close button (×) at the top right of the header. Default false, so existing callers look as before.
        /// Clicking it raises <see cref="CloseRequested" />, the same as the Close button.
        /// </summary>
        public bool ShowHeaderClose
        {
            get { return _headerClose.Visible; }
            set { _headerClose.Visible = value; }
        }

        /// <summary>
        /// Shows the Close button in the action row. Default true. When false the button is removed from the row; the host's own
        /// actions stay. Turning it on again puts it back at the right end.
        /// </summary>
        public bool ShowFooterClose
        {
            get { return _actionRow.Controls.Contains(_closeButton); }
            set
            {
                if (value)
                {
                    if (!_actionRow.Controls.Contains(_closeButton))
                    {
                        _actionRow.Controls.Add(_closeButton);
                        _actionRow.Controls.SetChildIndex(_closeButton, 0);
                    }
                }
                else
                {
                    _actionRow.Controls.Remove(_closeButton);
                }
            }
        }

        /// <summary>
        /// Shows or hides the separator line under the header. The header row collapses with it.
        /// </summary>
        public bool ShowSeparator
        {
            get { return _showSeparator; }
            set
            {
                _showSeparator = value;
                _separator.Visible = value;
                _headerTable.RowStyles[2].Height = value ? _separatorHeight : 0F;
            }
        }

        /// <summary>
        /// The body control, docked to fill the middle of the layout. Setting it replaces the previous body,
        /// which is removed from the layout but not disposed. Null means no body.
        /// </summary>
        public Control Body
        {
            get { return _body; }
            set
            {
                if (ReferenceEquals(_body, value))
                {
                    return;
                }

                if (_body != null)
                {
                    _bodyHost.Controls.Remove(_body);
                }

                _body = value;

                if (_body != null)
                {
                    _body.Dock = DockStyle.Fill;
                    _bodyHost.Controls.Add(_body);
                }
            }
        }

        /// <summary>
        /// Sets the crumbs shown in the header as "section / category (region)". Null or empty parts show as empty text.
        /// The region is shown in parentheses only when it is not empty.
        /// </summary>
        public void SetCrumbs(string section, string category, string region)
        {
            _labelSection.Text = section ?? string.Empty;
            _labelCategory.Text = category ?? string.Empty;
            _labelRegion.Text = string.IsNullOrEmpty(region) ? string.Empty : "(" + region + ")";
        }

        /// <summary>
        /// Sets the bold name shown below the crumbs. The name wraps to the width of the control.
        /// </summary>
        public void SetName(string name)
        {
            // "&" is doubled so the name shows it literally (UseMnemonic is on).
            _labelName.Text = (name ?? string.Empty).Replace("&", "&&");
        }

        /// <summary>
        /// Adds a button to the right-to-left action row, after the buttons already added (and after Close).
        /// The first button added sits at the right. Returns the button so the host can enable or disable it.
        /// </summary>
        public Button AddAction(string text, EventHandler onClick)
        {
            Button button = CreateButton(text);
            if (onClick != null)
            {
                button.Click += onClick;
            }

            _actionRow.Controls.Add(button);
            return button;
        }

        /// <summary>
        /// Sets the Tab order of the action row. The buttons passed are tabbed to first, in the order given; the other
        /// action buttons (Close and any AddAction button not passed) follow in their current order. Only TabIndex changes,
        /// so the visual left-to-right order is the same. Old: ApplicationDialog.Designer.cs TabIndex (Download 9,
        /// Install 10, Add to Favorites 11, Help and Support 12, Report Issue 1182).
        /// </summary>
        public void SetActionTabOrder(params Control[] ordered)
        {
            int index = 0;

            if (ordered != null)
            {
                foreach (Control control in ordered)
                {
                    if (control != null && _actionRow.Controls.Contains(control))
                    {
                        control.TabIndex = index;
                        index++;
                    }
                }
            }

            foreach (Control control in _actionRow.Controls)
            {
                if (ordered == null || Array.IndexOf(ordered, control) < 0)
                {
                    control.TabIndex = index;
                    index++;
                }
            }
        }

        protected override void OnResize(EventArgs e)
        {
            // The name wraps to the width of the header, less its side padding.
            int pad = Font.Height / 2;
            _labelName.MaximumSize = new Size(Math.Max(1, ClientSize.Width - (pad * 2)), 0);
            base.OnResize(e);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            if (e == null || e.Graphics == null || !OldDarkSkin.Enabled)
            {
                return;
            }

            Rectangle r = ClientRectangle;
            if (r.Width < 3 || r.Height < 4)
            {
                return;
            }

            using (Pen border = new Pen(OldDarkSkin.BorderStrong))
            {
                e.Graphics.DrawRectangle(border, 0, 0, r.Width - 1, r.Height - 1);
            }

            using (SolidBrush rail = new SolidBrush(OldDarkSkin.Accent))
            {
                e.Graphics.FillRectangle(rail, 0, 0, r.Width, 3);
            }
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                _boldFont.Dispose();
                _titleFont.Dispose();
            }
            base.Dispose(disposing);
        }

        private Label CreateLabel(Padding margin)
        {
            Label label = new Label
            {
                AutoSize = true,
                UseMnemonic = false,
                Font = this.Font,
                ForeColor = OldDarkSkin.TextMuted,
                BackColor = Color.Transparent,
                Text = string.Empty,
                Margin = margin,
                // An AutoSize label with empty text measures 0 wide on Mono, and a zero-width control cannot be drawn
                // (Bitmap(0, h) fails). 1 px keeps empty crumbs (region, category) harmless; labels with text are unaffected.
                MinimumSize = new Size(1, 0)
            };
            OldDarkSkin.MarkCustomColours(label);
            return label;
        }

        private Button CreateButton(string text)
        {
            int h = Font.Height;
            return new DarkButton
            {
                Radius = 6,
                AutoSize = true,
                MinimumSize = new Size(h * 5, h + 14),
                Margin = new Padding(4, 2, 4, 2),
                Text = text ?? string.Empty
            };
        }

        private void CloseButton_Click(object sender, EventArgs e)
        {
            CloseRequested?.Invoke(this, EventArgs.Empty);
        }
    }
}
