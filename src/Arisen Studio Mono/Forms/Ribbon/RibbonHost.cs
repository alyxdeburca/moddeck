using System;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;
using ArisenStudio.Controls;

namespace ArisenStudio.Shell
{
    /// <summary>
    /// ModDeck two-tier command header: a 3 px Signal Vermilion hardware rail, a 44 px primary brand + mode-switcher bar
    /// (ModDeck mark, Home/Tools segmented switcher, active profile chip, right-aligned update/donate actions), and a compact
    /// 38 px single-line command deck for the active tab. Keeps the exact public surface expected by RibbonBar, ShellForm,
    /// and PageCaptureRunner.
    /// </summary>
    internal sealed class RibbonHost : Panel
    {
        public const string HomeTab = "Home";
        public const string ToolsTab = "Tools";

        /// <summary>Tag placed on a primary call-to-action ToolStripButton so BorderlessRenderer paints it in Signal Vermilion.</summary>
        internal const string PrimaryButtonTag = "moddeck-primary";

        /// <summary>Tag placed on a quiet ghost ToolStripButton (such as Donate) so it stays understated.</summary>
        internal const string GhostButtonTag = "moddeck-ghost";

        private readonly Panel _topRail;
        private readonly TableLayoutPanel _headerBar;
        private readonly Panel _content;
        private readonly Dictionary<string, Button> _tabButtons = new Dictionary<string, Button>();
        private readonly Dictionary<string, Panel> _tabUnderlines = new Dictionary<string, Panel>();
        private readonly Dictionary<string, FlowLayoutPanel> _tabPages = new Dictionary<string, FlowLayoutPanel>();
        private readonly Font _boldFont;
        private readonly Font _brandFont;
        private readonly FlowLayoutPanel _leftCluster;
        private readonly Label _profileName;
        private readonly Panel _profilePill;
        private string _selectedTab;

        /// <summary>Shows the active console profile name in the header chip. Null or empty hides the chip.</summary>
        public void SetProfileName(string name)
        {
            string text = (name ?? string.Empty).Trim();
            _profileName.Text = text;
            if (text.Length > 0)
            {
                Size measured = TextRenderer.MeasureText(text, _boldFont, Size.Empty, TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix);
                int pillWidth = Math.Max(64, measured.Width + 22);
                int pillHeight = Math.Max(26, measured.Height + 10);
                _profilePill.Size = new Size(pillWidth, pillHeight);
                if (!_leftCluster.Controls.Contains(_profilePill))
                {
                    _leftCluster.Controls.Add(_profilePill);
                }
                _profilePill.Visible = true;
                _leftCluster.PerformLayout();
            }
            else
            {
                _profilePill.Visible = false;
                if (_leftCluster.Controls.Contains(_profilePill))
                {
                    _leftCluster.Controls.Remove(_profilePill);
                }
            }
        }

        public RibbonHost()
        {
            Font = SystemFonts.MessageBoxFont;
            _boldFont = AppFonts.Bold(Font);
            _brandFont = AppFonts.Bold(new Font(AppFonts.Family, 11F, FontStyle.Regular, GraphicsUnit.Point));
            Dock = DockStyle.Top;
            AutoSize = true;
            AutoSizeMode = AutoSizeMode.GrowAndShrink;
            BackColor = OldDarkSkin.Chrome;
            OldDarkSkin.MarkCustomColours(this);

            // Tier 2 (bottom of header): compact single-line command deck (38 px tall) on recessed SubChrome with 1 px bottom border.
            int deckHeight = Math.Max(38, Font.Height + 22);
            _content = new Panel
            {
                Dock = DockStyle.Top,
                AutoSize = false,
                AutoScroll = true,
                Height = deckHeight,
                BackColor = OldDarkSkin.SubChrome,
                Padding = new Padding(8, 0, 8, 1)
            };
            OldDarkSkin.MarkCustomColours(_content);
            _content.Paint += (s, e) =>
            {
                using (Pen pen = new Pen(OldDarkSkin.Border))
                {
                    int y = _content.ClientSize.Height - 1;
                    e.Graphics.DrawLine(pen, 0, y, _content.ClientSize.Width, y);
                }
            };

            foreach (string tab in new[] { HomeTab, ToolsTab })
            {
                FlowLayoutPanel page = new FlowLayoutPanel
                {
                    Dock = DockStyle.None,
                    AutoSize = true,
                    AutoSizeMode = AutoSizeMode.GrowAndShrink,
                    WrapContents = false,
                    FlowDirection = FlowDirection.LeftToRight,
                    BackColor = OldDarkSkin.SubChrome,
                    Padding = new Padding(0, 3, 0, 2),
                    Margin = Padding.Empty,
                    Visible = false
                };
                OldDarkSkin.MarkCustomColours(page);
                _tabPages[tab] = page;
            }
            Controls.Add(_content);

            // Tier 1: Brand mark + wordmark | Segmented Mode Switcher | Active Profile Chip | Right HeaderStrip.
            PictureBox brandMark = new PictureBox
            {
                Size = new Size(24, 24),
                SizeMode = PictureBoxSizeMode.Zoom,
                Image = RibbonIcons.LoadBrandMark(24),
                BackColor = OldDarkSkin.Chrome,
                Margin = new Padding(12, 9, 8, 9)
            };
            OldDarkSkin.MarkCustomColours(brandMark);

            Label brandTitle = new BoldLabel
            {
                Text = "ModDeck",
                AutoSize = true,
                Font = _brandFont,
                ForeColor = OldDarkSkin.Text,
                BackColor = Color.Transparent,
                Margin = new Padding(0, 11, 14, 10)
            };
            OldDarkSkin.MarkCustomColours(brandTitle);

            Panel brandDivider = new Panel
            {
                Size = new Size(1, 20),
                BackColor = OldDarkSkin.Border,
                Margin = new Padding(0, 11, 14, 11)
            };
            OldDarkSkin.MarkCustomColours(brandDivider);

            // Segmented control well (#0c0d0f with 1 px #26292e border).
            FlowLayoutPanel segmentedTabs = new FlowLayoutPanel
            {
                AutoSize = true,
                AutoSizeMode = AutoSizeMode.GrowAndShrink,
                WrapContents = false,
                FlowDirection = FlowDirection.LeftToRight,
                BackColor = OldDarkSkin.Window,
                Padding = new Padding(3, 3, 3, 3),
                Margin = new Padding(0, 6, 12, 6)
            };
            OldDarkSkin.MarkCustomColours(segmentedTabs);
            segmentedTabs.Paint += (s, e) =>
            {
                SkinShapes.Outline(e.Graphics, segmentedTabs.ClientRectangle, 6, OldDarkSkin.Border);
            };
            segmentedTabs.Controls.Add(MakeTab(HomeTab));
            segmentedTabs.Controls.Add(MakeTab(ToolsTab));

            // Active console profile chip (hidden until a profile name is set).
            _profileName = new BoldLabel
            {
                AutoSize = false,
                Dock = DockStyle.Fill,
                Font = _boldFont,
                ForeColor = OldDarkSkin.TextMuted,
                BackColor = Color.Transparent,
                TextAlign = ContentAlignment.MiddleCenter,
                UseMnemonic = false,
                Text = string.Empty
            };
            OldDarkSkin.MarkCustomColours(_profileName);

            _profilePill = new Panel
            {
                AutoSize = false,
                Size = new Size(96, 26),
                BackColor = OldDarkSkin.SurfaceRaised,
                Padding = new Padding(6, 0, 6, 0),
                Margin = new Padding(0, 9, 8, 8),
                Visible = false
            };
            OldDarkSkin.MarkCustomColours(_profilePill);
            _profilePill.Controls.Add(_profileName);
            _profilePill.Paint += (s, e) =>
            {
                SkinShapes.Outline(e.Graphics, _profilePill.ClientRectangle, 5, OldDarkSkin.BorderStrong);
            };

            _leftCluster = new FlowLayoutPanel
            {
                AutoSize = true,
                AutoSizeMode = AutoSizeMode.GrowAndShrink,
                WrapContents = false,
                FlowDirection = FlowDirection.LeftToRight,
                BackColor = OldDarkSkin.Chrome,
                Margin = Padding.Empty,
                Padding = Padding.Empty
            };
            OldDarkSkin.MarkCustomColours(_leftCluster);
            _leftCluster.Controls.Add(brandMark);
            _leftCluster.Controls.Add(brandTitle);
            _leftCluster.Controls.Add(brandDivider);
            _leftCluster.Controls.Add(segmentedTabs);

            HeaderStrip = new ActionStrip
            {
                Dock = DockStyle.Fill,
                BackColor = OldDarkSkin.Chrome,
                Padding = new Padding(0, 6, 10, 6),
                ImageScalingSize = new Size(16, 16),
                Renderer = new BorderlessRenderer()
            };
            OldDarkSkin.MarkCustomColours(HeaderStrip);

            _headerBar = new TableLayoutPanel
            {
                Dock = DockStyle.Top,
                AutoSize = false,
                Height = 44,
                ColumnCount = 2,
                RowCount = 1,
                BackColor = OldDarkSkin.Chrome,
                Margin = Padding.Empty,
                Padding = new Padding(0, 0, 0, 1)
            };
            OldDarkSkin.MarkCustomColours(_headerBar);
            _ = _headerBar.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            _ = _headerBar.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
            _ = _headerBar.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));
            _headerBar.Controls.Add(_leftCluster, 0, 0);
            _headerBar.Controls.Add(HeaderStrip, 1, 0);
            _headerBar.Paint += (s, e) =>
            {
                using (Pen pen = new Pen(OldDarkSkin.Border))
                {
                    int y = _headerBar.ClientSize.Height - 1;
                    e.Graphics.DrawLine(pen, 0, y, _headerBar.ClientSize.Width, y);
                }
            };
            Controls.Add(_headerBar);

            // Signature 3 px Signal Vermilion hardware rail bleeding across y = 0.
            _topRail = new Panel
            {
                Dock = DockStyle.Top,
                Height = 3,
                BackColor = OldDarkSkin.Accent,
                Margin = Padding.Empty
            };
            OldDarkSkin.MarkCustomColours(_topRail);
            Controls.Add(_topRail);

            SelectTab(HomeTab);
        }

        /// <summary>Re-applies the borderless renderer across all strips after OldDarkSkin.Attach runs.</summary>
        public void UseBorderlessRenderers()
        {
            ApplyBorderlessRenderer(this);
            foreach (FlowLayoutPanel page in _tabPages.Values)
            {
                ApplyBorderlessRenderer(page);
            }
        }

        /// <summary>Diagnostic helper used by PageCaptureRunner.</summary>
        public void ReportRibbonBorders()
        {
            ReportBorders(this, "ribbon");
            foreach (KeyValuePair<string, FlowLayoutPanel> page in _tabPages)
            {
                ReportBorders(page.Value, "page " + page.Key);
            }
        }

        private static void ReportBorders(Control parent, string path)
        {
            foreach (Control child in parent.Controls)
            {
                string name = child.GetType().Name;
                ToolStrip strip = child as ToolStrip;
                if (strip != null)
                {
                    Console.WriteLine("PAGE-CAPTURE ribbon strip " + path + " renderer=" + (strip.Renderer == null ? "null" : strip.Renderer.GetType().Name) + " size=" + strip.Size + " grip=" + strip.GripStyle + " renderMode=" + strip.RenderMode + " padding=" + strip.Padding + " dock=" + strip.Dock);
                }
                Panel panel = child as Panel;
                if (panel != null)
                {
                    Console.WriteLine("PAGE-CAPTURE ribbon panel " + path + " " + name + " border=" + panel.BorderStyle + " size=" + panel.Size);
                }
                ReportBorders(child, path + "/" + name);
            }
        }

        private static void ApplyBorderlessRenderer(Control parent)
        {
            foreach (Control child in parent.Controls)
            {
                ToolStrip strip = child as ToolStrip;
                if (strip != null)
                {
                    strip.Renderer = new BorderlessRenderer();
                }
                ApplyBorderlessRenderer(child);
            }
        }

        /// <summary>The strip on the right of the header bar (donate and update buttons).</summary>
        public ActionStrip HeaderStrip { get; private set; }

        /// <summary>The tab that is shown now (HomeTab or ToolsTab).</summary>
        public string SelectedTab
        {
            get { return _selectedTab; }
        }

        /// <summary>
        /// Adds a horizontal command group to a tab page and returns its compact strip.
        /// Groups are separated by a crisp 1 px machined vertical divider on the right.
        /// </summary>
        public ToolStrip AddGroup(string tab, string caption)
        {
            FlowLayoutPanel page;
            if (tab == null || !_tabPages.TryGetValue(tab, out page))
            {
                return null;
            }

            ToolStrip strip = new BorderlessStrip
            {
                Dock = DockStyle.None,
                AutoSize = true,
                GripStyle = ToolStripGripStyle.Hidden,
                ImageScalingSize = new Size(18, 18),
                Font = Font,
                Padding = new Padding(2, 0, 6, 0),
                BackColor = OldDarkSkin.SubChrome,
                ForeColor = OldDarkSkin.Text,
                MinimumSize = new Size(0, Math.Max(30, Font.Height + 14)),
                Renderer = new BorderlessRenderer()
            };
            OldDarkSkin.MarkCustomColours(strip);

            Panel wrapper = new Panel
            {
                AutoSize = true,
                AutoSizeMode = AutoSizeMode.GrowAndShrink,
                BackColor = OldDarkSkin.SubChrome,
                Margin = new Padding(0, 0, 6, 0),
                Padding = new Padding(0, 0, 6, 0)
            };
            OldDarkSkin.MarkCustomColours(wrapper);
            wrapper.Controls.Add(strip);

            wrapper.Paint += delegate (object sender, PaintEventArgs e)
            {
                // Draw a crisp 1 px vertical divider on the right edge of every group except the last visible one.
                if (!IsLastVisibleGroup(page, wrapper))
                {
                    using (Pen pen = new Pen(OldDarkSkin.Border))
                    {
                        int x = wrapper.ClientSize.Width - 1;
                        e.Graphics.DrawLine(pen, x, 6, x, Math.Max(6, wrapper.ClientSize.Height - 7));
                    }
                }
            };

            page.Controls.Add(wrapper);
            return strip;
        }

        private static bool IsLastVisibleGroup(FlowLayoutPanel page, Control current)
        {
            Control last = null;
            foreach (Control child in page.Controls)
            {
                if (child.Visible)
                {
                    last = child;
                }
            }
            return ReferenceEquals(last, current);
        }

        /// <summary>Shows one tab page and updates the segmented switcher state.</summary>
        public void SelectTab(string tab)
        {
            if (tab == null || !_tabPages.ContainsKey(tab))
            {
                return;
            }

            FlowLayoutPanel selected = _tabPages[tab];
            _content.SuspendLayout();
            _content.Controls.Clear();
            selected.Visible = true;
            _content.Controls.Add(selected);
            _content.ResumeLayout(true);

            foreach (KeyValuePair<string, Button> button in _tabButtons)
            {
                bool on = button.Key == tab;
                button.Value.Font = on ? _boldFont : Font;
                button.Value.BackColor = on ? OldDarkSkin.SurfaceRaised : OldDarkSkin.Window;
                button.Value.ForeColor = on ? OldDarkSkin.Text : OldDarkSkin.TextMuted;
            }

            foreach (KeyValuePair<string, Panel> underline in _tabUnderlines)
            {
                underline.Value.BackColor = underline.Key == tab ? OldDarkSkin.Accent : OldDarkSkin.Window;
            }

            _selectedTab = tab;
        }

        private Control MakeTab(string tab)
        {
            Button button = new Button
            {
                Text = tab,
                FlatStyle = FlatStyle.Flat,
                AutoSize = true,
                MinimumSize = new Size(64, 24),
                Padding = new Padding(10, 0, 10, 0),
                Margin = Padding.Empty,
                BackColor = OldDarkSkin.Window,
                ForeColor = OldDarkSkin.TextMuted,
                TabStop = false,
                UseMnemonic = false,
                Cursor = Cursors.Hand
            };
            button.FlatAppearance.BorderSize = 0;
            button.FlatAppearance.MouseOverBackColor = OldDarkSkin.Hover;
            button.FlatAppearance.MouseDownBackColor = OldDarkSkin.Selection;
            OldDarkSkin.MarkCustomColours(button);
            button.Click += (s, e) => SelectTab(tab);
            _tabButtons[tab] = button;

            Panel underline = new Panel { Dock = DockStyle.Bottom, Height = 2, BackColor = OldDarkSkin.Window };
            OldDarkSkin.MarkCustomColours(underline);
            _tabUnderlines[tab] = underline;

            Panel cell = new Panel { AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, Margin = new Padding(0, 0, 2, 0), BackColor = OldDarkSkin.Window };
            OldDarkSkin.MarkCustomColours(cell);
            cell.Controls.Add(underline);
            cell.Controls.Add(button);
            return cell;
        }

        /// <summary>
        /// A ToolStrip that paints over Mono's native 1 px light frame around ToolStrip controls.
        /// </summary>
        internal sealed class BorderlessStrip : ToolStrip
        {
            protected override void OnPaint(PaintEventArgs e)
            {
                base.OnPaint(e);
                OverpaintFrame(e.Graphics, ClientRectangle, BackColor);
            }

            internal static void OverpaintFrame(Graphics g, Rectangle r, Color back)
            {
                if (g == null || r.Width < 3 || r.Height < 3)
                {
                    return;
                }

                using (Pen pen = new Pen(back))
                {
                    g.DrawRectangle(pen, r.X, r.Y, r.Width - 1, r.Height - 1);
                }

                using (SolidBrush brush = new SolidBrush(back))
                {
                    int bottom = r.Bottom - 2;
                    g.FillRectangle(brush, r.Right - 3, bottom, 3, 2);
                    g.FillRectangle(brush, r.X, bottom, 3, 2);
                }
            }
        }

        internal sealed class BorderlessRenderer : ToolStripRenderer
        {
            protected override void OnRenderToolStripBorder(ToolStripRenderEventArgs e)
            {
                if (e != null && e.ToolStrip is ToolStripDropDown && e.Graphics != null)
                {
                    Rectangle r = e.AffectedBounds;
                    if (r.Width > 1 && r.Height > 1)
                    {
                        using (Pen pen = new Pen(OldDarkSkin.BorderStrong))
                        {
                            e.Graphics.DrawRectangle(pen, r.X, r.Y, r.Width - 1, r.Height - 1);
                        }
                    }
                }
            }

            protected override void OnRenderItemBackground(ToolStripItemRenderEventArgs e)
            {
                if (e == null || e.Item == null || e.Graphics == null)
                {
                    return;
                }

                if (e.ToolStrip is ToolStripDropDown)
                {
                    if (e.Item.Selected && e.Item.Enabled)
                    {
                        Rectangle r = new Rectangle(4, 1, Math.Max(1, e.Item.Width - 8), Math.Max(1, e.Item.Height - 2));
                        SkinShapes.Fill(e.Graphics, r, 4, OldDarkSkin.Hover);
                    }
                    return;
                }
            }

            protected override void OnRenderItemText(ToolStripItemTextRenderEventArgs e)
            {
                if (string.IsNullOrEmpty(e.Text))
                {
                    return;
                }

                Color color = e.TextColor;
                string tag = e.Item.Tag as string;
                ToolStripButton button = e.Item as ToolStripButton;
                bool isPrimary = string.Equals(tag, PrimaryButtonTag, StringComparison.Ordinal);
                bool isGhost = string.Equals(tag, GhostButtonTag, StringComparison.Ordinal);

                if (!e.Item.Enabled)
                {
                    color = OldDarkSkin.Disabled;
                }
                else if (isPrimary)
                {
                    color = OldDarkSkin.AccentInk;
                }
                else if (button != null && button.Checked)
                {
                    color = OldDarkSkin.AccentHover;
                }
                else if (isGhost)
                {
                    color = e.Item.Selected ? OldDarkSkin.Text : OldDarkSkin.TextMuted;
                }
                else
                {
                    color = OldDarkSkin.Text;
                }

                TextRenderer.DrawText(e.Graphics, e.Text, e.TextFont, e.TextRectangle, color, e.TextFormat);
            }

            protected override void OnRenderItemImage(ToolStripItemImageRenderEventArgs e)
            {
                if (e.Image == null)
                {
                    return;
                }
                if (e.Item.Enabled)
                {
                    e.Graphics.DrawImage(e.Image, e.ImageRectangle);
                }
                else
                {
                    using (var attrs = new System.Drawing.Imaging.ImageAttributes())
                    {
                        var matrix = new System.Drawing.Imaging.ColorMatrix { Matrix33 = 0.42f };
                        attrs.SetColorMatrix(matrix);
                        e.Graphics.DrawImage(e.Image, e.ImageRectangle, 0, 0, e.Image.Width, e.Image.Height, GraphicsUnit.Pixel, attrs);
                    }
                }
            }

            protected override void OnRenderToolStripBackground(ToolStripRenderEventArgs e)
            {
                Color back = e.ToolStrip is ToolStripDropDown ? OldDarkSkin.Panel : e.ToolStrip.BackColor;
                using (SolidBrush brush = new SolidBrush(back))
                {
                    e.Graphics.FillRectangle(brush, e.AffectedBounds);
                }
            }

            protected override void OnRenderSeparator(ToolStripSeparatorRenderEventArgs e)
            {
                if (e == null || e.Graphics == null || e.Item == null)
                {
                    return;
                }

                using (Pen pen = new Pen(OldDarkSkin.Border))
                {
                    if (e.Vertical)
                    {
                        int x = e.Item.Width / 2;
                        e.Graphics.DrawLine(pen, x, 5, x, Math.Max(5, e.Item.Height - 6));
                    }
                    else
                    {
                        int y = e.Item.Height / 2;
                        e.Graphics.DrawLine(pen, 8, y, Math.Max(8, e.Item.Width - 8), y);
                    }
                }
            }

            protected override void OnRenderArrow(ToolStripArrowRenderEventArgs e)
            {
                if (e == null)
                {
                    return;
                }
                e.ArrowColor = e.Item != null && e.Item.Enabled ? OldDarkSkin.TextMuted : OldDarkSkin.Disabled;
                base.OnRenderArrow(e);
            }

            protected override void OnRenderDropDownButtonBackground(ToolStripItemRenderEventArgs e)
            {
                RenderPillBackground(e);
            }

            protected override void OnRenderButtonBackground(ToolStripItemRenderEventArgs e)
            {
                RenderPillBackground(e);
            }

            private static void RenderPillBackground(ToolStripItemRenderEventArgs e)
            {
                if (e == null || e.Item == null || e.Graphics == null)
                {
                    return;
                }

                Rectangle bounds = new Rectangle(1, 2, Math.Max(1, e.Item.Width - 2), Math.Max(1, e.Item.Height - 4));
                string tag = e.Item.Tag as string;
                bool isPrimary = string.Equals(tag, PrimaryButtonTag, StringComparison.Ordinal);
                ToolStripButton button = e.Item as ToolStripButton;
                bool isChecked = button != null && button.Checked;

                if (isPrimary && e.Item.Enabled)
                {
                    Color fill = e.Item.Pressed ? OldDarkSkin.AccentPressed : (e.Item.Selected ? OldDarkSkin.AccentHover : OldDarkSkin.Accent);
                    SkinShapes.Fill(e.Graphics, bounds, 5, fill);
                    return;
                }

                if (isChecked && e.Item.Enabled)
                {
                    SkinShapes.Fill(e.Graphics, bounds, 5, OldDarkSkin.AccentTint);
                    SkinShapes.Outline(e.Graphics, bounds, 5, OldDarkSkin.Accent);
                    return;
                }

                if ((e.Item.Selected || e.Item.Pressed) && e.Item.Enabled)
                {
                    Color fill = e.Item.Pressed ? OldDarkSkin.Selection : OldDarkSkin.SurfaceRaised;
                    SkinShapes.Fill(e.Graphics, bounds, 5, fill);
                    SkinShapes.Outline(e.Graphics, bounds, 5, OldDarkSkin.BorderStrong);
                }
            }
        }

        protected override void Dispose(bool disposing)
        {
            base.Dispose(disposing);

            if (disposing)
            {
                if (_profilePill != null && !_profilePill.IsDisposed)
                {
                    _profilePill.Dispose();
                }
                foreach (FlowLayoutPanel page in _tabPages.Values)
                {
                    if (page != null && !page.IsDisposed)
                    {
                        page.Dispose();
                    }
                }
                _boldFont.Dispose();
                _brandFont.Dispose();
            }
        }
    }
}
