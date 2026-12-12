using System;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;

namespace ArisenStudio.Controls
{
    /// <summary>
    /// A stock TabControl wrapper used by the detail dialogs. Pages are addressed by a string id.
    ///
    /// Visibility: TabControl has no per-page visibility, so every registered page is kept in an
    /// ordered master list. Showing or hiding a page rebuilds TabPages from the visible subset, in
    /// registration order. The current selection is kept when its page stays visible; otherwise the
    /// first visible page is selected.
    ///
    /// Counting: SelectedIndex and PageCount refer to visible pages only, matching the tab strip.
    /// Find and SetTitle work on hidden pages too.
    ///
    /// Drawing: the TabControl keeps the pages and their content (the page capture counts a page's controls). Its own strip is hidden
    /// (Buttons appearance, 1 px headers) and it is placed FrameBleed pixels larger than its host, which clips it: Mono's native
    /// TabControl paints a cream frame whatever the BackColor, and that frame falls outside the visible area. The headers are flat
    /// buttons above the host (dark selected tab with a blue accent line under it, as the Windows details tabs), and clicking one
    /// selects the page.
    /// </summary>
    internal class PageTabs : UserControl
    {
        /// <summary>How far the hidden TabControl extends past its host on every side. The host clips the difference.</summary>
        internal const int FrameBleed = 4;

        private sealed class PageEntry
        {
            public PageEntry(string id, TabPage page)
            {
                Id = id;
                Page = page;
                Visible = true;
            }

            public string Id { get; private set; }
            public TabPage Page { get; private set; }
            public bool Visible { get; set; }
        }

        private sealed class HeaderItem
        {
            public int Index;
            public Panel Host;
            public Button Button;
            public Panel Accent;
        }

        private readonly TabControl _tabs;
        private readonly Panel _body;
        private readonly FlowLayoutPanel _header;
        private readonly List<PageEntry> _entries = new List<PageEntry>();
        private readonly List<HeaderItem> _headers = new List<HeaderItem>();
        private readonly Font _boldFont;
        private readonly int _headerHeight;
        private string _reportedId;
        private bool _rebuilding;
        private int _accentIndex = -1;

        public PageTabs()
        {
            Font = SystemFonts.MessageBoxFont;
            BackColor = PanelColour();
            ForeColor = TextColour();
            _boldFont = AppFonts.Bold(Font);
            _headerHeight = Font.Height + 14;

            _tabs = new TabControl
            {
                // Buttons appearance with 1 px headers: no native strip to paint, and the pages are the only visible part.
                Appearance = TabAppearance.Buttons,
                SizeMode = TabSizeMode.Fixed,
                Margin = Padding.Empty,
                Padding = new Point(0, 0),
                BackColor = PanelColour(),
                ForeColor = TextColour()
            };
            _tabs.ItemSize = new Size(1, 1);
            _tabs.SelectedIndexChanged += OnTabsSelectedIndexChanged;

            // The host clips the TabControl, which is placed FrameBleed pixels larger on every side (see LayoutTabs).
            _body = new Panel
            {
                Dock = DockStyle.Fill,
                BackColor = PanelColour(),
                Margin = Padding.Empty,
                Padding = Padding.Empty
            };
            _body.Controls.Add(_tabs);
            _body.Resize += OnBodyResize;

            _header = new FlowLayoutPanel
            {
                Dock = DockStyle.Top,
                Height = _headerHeight + 2,
                AutoSize = false,
                WrapContents = false,
                FlowDirection = FlowDirection.LeftToRight,
                Margin = Padding.Empty,
                Padding = new Padding(0, 0, 0, 1),
                BackColor = PanelColour()
            };
            _header.Paint += OnHeaderPaint;

            // The Fill control is added first, so the header docks to the top above it.
            Controls.Add(_body);
            Controls.Add(_header);
            LayoutTabs();
        }

        /// <summary>Raised when the selected page's id changes. Not raised during SetPageVisible rebuilds unless the id actually changed.</summary>
        public event EventHandler SelectedIdChanged;

        /// <summary>Number of visible pages.</summary>
        public int PageCount
        {
            get { return _tabs.TabCount; }
        }

        /// <summary>Id of the selected visible page, or null when no page is visible.</summary>
        public string SelectedId
        {
            get
            {
                PageEntry entry = EntryForPage(_tabs.SelectedTab);
                return entry == null ? null : entry.Id;
            }
            set
            {
                if (string.IsNullOrEmpty(value)) throw new ArgumentException("A page id is required.", "value");
                PageEntry entry = FindEntry(value);
                if (entry == null) throw new ArgumentException("No page has id '" + value + "'.", "value");
                if (!entry.Visible) throw new ArgumentException("Page '" + value + "' is hidden.", "value");
                _tabs.SelectedTab = entry.Page;
                UpdateHeaders();
                RaiseIfChanged();
            }
        }

        /// <summary>Index among visible pages. Setting an index outside 0..PageCount-1 throws.</summary>
        public int SelectedIndex
        {
            get { return _tabs.SelectedIndex; }
            set
            {
                if (value < 0 || value >= _tabs.TabCount) throw new ArgumentOutOfRangeException("value");
                _tabs.SelectedIndex = value;
                UpdateHeaders();
                RaiseIfChanged();
            }
        }

        /// <summary>The index of the visible header whose accent line is drawn (-1 when none). It is the selected index by construction (checked).</summary>
        internal int AccentIndex
        {
            get { return _accentIndex; }
        }

        /// <summary>The number of header buttons drawn: one per visible page (checked).</summary>
        internal int HeaderCount
        {
            get { return _headers.Count; }
        }

        /// <summary>
        /// Adds a page at the end. The content control is docked to fill the page.
        /// Throws ArgumentException for an empty or duplicate id.
        /// </summary>
        public TabPage AddPage(string id, string title, Control content)
        {
            if (string.IsNullOrEmpty(id)) throw new ArgumentException("A page id is required.", "id");
            if (title == null) throw new ArgumentNullException("title");
            if (content == null) throw new ArgumentNullException("content");
            if (FindEntry(id) != null) throw new ArgumentException("Duplicate page id '" + id + "'.", "id");

            var page = new TabPage(title);
            page.Name = id;
            // The page body takes the skin colours (UseVisualStyleBackColor would paint the stock cream).
            page.UseVisualStyleBackColor = false;
            page.BackColor = PanelColour();
            page.ForeColor = TextColour();
            page.Padding = PagePadding();
            content.Dock = DockStyle.Fill;
            page.Controls.Add(content);

            _entries.Add(new PageEntry(id, page));
            _tabs.TabPages.Add(page);
            RebuildHeaders();
            RaiseIfChanged();
            return page;
        }

        /// <summary>Returns the page with this id, whether visible or hidden, or null if unknown.</summary>
        public TabPage Find(string id)
        {
            PageEntry entry = FindEntry(id);
            return entry == null ? null : entry.Page;
        }

        /// <summary>
        /// Shows or hides a page. Returns false only when the id is unknown (nothing changes);
        /// returns true when the page exists, whether or not its state changed.
        /// </summary>
        public bool SetPageVisible(string id, bool visible)
        {
            PageEntry entry = FindEntry(id);
            if (entry == null) return false;
            if (entry.Visible == visible) return true;

            entry.Visible = visible;
            Rebuild();
            return true;
        }

        /// <summary>Changes a page's tab caption. Returns false when the id is unknown.</summary>
        public bool SetTitle(string id, string title)
        {
            if (title == null) throw new ArgumentNullException("title");
            PageEntry entry = FindEntry(id);
            if (entry == null) return false;

            entry.Page.Text = title;
            if (entry.Visible) RebuildHeaders();
            return true;
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                // Hidden pages are not in the TabControl's tree, so they are disposed here.
                foreach (PageEntry entry in _entries)
                {
                    if (!entry.Visible) entry.Page.Dispose();
                }
                _boldFont.Dispose();
            }
            base.Dispose(disposing);
        }

        // The TabControl fills the host and extends FrameBleed past it on every side (and extra on top to clip Mono's tab edge line).
        private void LayoutTabs()
        {
            if (_body.IsDisposed || _tabs.IsDisposed)
            {
                return;
            }

            int width = Math.Max(0, _body.ClientSize.Width);
            int height = Math.Max(0, _body.ClientSize.Height);
            int topBleed = FrameBleed + 4;
            _tabs.Bounds = new Rectangle(-FrameBleed, -topBleed, width + 2 * FrameBleed, height + topBleed + FrameBleed);
        }

        private void OnBodyResize(object sender, EventArgs e)
        {
            LayoutTabs();
        }

        private void Rebuild()
        {
            string keepId = SelectedId;
            _rebuilding = true;
            try
            {
                _tabs.SuspendLayout();
                _tabs.TabPages.Clear();

                PageEntry keep = null;
                foreach (PageEntry entry in _entries)
                {
                    if (!entry.Visible) continue;
                    _tabs.TabPages.Add(entry.Page);
                    if (entry.Id == keepId) keep = entry;
                }

                if (keep != null) _tabs.SelectedTab = keep.Page;
                else if (_tabs.TabCount > 0) _tabs.SelectedIndex = 0;
                RebuildHeaders();
            }
            finally
            {
                _tabs.ResumeLayout();
                _rebuilding = false;
            }
            RaiseIfChanged();
        }

        // One flat button per visible page, with its accent line under it. Built again whenever the pages or captions change.
        private void RebuildHeaders()
        {
            foreach (HeaderItem old in _headers)
            {
                _header.Controls.Remove(old.Host);
                old.Host.Dispose();
            }
            _headers.Clear();

            int pad = Math.Max(4, Font.Height * 2 / 3);
            for (int i = 0; i < _tabs.TabCount; i++)
            {
                TabPage page = _tabs.TabPages[i];
                int index = i;

                Button button = new Button
                {
                    Dock = DockStyle.Fill,
                    FlatStyle = FlatStyle.Flat,
                    UseMnemonic = false,
                    TabStop = false,
                    Text = page.Text,
                    Font = this.Font,
                    Margin = Padding.Empty
                };
                button.FlatAppearance.BorderSize = 0;
                button.Click += (s, e) => SelectIndexFromHeader(index);

                Panel accent = new Panel
                {
                    Dock = DockStyle.Bottom,
                    Height = 2,
                    Margin = Padding.Empty,
                    BackColor = PanelColour()
                };

                int width = TextRenderer.MeasureText(page.Text ?? string.Empty, this.Font).Width + pad * 2;
                // The host takes the panel colour explicitly: an unset panel showed the stock light colour on Mono (CI run 14).
                Panel host = new Panel
                {
                    Width = width,
                    Height = _headerHeight,
                    Margin = Padding.Empty,
                    BackColor = PanelColour()
                };
                host.Controls.Add(button);
                host.Controls.Add(accent);

                HeaderItem item = new HeaderItem { Index = index, Host = host, Button = button, Accent = accent };
                _headers.Add(item);
                _header.Controls.Add(host);
            }
            UpdateHeaders();
        }

            // The selected header is raised with a Signal Vermilion underline and crisp primary text; inactive tabs stay muted.
        private void UpdateHeaders()
        {
            int selected = _tabs.SelectedIndex;
            bool skin = OldDarkSkin.Enabled;
            foreach (HeaderItem item in _headers)
            {
                bool on = item.Index == selected;
                item.Button.BackColor = on ? (skin ? OldDarkSkin.SurfaceRaised : SystemColors.ControlLightLight) : PanelColour();
                item.Button.ForeColor = on ? TextColour() : (skin ? OldDarkSkin.TextMuted : SystemColors.ControlText);
                item.Button.Font = on ? _boldFont : this.Font;
                item.Accent.BackColor = on ? (skin ? OldDarkSkin.Accent : SystemColors.Highlight) : (skin ? OldDarkSkin.Border : SystemColors.ControlDark);
            }
            _accentIndex = selected;
            _header.Invalidate();
        }

        private void OnHeaderPaint(object sender, PaintEventArgs e)
        {
            if (e == null || e.Graphics == null || !OldDarkSkin.Enabled)
            {
                return;
            }

            int y = _header.ClientSize.Height - 1;
            using (Pen pen = new Pen(OldDarkSkin.Border))
            {
                e.Graphics.DrawLine(pen, 0, y, _header.ClientSize.Width, y);
            }
        }

        private void SelectIndexFromHeader(int index)
        {
            if (index < 0 || index >= _tabs.TabCount) return;
            _tabs.SelectedIndex = index;
        }

        private void OnTabsSelectedIndexChanged(object sender, EventArgs e)
        {
            UpdateHeaders();
            if (!_rebuilding) RaiseIfChanged();
        }

        private void RaiseIfChanged()
        {
            string now = SelectedId;
            if (now == _reportedId) return;

            _reportedId = now;
            EventHandler handler = SelectedIdChanged;
            if (handler != null) handler(this, EventArgs.Empty);
        }

        private PageEntry FindEntry(string id)
        {
            if (id == null) return null;
            foreach (PageEntry entry in _entries)
            {
                if (string.Equals(entry.Id, id, StringComparison.Ordinal)) return entry;
            }
            return null;
        }

        private PageEntry EntryForPage(TabPage page)
        {
            if (page == null) return null;
            foreach (PageEntry entry in _entries)
            {
                if (ReferenceEquals(entry.Page, page)) return entry;
            }
            return null;
        }

        // The page padding includes the bleed, so the content keeps its place inside the visible host.
        private Padding PagePadding()
        {
            int margin = Math.Max(3, Font.Height / 3);
            return new Padding(margin + FrameBleed, margin + FrameBleed + 4, margin + FrameBleed, margin + FrameBleed);
        }

        // The skin's colours when it is on (OldDarkSkin.Enabled), else the stock ones. Same rule as DataViewDialog.
        private static Color PanelColour()
        {
            return OldDarkSkin.Enabled ? OldDarkSkin.Panel : SystemColors.Control;
        }

        private static Color TextColour()
        {
            return OldDarkSkin.Enabled ? OldDarkSkin.Text : SystemColors.ControlText;
        }
    }
}
