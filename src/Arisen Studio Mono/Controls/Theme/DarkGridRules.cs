using System;
using System.Drawing;
using System.Windows.Forms;

namespace ArisenStudio.Controls
{
    /// <summary>
    /// The DataGridView look of the Windows grids (the game-mods grid, MainWindow.Designer.cs:1351-1381): every row the same colour
    /// (no stripes), no horizontal or vertical lines, a 4 px text inset in the cells and the header, and no focus rectangle.
    /// The decisions are pure (DarkGridRules.RowBack, CellBorder, CellPadding, WithoutFocus), so Tests/SelfCheck/GridSkinChecks.cs
    /// checks them without a window. OldDarkSkin applies them and reverts them.
    /// </summary>
    public static class DarkGridRules
    {
        /// <summary>The text inset of cells and column headers, in pixels.</summary>
        public const int CellInset = 10;

        /// <summary>The border style of the cells: subtle 1 px horizontal hairlines between rows.</summary>
        public const DataGridViewCellBorderStyle CellBorder = DataGridViewCellBorderStyle.SingleHorizontal;

        /// <summary>The row background. The same for every row: the Windows grid paints all rows the old Row colour (32,32,32).</summary>
        public static Color RowBack(bool alternate)
        {
            return OldDarkSkin.Window;
        }

        /// <summary>The padding of a cell or a header: the inset on the left only.</summary>
        public static Padding CellPadding()
        {
            return new Padding(CellInset, 0, 0, 0);
        }

        /// <summary>The paint parts without the focus rectangle. A cell is painted without the focus cue.</summary>
        public static DataGridViewPaintParts WithoutFocus(DataGridViewPaintParts parts)
        {
            return parts & ~DataGridViewPaintParts.Focus;
        }

        // The colours a skin gives the picture columns, kept per grid so the ColumnAdded handler can use them.
        private sealed class ImageColours
        {
            public Color Text;
            public Color Selection;
            public Color Header;
        }

        private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<DataGridView, ImageColours> ColoursOf =
            new System.Runtime.CompilerServices.ConditionalWeakTable<DataGridView, ImageColours>();

        /// <summary>
        /// Gives a picture column the skin's row and header colours. On Mono a DataGridViewImageColumn kept the stock white
        /// (CI run 8: the Icon column of the list pages). Only colours are set; widths and data bindings are untouched. Never throws.
        /// </summary>
        public static void StyleColumn(DataGridViewColumn column, Color text, Color selection, Color header)
        {
            if (!(column is DataGridViewImageColumn))
            {
                return;
            }

            column.DefaultCellStyle.BackColor = RowBack(false);
            column.DefaultCellStyle.ForeColor = text;
            column.DefaultCellStyle.SelectionBackColor = selection;
            column.HeaderCell.Style.BackColor = header;
            column.HeaderCell.Style.ForeColor = text;
        }

        /// <summary>Hooks the cell painting that leaves the focus rectangle out, and styles picture columns added later. Safe to call twice.</summary>
        public static void Hook(DataGridView grid, Color text, Color selection, Color header)
        {
            if (grid == null) return;
            grid.CellPainting -= OnCellPainting;
            grid.CellPainting += OnCellPainting;
            ColoursOf.Remove(grid);
            ColoursOf.Add(grid, new ImageColours { Text = text, Selection = selection, Header = header });
            grid.ColumnAdded -= OnColumnAdded;
            grid.ColumnAdded += OnColumnAdded;
        }

        /// <summary>Removes the hooks added by <see cref="Hook" />.</summary>
        public static void Unhook(DataGridView grid)
        {
            if (grid == null) return;
            grid.CellPainting -= OnCellPainting;
            grid.ColumnAdded -= OnColumnAdded;
            ColoursOf.Remove(grid);
        }

        private static void OnColumnAdded(object sender, DataGridViewColumnEventArgs e)
        {
            try
            {
                DataGridView grid = sender as DataGridView;
                ImageColours colours;
                if (grid != null && e.Column != null && ColoursOf.TryGetValue(grid, out colours))
                {
                    StyleColumn(e.Column, colours.Text, colours.Selection, colours.Header);
                }
            }
            catch (Exception)
            {
                // A column that cannot be styled keeps the stock colours; it must not break the grid.
            }
        }

        private static void OnCellPainting(object sender, DataGridViewCellPaintingEventArgs e)
        {
            // Header cells (RowIndex -1) and row headers keep the stock paint. Only data cells lose the focus cue.
            if (e.RowIndex < 0 || e.ColumnIndex < 0)
            {
                return;
            }

            bool selected = (e.State & DataGridViewElementStates.Selected) != 0;
            if (!selected && OldDarkSkin.Enabled && e.FormattedValue is string text && text.Length > 0)
            {
                if (string.Equals(text, "Installed", StringComparison.OrdinalIgnoreCase))
                {
                    e.CellStyle.ForeColor = OldDarkSkin.StatusSuccess;
                }
                else if (string.Equals(text, "Downloaded", StringComparison.OrdinalIgnoreCase))
                {
                    e.CellStyle.ForeColor = OldDarkSkin.StatusWarning;
                }
                else if (string.Equals(text, "Not Installed", StringComparison.OrdinalIgnoreCase))
                {
                    e.CellStyle.ForeColor = OldDarkSkin.TextMuted;
                }
            }

            e.Paint(e.ClipBounds, WithoutFocus(e.PaintParts));

            // Paint a crisp 3 px Signal Vermilion left indicator bar on the first visible cell of the selected row.
            if (selected && OldDarkSkin.Enabled)
            {
                DataGridView grid = sender as DataGridView;
                if (grid != null && IsFirstVisibleColumn(grid, e.ColumnIndex))
                {
                    using (SolidBrush bar = new SolidBrush(OldDarkSkin.Accent))
                    {
                        e.Graphics.FillRectangle(bar, e.CellBounds.X, e.CellBounds.Y + 4, 3, Math.Max(1, e.CellBounds.Height - 9));
                    }
                }
            }

            e.Handled = true;
        }

        private static bool IsFirstVisibleColumn(DataGridView grid, int columnIndex)
        {
            foreach (DataGridViewColumn col in grid.Columns)
            {
                if (col.Visible)
                {
                    return col.Index == columnIndex;
                }
            }
            return false;
        }
    }
}
