#if SELFCHECK
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;
using ArisenStudio.Controls;

namespace ArisenStudio.Tests.SelfCheck
{
    /// <summary>
    /// Self-checks for the colour decisions of Controls/Theme/OldDarkSkinControls.cs and the control paths of OldDarkSkin that
    /// they feed (menu renderer, disabled text, tooltips). Registration: add <c>OldDarkSkinControlChecks.AddTo(cases);</c> to
    /// SelfCheckRunner.Run, and add <c>Tests\SelfCheck\OldDarkSkinControlChecks.cs</c> to the csproj (coordinator, REQUESTS.md).
    /// </summary>
    internal static class OldDarkSkinControlChecks
    {
        public static void AddTo(List<SelfCheckCase> cases)
        {
            cases.Add(new SelfCheckCase("OldDarkSkinControls.Colours.CloseHoverIsRed", CloseHoverIsRed));
            cases.Add(new SelfCheckCase("OldDarkSkinControls.Colours.TextByEnabledState", TextByEnabledState));
            cases.Add(new SelfCheckCase("OldDarkSkinControls.Colours.ToolTipAndMenu", ToolTipAndMenu));
            cases.Add(new SelfCheckCase("OldDarkSkinControls.Menu.TableUsesSkinColours", MenuTableUsesSkinColours));
            cases.Add(new SelfCheckCase("OldDarkSkinControls.Menu.RendererIsSharedAndApplied", RendererIsSharedAndApplied));
            cases.Add(new SelfCheckCase("OldDarkSkinControls.Text.DisabledTextBoxIsDisabledColour", DisabledTextBoxIsDisabledColour));
            cases.Add(new SelfCheckCase("OldDarkSkinControls.Text.DisabledStaysAfterSecondApply", DisabledStaysAfterSecondApply));
            cases.Add(new SelfCheckCase("OldDarkSkinControls.Menu.RevertRestoresRenderer", RevertRestoresRenderer));
            cases.Add(new SelfCheckCase("OldDarkSkinControls.ToolTip.NullNeverThrows", ToolTipNullNeverThrows));
        }

        private static void CloseHoverIsRed()
        {
            SelfCheckAssert.Equal(Color.FromArgb(229, 72, 42).ToArgb(), OldDarkSkinControls.CloseHover.ToArgb(), "close-mark hover is ModDeck vermilion-red");
        }

        private static void TextByEnabledState()
        {
            SelfCheckAssert.Equal(OldDarkSkin.Text.ToArgb(), OldDarkSkinControls.TextForeColour(true).ToArgb(), "enabled text");
            SelfCheckAssert.Equal(OldDarkSkin.Disabled.ToArgb(), OldDarkSkinControls.TextForeColour(false).ToArgb(), "disabled text");
        }

        private static void ToolTipAndMenu()
        {
            SelfCheckAssert.Equal(OldDarkSkin.Panel.ToArgb(), OldDarkSkinControls.ToolTipBack().ToArgb(), "tooltip back");
            SelfCheckAssert.Equal(OldDarkSkin.Text.ToArgb(), OldDarkSkinControls.ToolTipFore().ToArgb(), "tooltip text");
            SelfCheckAssert.Equal(OldDarkSkin.Hover.ToArgb(), OldDarkSkinControls.MenuHover().ToArgb(), "menu hover");
        }

        private static void MenuTableUsesSkinColours()
        {
            OldDarkSkinControls.DarkMenuColors table = new OldDarkSkinControls.DarkMenuColors();
            SelfCheckAssert.Equal(OldDarkSkin.Hover.ToArgb(), table.MenuItemSelected.ToArgb(), "menu item selected");
            SelfCheckAssert.Equal(OldDarkSkin.Panel.ToArgb(), table.ToolStripDropDownBackground.ToArgb(), "drop-down background");
            SelfCheckAssert.Equal(OldDarkSkin.Border.ToArgb(), table.MenuBorder.ToArgb(), "menu border");
        }

        private static void RendererIsSharedAndApplied()
        {
            ToolStripRenderer first = OldDarkSkinControls.DarkRenderer();
            SelfCheckAssert.NotNull(first, "the dark renderer exists");
            SelfCheckAssert.True(ReferenceEquals(first, OldDarkSkinControls.DarkRenderer()), "the renderer is created once");

            using (MenuStrip menu = new MenuStrip())
            {
                OldDarkSkin.Apply(menu);
                SelfCheckAssert.True(ReferenceEquals(first, menu.Renderer), "a themed menu strip uses the dark renderer");
            }
        }

        private static void DisabledTextBoxIsDisabledColour()
        {
            using (TextBox box = new TextBox())
            {
                box.Enabled = false;
                OldDarkSkin.Apply(box);
                SelfCheckAssert.Equal(OldDarkSkin.Disabled.ToArgb(), box.ForeColor.ToArgb(), "a disabled text box uses the disabled colour");
            }

            using (TextBox box = new TextBox())
            {
                OldDarkSkin.Apply(box);
                SelfCheckAssert.Equal(OldDarkSkin.Text.ToArgb(), box.ForeColor.ToArgb(), "an enabled text box uses the text colour");
            }
        }

        private static void DisabledStaysAfterSecondApply()
        {
            using (TextBox box = new TextBox())
            {
                box.Enabled = false;
                OldDarkSkin.Apply(box);
                OldDarkSkin.Apply(box);
                SelfCheckAssert.Equal(OldDarkSkin.Disabled.ToArgb(), box.ForeColor.ToArgb(), "the disabled colour is not taken for a custom colour on the second apply");
            }
        }

        private static void RevertRestoresRenderer()
        {
            using (ToolStrip strip = new ToolStrip())
            {
                ToolStripRenderer stock = strip.Renderer;
                OldDarkSkin.Apply(strip);
                SelfCheckAssert.True(ReferenceEquals(OldDarkSkinControls.DarkRenderer(), strip.Renderer), "themed strip has the dark renderer");

                OldDarkSkin.Enabled = false;
                try
                {
                    OldDarkSkin.Revert(strip);
                }
                finally
                {
                    OldDarkSkin.Enabled = true;
                }

                SelfCheckAssert.True(ReferenceEquals(stock, strip.Renderer), "revert puts the stock renderer back");
            }
        }

        private static void ToolTipNullNeverThrows()
        {
            OldDarkSkinControls.ThemeToolTip(null);
            using (ToolTip tip = new ToolTip())
            {
                OldDarkSkinControls.ThemeToolTip(tip);
                SelfCheckAssert.True(tip.OwnerDraw, "a themed tooltip is owner-drawn");
            }

            SelfCheckAssert.True(true, "null tooltip is accepted");
        }
    }
}
#endif
