using System;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;
using ArisenStudio.Controls;

namespace ArisenStudio.Shell
{
    /// <summary>
    /// Raised when a page leaf is selected, by a click or by SelectLeaf. Carries the leaf key (a ShellPageKeys value).
    /// </summary>
    internal sealed class NavLeafEventArgs : EventArgs
    {
        public NavLeafEventArgs(string leafKey)
        {
            LeafKey = leafKey;
        }

        public string LeafKey { get; private set; }
    }

    /// <summary>
    /// Left navigation: two groups and the page leaves, in a stock TreeView with owner-drawn rows. This is the design's fallback for the old
    /// accordion (MW1-081 to MW1-094). Leaves show a 16 px icon from NavIcons where one exists (Wave B N2).
    /// Groups can be selected but raise nothing; leaves raise LeafSelected. The tree is rebuilt from the entry list on every change.
    /// SetLeafVisible is the platform-visibility hook (MW1-021). SetLeafCaption and SetGroupCaption are the language hook (MW2-029).
    /// UI thread only.
    /// </summary>
    internal sealed class NavListPanel : Panel
    {
        private sealed class NavEntry
        {
            public bool IsGroup;
            public string Key;
            public string Caption;
            public string Group;
            public bool Visible;
        }

        private readonly List<NavEntry> _entries = new List<NavEntry>();
        private readonly Dictionary<string, TreeNode> _groupNodes = new Dictionary<string, TreeNode>();
        private readonly Dictionary<string, TreeNode> _leafNodes = new Dictionary<string, TreeNode>();
        private readonly TreeView _tree;
        private bool _suppress;
        private readonly Font _groupFont;
        private readonly Font _activeFont;
        private TreeNode _hoveredNode;

        // ModDeck sidebar geometry: crisp 16 px icon slot, generous inset pill, 3 px Signal Vermilion active rail.
        private const int NavIconLeft = 18;
        private const int NavIconSize = 16;
        private const int NavTextLeft = 42;
        private const int NavRowInset = 8;
        private const int NavSelectedRadius = 6;
        private static readonly Color NavSelectedFill = OldDarkSkin.SurfaceRaised;
        private static readonly Color NavHoverFill = Color.FromArgb(24, 26, 30);

        public NavListPanel()
        {
            BackColor = OldDarkSkin.Chrome;
            Padding = new Padding(0, 8, 1, 8);
            OldDarkSkin.MarkCustomColours(this);

            _tree = new TreeView
            {
                Dock = DockStyle.Fill,
                HideSelection = false,
                FullRowSelect = true,
                ShowLines = false,
                ShowRootLines = false,
                ShowPlusMinus = false,
                BorderStyle = BorderStyle.None,
                Font = SystemFonts.MessageBoxFont,
                ItemHeight = Math.Max(34, SystemFonts.MessageBoxFont.Height + 16),
                Indent = 14,
                BackColor = OldDarkSkin.Chrome,
                DrawMode = TreeViewDrawMode.OwnerDrawText
            };
            OldDarkSkin.MarkCustomColours(_tree);
            _groupFont = AppFonts.Bold(new Font(AppFonts.Family, 8F, FontStyle.Regular, GraphicsUnit.Point));
            _activeFont = AppFonts.Bold(_tree.Font);
            _tree.BeforeSelect += TreeBeforeSelect;
            _tree.NodeMouseClick += TreeNodeMouseClick;
            _tree.AfterSelect += TreeAfterSelect;
            _tree.DrawNode += TreeDrawNode;
            _tree.MouseMove += TreeMouseMove;
            _tree.MouseLeave += TreeMouseLeave;
            Controls.Add(_tree);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            if (e == null || e.Graphics == null || !OldDarkSkin.Enabled)
            {
                return;
            }
            using (Pen pen = new Pen(OldDarkSkin.Border))
            {
                int x = ClientSize.Width - 1;
                e.Graphics.DrawLine(pen, x, 0, x, ClientSize.Height);
            }
        }

        private void TreeMouseMove(object sender, MouseEventArgs e)
        {
            TreeNode hit = _tree.GetNodeAt(e.Location);
            if (hit != null && !(hit.Tag is string))
            {
                hit = null;
            }
            if (!ReferenceEquals(hit, _hoveredNode))
            {
                _hoveredNode = hit;
                _tree.Invalidate();
            }
        }

        private void TreeMouseLeave(object sender, EventArgs e)
        {
            if (_hoveredNode != null)
            {
                _hoveredNode = null;
                _tree.Invalidate();
            }
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                _groupFont.Dispose();
                _activeFont.Dispose();
            }
            base.Dispose(disposing);
        }

        public event EventHandler<NavLeafEventArgs> LeafSelected;

        public void AddGroup(string groupKey, string caption)
        {
            if (groupKey == null)
            {
                throw new ArgumentNullException("groupKey");
            }
            if (FindEntry(groupKey, true) != null)
            {
                throw new ArgumentException("Group already added: " + groupKey, "groupKey");
            }

            _entries.Add(new NavEntry { IsGroup = true, Key = groupKey, Caption = caption == null ? string.Empty : caption, Visible = true });
            Rebuild();
        }

        /// <summary>
        /// Adds a leaf under a group. A null groupKey puts the leaf at the top level (the Dashboard leaf).
        /// </summary>
        public void AddLeaf(string groupKey, string leafKey, string caption)
        {
            if (leafKey == null)
            {
                throw new ArgumentNullException("leafKey");
            }
            if (groupKey != null && FindEntry(groupKey, true) == null)
            {
                throw new ArgumentException("Group not added yet: " + groupKey, "groupKey");
            }
            if (FindEntry(leafKey, false) != null)
            {
                throw new ArgumentException("Leaf already added: " + leafKey, "leafKey");
            }

            _entries.Add(new NavEntry { IsGroup = false, Key = leafKey, Caption = caption == null ? string.Empty : caption, Group = groupKey, Visible = true });
            Rebuild();
        }

        /// <summary>
        /// True if the leaf was added, even when it is hidden.
        /// </summary>
        public bool HasLeaf(string leafKey)
        {
            return FindEntry(leafKey, false) != null;
        }

        /// <summary>
        /// True if the leaf was added and its Visible flag is set (SetLeafVisible). False for an unknown or hidden leaf.
        /// </summary>
        public bool IsLeafVisible(string leafKey)
        {
            NavEntry entry = FindEntry(leafKey, false);
            return entry != null && entry.Visible;
        }

        /// <summary>
        /// Selects a visible leaf and raises LeafSelected once. Returns false for a null, unknown or hidden leaf.
        /// </summary>
        public bool SelectLeaf(string leafKey)
        {
            TreeNode node;
            if (leafKey == null)
            {
                return false;
            }
            if (!_leafNodes.TryGetValue(leafKey, out node))
            {
                return false;
            }

            _suppress = true;
            try
            {
                _tree.SelectedNode = node;
            }
            finally
            {
                _suppress = false;
            }
            RaiseLeafSelected(leafKey);
            return true;
        }

        /// <summary>
        /// Clears the nav selection without raising LeafSelected (used when a page with no nav leaf is shown, such as About).
        /// </summary>
        public void ClearLeafSelection()
        {
            _suppress = true;
            try
            {
                _tree.SelectedNode = null;
            }
            finally
            {
                _suppress = false;
            }
        }

        public bool SetLeafCaption(string leafKey, string caption)
        {
            NavEntry entry = FindEntry(leafKey, false);
            if (entry == null)
            {
                return false;
            }
            entry.Caption = caption == null ? string.Empty : caption;
            Rebuild();
            return true;
        }

        public bool SetGroupCaption(string groupKey, string caption)
        {
            NavEntry entry = FindEntry(groupKey, true);
            if (entry == null)
            {
                return false;
            }
            entry.Caption = caption == null ? string.Empty : caption;
            Rebuild();
            return true;
        }

        public bool SetLeafVisible(string leafKey, bool visible)
        {
            NavEntry entry = FindEntry(leafKey, false);
            if (entry == null)
            {
                return false;
            }
            entry.Visible = visible;
            Rebuild();
            return true;
        }

        private NavEntry FindEntry(string key, bool isGroup)
        {
            if (key == null)
            {
                return null;
            }
            foreach (NavEntry entry in _entries)
            {
                if (entry.IsGroup == isGroup && entry.Key == key)
                {
                    return entry;
                }
            }
            return null;
        }

        private void Rebuild()
        {
            string selectedKey = null;
            TreeNode current = _tree.SelectedNode;
            if (current != null)
            {
                selectedKey = current.Tag as string;
            }

            _suppress = true;
            try
            {
                _tree.Nodes.Clear();
                _groupNodes.Clear();
                _leafNodes.Clear();

                // One pass in add order, so a top-level leaf (Dashboard) stays above the groups.
                foreach (NavEntry entry in _entries)
                {
                    if (entry.IsGroup)
                    {
                        TreeNode groupNode = new TreeNode(entry.Caption) { NodeFont = _groupFont };
                        _groupNodes[entry.Key] = groupNode;
                        _tree.Nodes.Add(groupNode);
                    }
                    else if (entry.Visible)
                    {
                        TreeNode leafNode = new TreeNode(entry.Caption);
                        leafNode.Tag = entry.Key;
                        _leafNodes[entry.Key] = leafNode;
                        if (entry.Group == null)
                        {
                            _tree.Nodes.Add(leafNode);
                        }
                        else
                        {
                            _groupNodes[entry.Group].Nodes.Add(leafNode);
                        }
                    }
                }

                _tree.ExpandAll();

                TreeNode toSelect;
                if (selectedKey != null)
                {
                    if (_leafNodes.TryGetValue(selectedKey, out toSelect))
                    {
                        _tree.SelectedNode = toSelect;
                    }
                }
            }
            finally
            {
                _suppress = false;
            }
        }

        // Group headers are not selectable: a leaf has a page key in Tag, a group has none.
        private void TreeBeforeSelect(object sender, TreeViewCancelEventArgs e)
        {
            if (e.Node != null && e.Node.Tag == null)
            {
                e.Cancel = true;
            }
        }

        // A click on a group header toggles it, as the old accordion header did.
        private void TreeNodeMouseClick(object sender, TreeNodeMouseClickEventArgs e)
        {
            if (e.Node != null && e.Node.Tag == null)
            {
                e.Node.Toggle();
            }
        }

        private void TreeAfterSelect(object sender, TreeViewEventArgs e)
        {
            if (_suppress || e.Node == null)
            {
                return;
            }
            string key = e.Node.Tag as string;
            if (key != null)
            {
                RaiseLeafSelected(key);
            }
        }

        private void TreeDrawNode(object sender, DrawTreeNodeEventArgs e)
        {
            bool skin = ArisenStudio.Controls.OldDarkSkin.Enabled;
            bool selected = (e.State & TreeNodeStates.Selected) != 0;
            bool leaf = e.Node.Tag is string;
            bool hovered = leaf && ReferenceEquals(e.Node, _hoveredNode);
            Color back = skin ? OldDarkSkin.Chrome : _tree.BackColor;
            Color fore = selected
                ? (skin ? OldDarkSkin.Text : SystemColors.HighlightText)
                : (!leaf
                    ? (skin ? OldDarkSkin.TextSubtle : _tree.ForeColor)
                    : (hovered ? OldDarkSkin.Text : (skin ? Color.FromArgb(198, 198, 193) : _tree.ForeColor)));

            int width = _tree.ClientSize.Width;
            Rectangle row = new Rectangle(0, e.Bounds.Top, width, e.Bounds.Height);
            using (SolidBrush brush = new SolidBrush(back))
            {
                e.Graphics.FillRectangle(brush, row);
            }

            if (leaf && (selected || hovered))
            {
                if (skin)
                {
                    Rectangle pill = new Rectangle(NavRowInset, e.Bounds.Top + 2, Math.Max(0, width - 2 * NavRowInset), Math.Max(0, e.Bounds.Height - 4));
                    SkinShapes.Fill(e.Graphics, pill, NavSelectedRadius, selected ? NavSelectedFill : NavHoverFill);
                    if (selected)
                    {
                        SkinShapes.Outline(e.Graphics, pill, NavSelectedRadius, OldDarkSkin.Border);
                        Rectangle bar = new Rectangle(NavRowInset, e.Bounds.Top + 7, 3, Math.Max(4, e.Bounds.Height - 14));
                        SkinShapes.Fill(e.Graphics, bar, 1, OldDarkSkin.Accent);
                    }
                }
                else if (selected)
                {
                    using (SolidBrush brush = new SolidBrush(SystemColors.Highlight))
                    {
                        e.Graphics.FillRectangle(brush, row);
                    }
                }
            }

            int textLeft = 14;
            string displayText = e.Node.Text ?? string.Empty;
            if (leaf)
            {
                string key = e.Node.Tag as string;
                Image icon = selected && skin ? (NavIcons.LoadAccent(key) ?? NavIcons.Load(key)) : NavIcons.Load(key);
                if (icon != null)
                {
                    e.Graphics.DrawImage(icon, new Rectangle(NavIconLeft, e.Bounds.Top + (e.Bounds.Height - NavIconSize) / 2, NavIconSize, NavIconSize));
                }
                textLeft = NavTextLeft;
            }
            else
            {
                displayText = displayText.ToUpperInvariant();
            }

            Font font = !leaf ? _groupFont : (selected ? _activeFont : _tree.Font);
            int topOffset = !leaf ? 4 : 0;
            Rectangle textRect = new Rectangle(textLeft, e.Bounds.Top + topOffset, Math.Max(0, width - textLeft - 10), Math.Max(1, e.Bounds.Height - topOffset));
            TextFormatFlags format = TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis;
            TextRenderer.DrawText(e.Graphics, displayText, font, textRect, fore, format);

            if ((!leaf || selected) && AppFonts.FakeBoldNeeded)
            {
                Rectangle shifted = new Rectangle(textRect.X + 1, textRect.Y, textRect.Width, textRect.Height);
                TextRenderer.DrawText(e.Graphics, displayText, font, shifted, fore, format);
            }
        }

        // Old NavigationMenu custom draw (MainWindow.cs:10612-10644): a separator line under the Dashboard and Settings items.
        // The line is placed from the item's text bounds (approximate row edge), so it is checked on the builder.
        private void TreePaintSeparators(object sender, PaintEventArgs e)
        {
            foreach (string key in new[] { ShellPageKeys.Dashboard, ShellPageKeys.Settings })
            {
                TreeNode node;
                if (!_leafNodes.TryGetValue(key, out node) || !node.IsVisible)
                {
                    continue;
                }
                int y = node.Bounds.Bottom + 4;
                using (Pen pen = new Pen(SystemColors.ControlDark))
                {
                    e.Graphics.DrawLine(pen, 0, y, _tree.ClientSize.Width, y);
                }
            }
        }

        private void RaiseLeafSelected(string leafKey)
        {
            EventHandler<NavLeafEventArgs> handler = LeafSelected;
            if (handler != null)
            {
                handler(this, new NavLeafEventArgs(leafKey));
            }
        }
    }
}
