using System;
using System.Collections.Generic;
using System.Data;
using System.Drawing;
using System.Windows.Forms;

using ArisenStudio.Controls;

namespace ArisenStudio.Forms.Pages
{
    /// <summary>
    /// Wrapper over the stock DataGridView for the list pages (design slice S3, the old GridControl + GridView).
    /// Read-only, one full row selected at a time, no row header. Bind a DataTable with <see cref="DataSource"/>;
    /// hide or size columns by name with <see cref="HideColumn"/> and <see cref="SetColumnWidth"/> (they are
    /// remembered across rebinds). Clicking a header sorts.
    /// Selection is read with <see cref="GetSelectedValue"/>, not by row index, because the user can sort.
    /// </summary>
    internal sealed class ListGrid : UserControl
    {
        // D-199: below this grid width the pinned column widths are dropped for fluid sizing.
        private const int NarrowGridWidth = 820;

        private readonly DataGridView grid = new DataGridView();
        private readonly HashSet<string> hiddenColumns = new HashSet<string>();
        private readonly Dictionary<string, int> columnWidths = new Dictionary<string, int>();
        private readonly Dictionary<string, string> imageColumns = new Dictionary<string, string>();
        private DataTable table;
        private Point dragStart = Point.Empty;
        private bool dragArmed;

        /// <summary>The selected row changed, or the rows were replaced (the selection may now be empty).</summary>
        public event EventHandler SelectionChanged;

        /// <summary>A row was double-clicked (ledger MW1-133, MW1-161, MW2-010).</summary>
        public event EventHandler RowActivated;

        /// <summary>
        /// A row was single-clicked (the old GridView RowClick, ledger MW2-130). Raised only when <see cref="RaiseRowClicked"/> is true,
        /// after the click has selected the row. A click on a column header or on empty space does not raise it. Double-click is unchanged.
        /// </summary>
        public event EventHandler RowClicked;

        /// <summary>A column was resized, moved or scrolled, so the columns' rectangles changed (see <see cref="GetColumnRectangle"/>).</summary>
        public event EventHandler ColumnGeometryChanged;

        // Windows list colours (fixed; see the constructor).
        private static readonly Color ListBack = OldDarkSkin.Window;
        // The four colours below are the skin's own (OldDarkSkin), because the skin sets selection, text, grid lines and an
        // unset header colour on every grid it themes; a separate constant here made the two fight (Balthus, late 2026-11-28).
        // Header: the window colour from the Windows captures (OldDarkSkin.HeaderBack, README-Balthus-header-and-scrollbars.md).
        private static readonly Color ListHeader = OldDarkSkin.HeaderBack;
        private static readonly Color ListText = OldDarkSkin.Text;
        private static readonly Color ListSelected = OldDarkSkin.Selection;
        private static readonly Color RowLine = OldDarkSkin.GridLine;

        /// <summary>Whether <see cref="RowClicked"/> is raised. Off by default; only the owner of a grid that needs it turns it on.</summary>
        public bool RaiseRowClicked { get; set; }

        /// <summary>
        /// Whether the column header row is shown. The library list pages hide it (the old game-mods grid has ShowColumnHeaders
        /// false, MainWindow.Designer.cs:1377) and show their captions above the filters instead (VISUAL-ASSIGNMENTS L2).
        /// </summary>
        public bool ShowColumnHeaders
        {
            get { return grid.ColumnHeadersVisible; }
            set { grid.ColumnHeadersVisible = value; }
        }

        /// <summary>The user pulled a row out of the grid with the left button. The owner starts DoDragDrop.</summary>
        public event EventHandler ItemDragged;

        /// <summary>Something is dragged over the grid. Only raised when <see cref="AllowDropOnGrid"/> is true.</summary>
        public event DragEventHandler GridDragOver;

        /// <summary>Something was dropped on the grid. Only raised when <see cref="AllowDropOnGrid"/> is true.</summary>
        public event DragEventHandler GridDragDrop;

        public ListGrid()
        {
            grid.Dock = DockStyle.Fill;
            // L6: no 1 px outline around the grid (the stock DataGridView border is a light 3D line on Mono).
            grid.BorderStyle = BorderStyle.None;
            grid.ReadOnly = true;
            grid.AllowUserToAddRows = false;
            grid.AllowUserToDeleteRows = false;
            grid.AllowUserToResizeRows = false;
            grid.MultiSelect = false;
            grid.RowHeadersVisible = false;
            // Row-header area and top-left corner (CI run 13: a white hatched block at the grid's top-left, over the first header
            // cell). Even when hidden, the corner and row-header cells keep their default white style on the stock control; give
            // them the list colours so nothing shows white. CI run 14 confirms the effect.
            grid.RowHeadersDefaultCellStyle.BackColor = ListBack;
            grid.RowHeadersDefaultCellStyle.SelectionBackColor = ListBack;
            grid.TopLeftHeaderCell.Style.BackColor = ListHeader;
            grid.TopLeftHeaderCell.Style.ForeColor = ListText;
            grid.SelectionMode = DataGridViewSelectionMode.FullRowSelect;
            grid.AutoGenerateColumns = true;
            grid.AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill;
            grid.BackgroundColor = ListBack;
            // The Windows list look (windows-readme-game-mods.png): dark rows, bold white column headers, no grid lines
            // except a faint line between rows, a grey selected row. Fixed colours, because the stock DataGridView does not
            // follow the dark skin by itself (the skin owner may replace these constants).
            grid.EnableHeadersVisualStyles = false;
            grid.ColumnHeadersBorderStyle = DataGridViewHeaderBorderStyle.None;
            grid.ColumnHeadersHeightSizeMode = DataGridViewColumnHeadersHeightSizeMode.DisableResizing;
            // Old designer metrics (goal grant 11, board 2026-11-28): grid row height 33 px (MainWindow.Designer.cs:1382). The header
            // height is not in the designer. windows-readme-game-mods.png measures the header band at 34 px at the file's scale
            // (x0.942 of the 1654 px window), about 36 px at native size, so the header is 36 px (round 13, screenshot is the guide).
            grid.ColumnHeadersHeight = 36;
            grid.RowTemplate.Height = OldDarkSkin.GridRowHeight;
            grid.CellBorderStyle = DarkGridRules.CellBorder;
            grid.GridColor = RowLine;
            grid.ColumnHeadersDefaultCellStyle.BackColor = ListHeader;
            grid.ColumnHeadersDefaultCellStyle.ForeColor = OldDarkSkin.TextMuted;
            grid.ColumnHeadersDefaultCellStyle.Font = ListHeaderFont();
            grid.ColumnHeadersDefaultCellStyle.Alignment = DataGridViewContentAlignment.MiddleLeft;
            grid.ColumnHeadersDefaultCellStyle.Padding = new Padding(DarkGridRules.CellInset, 0, 8, 0);
            grid.DefaultCellStyle.BackColor = ListBack;
            grid.DefaultCellStyle.ForeColor = ListText;
            grid.DefaultCellStyle.SelectionBackColor = ListSelected;
            grid.DefaultCellStyle.SelectionForeColor = ListText;
            grid.DefaultCellStyle.Padding = new Padding(DarkGridRules.CellInset, 0, 8, 0);
            grid.AlternatingRowsDefaultCellStyle.BackColor = ListBack;
            grid.ColumnWidthChanged += Grid_ColumnGeometryChanged;
            grid.Scroll += Grid_Scroll;

            grid.SelectionChanged += Grid_SelectionChanged;
            grid.SizeChanged += Grid_SizeChanged;
            grid.CellDoubleClick += Grid_CellDoubleClick;
            grid.CellClick += Grid_CellClick;
            grid.MouseDown += Grid_MouseDown;
            grid.MouseMove += Grid_MouseMove;
            grid.MouseUp += Grid_MouseUp;
            grid.DragOver += Grid_DragOver;
            grid.DragDrop += Grid_DragDrop;

            // CI run 18: the grid's own scroll bars are hidden but still painted at 0,0 (80x16 and 16x80) in the screen copy. Park every
            // hidden scroll bar off-screen on creation and whenever the grid lays out, changes visibility or scrolls. A shown bar is
            // left where the grid laid it out.
            grid.HandleCreated += delegate { ParkHiddenScrollBars(); };
            grid.Layout += delegate { ParkHiddenScrollBars(); };
            grid.VisibleChanged += delegate { ParkHiddenScrollBars(); };
            grid.Scroll += delegate { ParkHiddenScrollBars(); };
            ParkHiddenScrollBars();

            Controls.Add(grid);
        }

        private void ParkHiddenScrollBars()
        {
            foreach (Control child in grid.Controls)
            {
                ScrollBar bar = child as ScrollBar;
                if (bar != null && !bar.Visible && (bar.Left != -2000 || bar.Top != -2000))
                {
                    bar.SetBounds(-2000, -2000, 1, 1);
                }
            }
        }

        /// <summary>The bound table. Setting it rebinds, re-applies hidden columns and widths, and raises SelectionChanged.</summary>
        public DataTable DataSource
        {
            get { return table; }
            set
            {
                table = value;
                grid.DataSource = value;
                ConvertImageColumns();
                ApplyColumnOptions();
                OnSelectionChanged();
            }
        }

        public bool AllowDropOnGrid
        {
            get { return grid.AllowDrop; }
            set { grid.AllowDrop = value; }
        }

        /// <summary>Hides a column by its table column name. The data stays in the table (ledger "hides ModId").</summary>
        public void HideColumn(string name)
        {
            hiddenColumns.Add(name);
            ApplyColumnOptions();
        }

        // The header font is made once per font family and reused (a new Font on every bind was never disposed).
        private static Font _listHeaderFont;

        private static Font ListHeaderFont()
        {
            if (_listHeaderFont == null)
            {
                _listHeaderFont = AppFonts.Bold(new Font(SystemFonts.MessageBoxFont.FontFamily, 9.25F));
            }

            return _listHeaderFont;
        }

        /// <summary>Fixes a column to a width in pixels; the other columns share the rest.</summary>
        public void SetColumnWidth(string name, int width)
        {
            columnWidths[name] = width;
            ApplyColumnOptions();
        }

        /// <summary>
        /// Shows a DataTable column of Image values as picture cells (an image column), with the given header text.
        /// The DataGridView would otherwise print the type name. Remembered across rebinds, like the hidden columns.
        /// </summary>
        public void SetImageColumn(string name, string headerText)
        {
            imageColumns[name] = headerText ?? string.Empty;
            ConvertImageColumns();
            ApplyColumnOptions();
        }

        /// <summary>Replaces each registered text column with a picture column that keeps the same data binding, position and header.</summary>
        private void ConvertImageColumns()
        {
            foreach (KeyValuePair<string, string> entry in imageColumns)
            {
                DataGridViewColumn existing = null;
                foreach (DataGridViewColumn column in grid.Columns)
                {
                    if (column.DataPropertyName == entry.Key || column.Name == entry.Key)
                    {
                        existing = column;
                        break;
                    }
                }
                if (existing == null || existing is DataGridViewImageColumn)
                {
                    continue;
                }

                int index = existing.Index;
                DataGridViewImageColumn picture = new DataGridViewImageColumn();
                picture.Name = entry.Key;
                picture.DataPropertyName = entry.Key;
                picture.HeaderText = entry.Value;
                picture.ReadOnly = true;
                picture.ImageLayout = DataGridViewImageCellLayout.Zoom;
                picture.SortMode = DataGridViewColumnSortMode.NotSortable;
                grid.Columns.Remove(existing);
                grid.Columns.Insert(index, picture);
            }
        }

        /// <summary>Removes every fixed width, so a page that rebuilds its columns (for example on a platform change) pins only its own.</summary>
        public void ClearColumnWidths()
        {
            columnWidths.Clear();
            ApplyColumnOptions();
        }

        public int RowCount
        {
            get { return grid.Rows.Count; }
        }

        public bool HasSelection
        {
            get { return grid.SelectedRows.Count > 0; }
        }

        /// <summary>The cell text of the selected row in the named column, or null when no row is selected.</summary>
        public string GetSelectedValue(string columnName)
        {
            if (grid.SelectedRows.Count == 0 || table == null || !table.Columns.Contains(columnName))
            {
                return null;
            }
            DataRowView view = grid.SelectedRows[0].DataBoundItem as DataRowView;
            if (view == null)
            {
                return null;
            }
            object value = view.Row[columnName];
            return value == null || value == DBNull.Value ? null : Convert.ToString(value);
        }

        /// <summary>Selects the first row, or clears the selection when the grid is empty.</summary>
        public void SelectFirstRow()
        {
            if (grid.Rows.Count == 0)
            {
                return;
            }
            grid.ClearSelection();
            grid.Rows[0].Selected = true;
            grid.CurrentCell = grid.Rows[0].Cells[FirstVisibleColumnIndex()];
        }

        private int FirstVisibleColumnIndex()
        {
            foreach (DataGridViewColumn column in grid.Columns)
            {
                if (column.Visible)
                {
                    return column.Index;
                }
            }
            return 0;
        }

        private void ApplyColumnOptions()
        {
            foreach (DataGridViewColumn column in grid.Columns)
            {
                column.Visible = !hiddenColumns.Contains(column.DataPropertyName) && !hiddenColumns.Contains(column.Name);
            }

            // D-199: when the grid is too narrow for the pinned column widths, the pinned columns share the width
            // in proportion to their pinned widths (fluid sizing) instead of forcing a horizontal scroll.
            bool narrow = grid.ClientSize.Width < NarrowGridWidth || PinnedWidthSum() > grid.ClientSize.Width;

            foreach (DataGridViewColumn column in grid.Columns)
            {
                int width;
                if (!TryPinnedWidth(column, out width))
                {
                    continue;
                }

                if (narrow)
                {
                    column.AutoSizeMode = DataGridViewAutoSizeColumnMode.Fill;
                    column.FillWeight = width;
                }
                else
                {
                    column.AutoSizeMode = DataGridViewAutoSizeColumnMode.None;
                    column.Width = width;
                }
            }

            if (!narrow)
            {
                FillRemainingWidth();
            }
        }

        // Wide grid: the columns without a pinned width (Name) share the width that the pinned columns leave, so the row reaches the
        // right edge as in the Windows list (windows-readme-game-mods.png). A stale Fill width is replaced here (CI run 40: the
        // filter row ended 158 px short of the grid's right edge). The grid's size handler runs this again on every resize.
        private void FillRemainingWidth()
        {
            int used = 0;
            List<DataGridViewColumn> open = new List<DataGridViewColumn>();
            foreach (DataGridViewColumn column in grid.Columns)
            {
                if (!column.Visible)
                {
                    continue;
                }
                int width;
                if (TryPinnedWidth(column, out width))
                {
                    used += width;
                }
                else
                {
                    open.Add(column);
                }
            }
            if (open.Count == 0)
            {
                return;
            }

            bool scrolls = grid.RowCount * grid.RowTemplate.Height > grid.ClientSize.Height - grid.ColumnHeadersHeight;
            int available = grid.ClientSize.Width - used - (scrolls ? SystemInformation.VerticalScrollBarWidth : 0);
            int share = Math.Max(40, available / open.Count);
            foreach (DataGridViewColumn column in open)
            {
                column.AutoSizeMode = DataGridViewAutoSizeColumnMode.None;
                column.Width = share;
            }
        }

        private bool TryPinnedWidth(DataGridViewColumn column, out int width)
        {
            return columnWidths.TryGetValue(column.DataPropertyName, out width) || columnWidths.TryGetValue(column.Name, out width);
        }

        private int PinnedWidthSum()
        {
            int total = 0;
            foreach (DataGridViewColumn column in grid.Columns)
            {
                int width;
                if (column.Visible && TryPinnedWidth(column, out width))
                {
                    total += width;
                }
            }
            return total;
        }

        private void Grid_SizeChanged(object sender, EventArgs e)
        {
            ApplyColumnOptions();
            RaiseColumnGeometryChanged();
        }

        private void Grid_ColumnGeometryChanged(object sender, DataGridViewColumnEventArgs e)
        {
            RaiseColumnGeometryChanged();
        }

        private void Grid_Scroll(object sender, ScrollEventArgs e)
        {
            RaiseColumnGeometryChanged();
        }

        private void RaiseColumnGeometryChanged()
        {
            EventHandler handler = ColumnGeometryChanged;
            if (handler != null)
            {
                handler(this, EventArgs.Empty);
            }
        }

        /// <summary>
        /// The rectangle of a visible column in this control's client coordinates (the column header and its cells), or
        /// Rectangle.Empty when there is no such visible column. The library filter row uses it to sit above its column.
        /// </summary>
        public Rectangle GetColumnRectangle(string name)
        {
            if (string.IsNullOrEmpty(name))
            {
                return Rectangle.Empty;
            }
            foreach (DataGridViewColumn column in grid.Columns)
            {
                if (column.Visible && (column.DataPropertyName == name || column.Name == name))
                {
                    return grid.GetColumnDisplayRectangle(column.Index, false);
                }
            }
            return Rectangle.Empty;
        }

        private void OnSelectionChanged()
        {
            EventHandler handler = SelectionChanged;
            if (handler != null)
            {
                handler(this, EventArgs.Empty);
            }
        }

        private void Grid_SelectionChanged(object sender, EventArgs e)
        {
            OnSelectionChanged();
        }

        private void Grid_CellDoubleClick(object sender, DataGridViewCellEventArgs e)
        {
            if (e.RowIndex < 0)
            {
                return;
            }
            EventHandler handler = RowActivated;
            if (handler != null)
            {
                handler(this, EventArgs.Empty);
            }
        }

        private void Grid_CellClick(object sender, DataGridViewCellEventArgs e)
        {
            if (!RaiseRowClicked || e.RowIndex < 0)
            {
                return;
            }
            EventHandler handler = RowClicked;
            if (handler != null)
            {
                handler(this, EventArgs.Empty);
            }
        }

        // Drag start (ledger MW1-162, MW1-163, MW2-011): remember a plain left press on a row, and begin the drag
        // once the pointer leaves the system drag rectangle.
        private void Grid_MouseDown(object sender, MouseEventArgs e)
        {
            dragArmed = false;
            if (e.Button != MouseButtons.Left || Control.ModifierKeys != Keys.None)
            {
                return;
            }
            DataGridView.HitTestInfo hit = grid.HitTest(e.X, e.Y);
            if (hit.Type == DataGridViewHitTestType.Cell && hit.RowIndex >= 0)
            {
                dragStart = e.Location;
                dragArmed = true;
            }
        }

        private void Grid_MouseUp(object sender, MouseEventArgs e)
        {
            dragArmed = false;
        }

        private void Grid_MouseMove(object sender, MouseEventArgs e)
        {
            if (!dragArmed || (e.Button & MouseButtons.Left) == 0)
            {
                return;
            }
            Size drag = SystemInformation.DragSize;
            Rectangle zone = new Rectangle(dragStart.X - drag.Width / 2, dragStart.Y - drag.Height / 2, drag.Width, drag.Height);
            if (zone.Contains(e.Location))
            {
                return;
            }
            dragArmed = false;
            EventHandler handler = ItemDragged;
            if (handler != null)
            {
                handler(this, EventArgs.Empty);
            }
        }

        /// <summary>Starts a drag with the given data. Called by the owner from its ItemDragged handler.</summary>
        public void BeginDrag(object data)
        {
            grid.DoDragDrop(data, DragDropEffects.Copy);
        }

        private void Grid_DragOver(object sender, DragEventArgs e)
        {
            DragEventHandler handler = GridDragOver;
            if (handler != null)
            {
                handler(this, e);
            }
        }

        private void Grid_DragDrop(object sender, DragEventArgs e)
        {
            DragEventHandler handler = GridDragDrop;
            if (handler != null)
            {
                handler(this, e);
            }
        }
    }
}
