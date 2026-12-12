#if SELFCHECK
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;
using ArisenStudio.Controls;

namespace ArisenStudio.Tests.SelfCheck
{
    /// <summary>
    /// Pure checks for the CI run 8 screen fixes (Balthus): the dark check and radio row paints the parent's colour, a picture column
    /// takes the skin's colours, and the native scrollbar counter has its capture-log line. No window is created.
    /// Registration: <c>ScreenFixChecks.AddTo(cases);</c> in SelfCheckRunner.Run, and <c>Tests\SelfCheck\ScreenFixChecks.cs</c> in the csproj.
    /// </summary>
    internal static class ScreenFixChecks
    {
        public static void AddTo(List<SelfCheckCase> cases)
        {
            cases.Add(new SelfCheckCase("ScreenFix.PaintBack.ParentColourWins", PaintBackParentWins));
            cases.Add(new SelfCheckCase("ScreenFix.PaintBack.EmptyAndTransparentFallBack", PaintBackFallsBack));
            cases.Add(new SelfCheckCase("ScreenFix.ImageColumn.TakesTheSkinColours", ImageColumnTakesSkinColours));
            cases.Add(new SelfCheckCase("ScreenFix.ImageColumn.TextColumnUntouched", TextColumnUntouched));
            cases.Add(new SelfCheckCase("ScreenFix.NativeBars.DescribeLine", NativeBarsDescribeLine));
        }

        private static void PaintBackParentWins()
        {
            // The settings group is the skin's Panel (44); a dark checkbox row must paint 44, not the control's Window (32).
            SelfCheckAssert.Equal(OldDarkSkin.Panel.ToArgb(), DarkControlPalette.PaintBack(OldDarkSkin.Panel, OldDarkSkin.Window).ToArgb(), "a check in a Panel-coloured group paints the Panel colour");
        }

        private static void PaintBackFallsBack()
        {
            SelfCheckAssert.Equal(OldDarkSkin.Window.ToArgb(), DarkControlPalette.PaintBack(Color.Empty, OldDarkSkin.Window).ToArgb(), "no parent falls back to the control colour");
            SelfCheckAssert.Equal(OldDarkSkin.Window.ToArgb(), DarkControlPalette.PaintBack(Color.Transparent, OldDarkSkin.Window).ToArgb(), "a transparent parent falls back");
            SelfCheckAssert.Equal(OldDarkSkin.Window.ToArgb(), DarkControlPalette.PaintBack(Color.FromArgb(128, 44, 44, 44), OldDarkSkin.Window).ToArgb(), "a half-transparent parent falls back");
        }

        private static void ImageColumnTakesSkinColours()
        {
            using (DataGridViewImageColumn picture = new DataGridViewImageColumn())
            {
                DarkGridRules.StyleColumn(picture, OldDarkSkin.Text, OldDarkSkin.Selection, OldDarkSkin.HeaderBack);
                SelfCheckAssert.Equal(OldDarkSkin.Window.ToArgb(), picture.DefaultCellStyle.BackColor.ToArgb(), "picture cells use the row colour");
                SelfCheckAssert.Equal(OldDarkSkin.Text.ToArgb(), picture.DefaultCellStyle.ForeColor.ToArgb(), "picture cell text colour");
                SelfCheckAssert.Equal(OldDarkSkin.HeaderBack.ToArgb(), picture.HeaderCell.Style.BackColor.ToArgb(), "picture header uses the header colour");
            }
        }

        private static void TextColumnUntouched()
        {
            using (DataGridViewTextBoxColumn text = new DataGridViewTextBoxColumn())
            {
                DarkGridRules.StyleColumn(text, OldDarkSkin.Text, OldDarkSkin.Selection, OldDarkSkin.HeaderBack);
                SelfCheckAssert.True(text.DefaultCellStyle.BackColor.IsEmpty, "a text column is not restyled by the picture rule");
            }
        }

        private static void NativeBarsDescribeLine()
        {
            string line = NativeScrollBarSkin.Describe();
            SelfCheckAssert.True(line.StartsWith("NativeScrollBarSkin: controls ", System.StringComparison.Ordinal), "the capture line starts with the class name");
            SelfCheckAssert.True(line.Contains("bars found"), "the capture line names the bars found count");
        }
    }
}
#endif
