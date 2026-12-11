#if SELFCHECK
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;
using ArisenStudio.Controls;

namespace ArisenStudio.Tests.SelfCheck
{
    /// <summary>
    /// Self-checks for the owner-drawn dark controls (Controls/Theme/DarkControls.cs: DarkControlPalette decisions and geometry),
    /// the native tab look and the tooltip discovery (Controls/Theme/OldDarkSkinControls.cs). Registration: add
    /// <c>DarkControlChecks.AddTo(cases);</c> to SelfCheckRunner.Run, and add <c>Tests\SelfCheck\DarkControlChecks.cs</c> to the csproj.
    /// </summary>
    internal static class DarkControlChecks
    {
        public static void AddTo(List<SelfCheckCase> cases)
        {
            cases.Add(new SelfCheckCase("DarkControl.Palette.Accent", AccentIsTheTileBlue));
            cases.Add(new SelfCheckCase("DarkControl.Palette.BoxAndMarkByEnabledState", BoxAndMarkByEnabledState));
            cases.Add(new SelfCheckCase("DarkControl.Progress.WidthIsProportionalAndClamped", ProgressWidthIsProportionalAndClamped));
            cases.Add(new SelfCheckCase("DarkControl.Geometry.BoxIsCentredAtTheLeft", BoxIsCentredAtTheLeft));
            cases.Add(new SelfCheckCase("DarkControl.Check.DefaultsAreDark", CheckDefaultsAreDark));
            cases.Add(new SelfCheckCase("DarkControl.Tabs.ThemeSetsOwnerDrawAndRevertRestores", TabsThemeAndRevert));
            cases.Add(new SelfCheckCase("DarkControl.ToolTips.FieldsAreThemedAndReverted", ToolTipFieldsThemedAndReverted));
        }

        private static void AccentIsTheTileBlue()
        {
            SelfCheckAssert.Equal(OldDarkSkin.Accent.ToArgb(), DarkControlPalette.Accent.ToArgb(), "accent is Signal Vermilion (#ff5a26)");
        }

        private static void BoxAndMarkByEnabledState()
        {
            SelfCheckAssert.Equal(OldDarkSkin.Input.ToArgb(), DarkControlPalette.BoxBack(true).ToArgb(), "enabled box back");
            SelfCheckAssert.Equal(OldDarkSkin.Panel.ToArgb(), DarkControlPalette.BoxBack(false).ToArgb(), "disabled box back");
            SelfCheckAssert.Equal(DarkControlPalette.Accent.ToArgb(), DarkControlPalette.Mark(true).ToArgb(), "enabled mark is the accent");
            SelfCheckAssert.Equal(OldDarkSkin.Disabled.ToArgb(), DarkControlPalette.Mark(false).ToArgb(), "disabled mark is the disabled colour");
            SelfCheckAssert.Equal(OldDarkSkin.Text.ToArgb(), DarkControlPalette.Caption(true).ToArgb(), "enabled caption");
        }

        private static void ProgressWidthIsProportionalAndClamped()
        {
            SelfCheckAssert.Equal(50, DarkControlPalette.ProgressWidth(100, 0, 100, 50), "half way is half the width");
            SelfCheckAssert.Equal(100, DarkControlPalette.ProgressWidth(100, 0, 100, 150), "above the maximum is the full width");
            SelfCheckAssert.Equal(0, DarkControlPalette.ProgressWidth(100, 0, 100, -5), "below the minimum is empty");
            SelfCheckAssert.Equal(50, DarkControlPalette.ProgressWidth(100, 0, 200, 100), "the range is minimum to maximum");
            SelfCheckAssert.Equal(0, DarkControlPalette.ProgressWidth(100, 10, 10, 5), "an empty range fills nothing");
            SelfCheckAssert.Equal(0, DarkControlPalette.ProgressWidth(0, 0, 100, 50), "a zero track fills nothing");
        }

        private static void BoxIsCentredAtTheLeft()
        {
            Rectangle box = DarkControlPalette.BoxRectangle(33);
            SelfCheckAssert.Equal(DarkControlPalette.BoxSize, box.Width, "box width");
            SelfCheckAssert.Equal(DarkControlPalette.BoxSize, box.Height, "box height");
            SelfCheckAssert.Equal(2, box.X, "box left edge");
            SelfCheckAssert.Equal((33 - DarkControlPalette.BoxSize) / 2, box.Y, "box vertically centred");
        }

        private static void CheckDefaultsAreDark()
        {
            using (DarkCheckBox check = new DarkCheckBox())
            using (DarkRadioButton radio = new DarkRadioButton())
            {
                SelfCheckAssert.True(!check.Checked, "a new dark check box is unchecked");
                SelfCheckAssert.Equal(OldDarkSkin.Window.ToArgb(), check.BackColor.ToArgb(), "dark check box back");
                SelfCheckAssert.Equal(OldDarkSkin.Text.ToArgb(), radio.ForeColor.ToArgb(), "dark radio text");
            }
        }

        private static void TabsThemeAndRevert()
        {
            using (TabControl tabs = new TabControl())
            {
                // The stock mode is recorded before the skin changes anything, so Apply comes first (as in the real flow).
                OldDarkSkin.Apply(tabs);
                SelfCheckAssert.Equal(TabDrawMode.OwnerDrawFixed, tabs.DrawMode, "a themed tab control is owner-drawn");

                OldDarkSkin.Enabled = false;
                try
                {
                    OldDarkSkin.Revert(tabs);
                }
                finally
                {
                    OldDarkSkin.Enabled = true;
                }

                SelfCheckAssert.Equal(TabDrawMode.Normal, tabs.DrawMode, "revert puts the stock tab drawing back");
            }
        }

        private static void ToolTipFieldsThemedAndReverted()
        {
            TipOwner owner = new TipOwner();
            SelfCheckAssert.Equal(1, OldDarkSkinControls.ThemeToolTipsOn(owner), "one ToolTip field is themed");
            SelfCheckAssert.True(owner.Tip.OwnerDraw, "the field's tooltip is owner-drawn");

            SelfCheckAssert.Equal(1, OldDarkSkinControls.RevertToolTipsOn(owner), "the same tooltip is found for the revert");
            SelfCheckAssert.True(!owner.Tip.OwnerDraw, "the revert switches owner-draw off");
            owner.Tip.Dispose();
        }

        private sealed class TipOwner
        {
            public readonly ToolTip Tip = new ToolTip();
        }
    }
}
#endif
