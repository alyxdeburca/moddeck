using System;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;

namespace ArisenStudio.Controls
{
    /// <summary>
    /// A dark-scrolling responsive grid of tile groups. Each group has an optional title above a grid of <see cref="TileCard"/>s
    /// whose column count and tile widths adapt to the available width.
    /// Group ids must be unique. Tiles are found by <see cref="TileCard.Id"/>.
    /// </summary>
    internal class TilePanel : UserControl
    {
        private sealed class GroupView
        {
            public GroupView(Label header)
            {
                Header = header;
                Tiles = new List<TileCard>();
            }

            public Label Header { get; private set; }

            public List<TileCard> Tiles { get; private set; }
        }

        private readonly DarkScrollPanel _scroll = new DarkScrollPanel();
        private readonly Dictionary<string, GroupView> _groupsById = new Dictionary<string, GroupView>(StringComparer.Ordinal);
        private readonly List<GroupView> _groups = new List<GroupView>();
        private readonly List<TileCard> _tiles = new List<TileCard>();
        private Font _headerFont;
        private bool _relayouting;

        public TilePanel()
        {
            BackColor = OldDarkSkin.Panel;
            OldDarkSkin.MarkCustomColours(this);

            _scroll.Dock = DockStyle.Fill;
            _scroll.BorderStyle = BorderStyle.None;
            _scroll.BackColor = BackColor;
            _scroll.Content.BackColor = BackColor;
            OldDarkSkin.MarkCustomColours(_scroll);
            OldDarkSkin.MarkCustomColours(_scroll.Content);
            _scroll.Resize += OnScrollResize;
            Controls.Add(_scroll);

            Font = SystemFonts.MessageBoxFont;
            RebuildHeaderFont();
        }

        /// <summary>
        /// Adds an empty group. An empty or null title hides the group's heading.
        /// </summary>
        public void AddGroup(string id, string title)
        {
            if (id == null)
            {
                throw new ArgumentNullException("id");
            }
            if (_groupsById.ContainsKey(id))
            {
                throw new ArgumentException("A tile group with this id already exists: " + id, "id");
            }

            Label header = new BoldLabel();
            header.AutoSize = false;
            header.TextAlign = ContentAlignment.MiddleLeft;
            header.Margin = Padding.Empty;
            header.Font = _headerFont;
            header.Text = title ?? string.Empty;
            header.Visible = header.Text.Length > 0;
            header.BackColor = BackColor;
            header.ForeColor = OldDarkSkin.Text;
            OldDarkSkin.MarkCustomColours(header);

            GroupView group = new GroupView(header);
            _groups.Add(group);
            _groupsById.Add(id, group);
            _scroll.Content.Controls.Add(header);
            Relayout();
        }

        /// <summary>
        /// Adds a tile to a group. The tile's Id is its title when the title is not empty, otherwise "groupId:index".
        /// Throws <see cref="ArgumentException"/> if the group does not exist. Null image and null handler are allowed.
        /// </summary>
        public TileCard AddTile(string groupId, string title, string subtitle, TileSize size, Image image, EventHandler onClick)
        {
            GroupView group;
            if (groupId == null || !_groupsById.TryGetValue(groupId, out group))
            {
                throw new ArgumentException("No tile group with this id: " + groupId, "groupId");
            }

            TileCard card = new TileCard();
            card.Title = title ?? string.Empty;
            card.Subtitle = subtitle ?? string.Empty;
            card.SizeKind = size;
            card.Image = image;
            card.Id = card.Title.Length > 0 ? card.Title : groupId + ":" + group.Tiles.Count;
            if (onClick != null)
            {
                card.Click += onClick;
            }

            group.Tiles.Add(card);
            _tiles.Add(card);
            _scroll.Content.Controls.Add(card);
            Relayout();
            return card;
        }

        /// <summary>
        /// Returns the first tile whose Id matches exactly, or null if there is none.
        /// </summary>
        public TileCard Find(string tileId)
        {
            if (tileId == null)
            {
                return null;
            }
            foreach (TileCard card in _tiles)
            {
                if (string.Equals(card.Id, tileId, StringComparison.Ordinal))
                {
                    return card;
                }
            }
            return null;
        }

        protected override void OnBackColorChanged(EventArgs e)
        {
            base.OnBackColorChanged(e);
            _scroll.BackColor = BackColor;
            _scroll.Content.BackColor = BackColor;
            foreach (GroupView group in _groups)
            {
                group.Header.BackColor = BackColor;
            }
        }

        protected override void OnFontChanged(EventArgs e)
        {
            base.OnFontChanged(e);
            RebuildHeaderFont();
            Relayout();
        }

        protected override void OnLoad(EventArgs e)
        {
            base.OnLoad(e);
            Relayout();
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing && _headerFont != null)
            {
                _headerFont.Dispose();
                _headerFont = null;
            }
            base.Dispose(disposing);
        }

        private void OnScrollResize(object sender, EventArgs e)
        {
            Relayout();
        }

        /// <summary>
        /// Builds a bold heading font from the current font, moves every heading onto it and disposes the old one.
        /// </summary>
        private void RebuildHeaderFont()
        {
            Font previous = _headerFont;
            _headerFont = AppFonts.Bold(Font);
            foreach (GroupView group in _groups)
            {
                group.Header.Font = _headerFont;
            }
            if (previous != null)
            {
                previous.Dispose();
            }
        }

        private int MeasureTotalHeight(int availWidth, int gap, int unit)
        {
            int y = 0;
            for (int g = 0; g < _groups.Count; g++)
            {
                GroupView group = _groups[g];
                if (group.Header.Visible)
                {
                    int headingHeight = group.Header.GetPreferredSize(new Size(availWidth, 0)).Height;
                    y += headingHeight + gap / 2;
                }

                if (group.Tiles.Count > 0)
                {
                    int minWidth;
                    int tileHeight;
                    GetTileCellMetrics(group.Tiles[0].SizeKind, unit, out minWidth, out tileHeight);
                    int cols = Math.Max(1, (availWidth + gap) / (minWidth + gap));
                    int rows = (group.Tiles.Count + cols - 1) / cols;
                    y += rows * tileHeight + Math.Max(0, rows - 1) * gap;
                }

                if (g < _groups.Count - 1)
                {
                    y += gap;
                }
            }
            return y;
        }

        private static void GetTileCellMetrics(TileSize kind, int unit, out int minWidth, out int tileHeight)
        {
            switch (kind)
            {
                case TileSize.Wide:
                    minWidth = Math.Max(250, unit * 14);
                    tileHeight = Math.Max(92, unit * 5 + 4);
                    break;
                case TileSize.Large:
                    minWidth = Math.Max(96, unit * 6);
                    tileHeight = Math.Max(96, unit * 6);
                    break;
                default:
                    minWidth = Math.Max(230, unit * 13);
                    tileHeight = Math.Max(68, unit * 4);
                    break;
            }
        }

        /// <summary>
        /// Lays out every group in a responsive grid sized to the available card width, then updates the dark scrollbar.
        /// Re-entrant calls are ignored.
        /// </summary>
        private void Relayout()
        {
            if (_relayouting)
            {
                return;
            }
            _relayouting = true;
            try
            {
                int unit = Math.Max(8, Font.Height);
                int gap = Math.Max(8, unit / 2);
                int viewWidth = Math.Max(1, _scroll.ClientSize.Width);
                int viewHeight = Math.Max(0, _scroll.ClientSize.Height);

                int contentWidth = viewWidth;
                int totalHeight = MeasureTotalHeight(contentWidth, gap, unit);
                if (viewHeight > 0 && totalHeight > viewHeight)
                {
                    // Reserve space for DarkScrollBar plus a small right gutter so tiles never touch the thumb.
                    contentWidth = Math.Max(1, viewWidth - _scroll.BarWidth - 4);
                }

                _scroll.Content.SuspendLayout();
                int y = 0;
                for (int g = 0; g < _groups.Count; g++)
                {
                    GroupView group = _groups[g];
                    if (group.Header.Visible)
                    {
                        int headingHeight = group.Header.GetPreferredSize(new Size(contentWidth, 0)).Height;
                        group.Header.Bounds = new Rectangle(0, y, contentWidth, headingHeight);
                        y += headingHeight + gap / 2;
                    }
                    else
                    {
                        group.Header.Bounds = new Rectangle(0, y, 1, 1);
                    }

                    if (group.Tiles.Count > 0)
                    {
                        int minWidth;
                        int tileHeight;
                        GetTileCellMetrics(group.Tiles[0].SizeKind, unit, out minWidth, out tileHeight);
                        int cols = Math.Max(1, (contentWidth + gap) / (minWidth + gap));
                        int tileWidth = Math.Max(1, (contentWidth - gap * (cols - 1)) / cols);

                        for (int i = 0; i < group.Tiles.Count; i++)
                        {
                            int col = i % cols;
                            int row = i / cols;
                            int x = col * (tileWidth + gap);
                            int ty = y + row * (tileHeight + gap);
                            int w = col == cols - 1 ? Math.Max(1, contentWidth - x) : tileWidth;
                            group.Tiles[i].Bounds = new Rectangle(x, ty, w, tileHeight);
                        }

                        int rows = (group.Tiles.Count + cols - 1) / cols;
                        y += rows * tileHeight + Math.Max(0, rows - 1) * gap;
                    }

                    if (g < _groups.Count - 1)
                    {
                        y += gap;
                    }
                }
                _scroll.Content.ResumeLayout(false);
                _scroll.RefreshLayout();
            }
            finally
            {
                _relayouting = false;
            }
        }
    }
}
