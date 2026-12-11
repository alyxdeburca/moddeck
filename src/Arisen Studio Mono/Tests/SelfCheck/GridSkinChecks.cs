#if SELFCHECK
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;
using ArisenStudio.Controls;

namespace ArisenStudio.Tests.SelfCheck
{
    /// <summary>
    /// Self-checks for the DataGridView skin (Controls/Theme/DarkGridRules.cs and the grid part of OldDarkSkin): rows, lines,
    /// inset, focus cue, the old designer colours, and the revert. Registration: add <c>GridSkinChecks.AddTo(cases);</c> to
    /// SelfCheckRunner.Run, and add <c>Tests\SelfCheck\GridSkinChecks.cs</c> to the csproj.
    /// </summary>
    internal static class GridSkinChecks
    {
        public static void AddTo(List<SelfCheckCase> cases)
        {
            cases.Add(new SelfCheckCase("GridSkin.Rows.AllRowsOneColour", AllRowsOneColour));
            cases.Add(new SelfCheckCase("GridSkin.Rows.ColoursMatchOldDesigner", ColoursMatchOldDesigner));
            cases.Add(new SelfCheckCase("GridSkin.Lines.NoCellLines", NoCellLines));
            cases.Add(new SelfCheckCase("GridSkin.Header.BandIsTheWindowColour", HeaderBandIsTheWindowColour));
            cases.Add(new SelfCheckCase("GridSkin.Inset.LeftInsetOnly", LeftInsetOnly));
            cases.Add(new SelfCheckCase("GridSkin.Focus.FocusCueLeavesThePaintParts", FocusCueLeavesThePaintParts));
            cases.Add(new SelfCheckCase("GridSkin.Revert.LinesAndInsetRestored", LinesAndInsetRestored));
        }

        private static void AllRowsOneColour()
        {
            SelfCheckAssert.Equal(DarkGridRules.RowBack(false).ToArgb(), DarkGridRules.RowBack(true).ToArgb(), "alternate rows match the plain rows (no stripes)");
            SelfCheckAssert.Equal(OldDarkSkin.Window.ToArgb(), DarkGridRules.RowBack(false).ToArgb(), "the row colour is ModDeck carbon ground (#0c0d0f)");
        }

        private static void ColoursMatchOldDesigner()
        {
            SelfCheckAssert.Equal(Color.FromArgb(34, 37, 43).ToArgb(), OldDarkSkin.Selection.ToArgb(), "selected row (#22252b)");
            SelfCheckAssert.Equal(Color.FromArgb(12, 13, 15).ToArgb(), OldDarkSkin.Window.ToArgb(), "row colour (#0c0d0f)");
        }

        private static void NoCellLines()
        {
            SelfCheckAssert.Equal(DataGridViewCellBorderStyle.SingleHorizontal, DarkGridRules.CellBorder, "ModDeck grids draw subtle horizontal hairlines between rows");
        }

        private static void HeaderBandIsTheWindowColour()
        {
            SelfCheckAssert.Equal(Color.FromArgb(20, 21, 24).ToArgb(), OldDarkSkin.HeaderBack.ToArgb(), "header band is ModDeck chrome (#141518)");
        }

        private static void LeftInsetOnly()
        {
            Padding inset = DarkGridRules.CellPadding();
            SelfCheckAssert.Equal(DarkGridRules.CellInset, inset.Left, "the cell text starts CellInset px in");
            SelfCheckAssert.Equal(0, inset.Top, "no top inset");
            SelfCheckAssert.Equal(0, inset.Right, "no right inset");
            SelfCheckAssert.Equal(0, inset.Bottom, "no bottom inset");
        }

        private static void FocusCueLeavesThePaintParts()
        {
            DataGridViewPaintParts withoutFocus = DarkGridRules.WithoutFocus(DataGridViewPaintParts.All);
            SelfCheckAssert.True((withoutFocus & DataGridViewPaintParts.Focus) == 0, "the focus cue is removed");
            SelfCheckAssert.True((withoutFocus & DataGridViewPaintParts.Background) != 0, "the background is still painted");
            SelfCheckAssert.True((withoutFocus & DataGridViewPaintParts.ContentForeground) != 0, "the cell text is still painted");
            SelfCheckAssert.Equal(DataGridViewPaintParts.None, DarkGridRules.WithoutFocus(DataGridViewPaintParts.None), "nothing in, nothing out");
        }

        private static void LinesAndInsetRestored()
        {
            using (DataGridView grid = new DataGridView())
            {
                DataGridViewCellBorderStyle stockBorder = grid.CellBorderStyle;
                Padding stockPadding = grid.DefaultCellStyle.Padding;

                OldDarkSkin.Apply(grid);
                SelfCheckAssert.Equal(DarkGridRules.CellBorder, grid.CellBorderStyle, "a themed grid uses DarkGridRules.CellBorder");
                SelfCheckAssert.Equal(DarkGridRules.CellInset, grid.DefaultCellStyle.Padding.Left, "a themed grid has the CellInset padding");

                OldDarkSkin.Enabled = false;
                try
                {
                    OldDarkSkin.Revert(grid);
                }
                finally
                {
                    OldDarkSkin.Enabled = true;
                }

                SelfCheckAssert.Equal(stockBorder, grid.CellBorderStyle, "revert restores the stock lines");
                SelfCheckAssert.Equal(stockPadding, grid.DefaultCellStyle.Padding, "revert restores the stock padding");
            }
        }
    }
}
#endif
