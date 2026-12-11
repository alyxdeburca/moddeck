#if SELFCHECK
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;
using ArisenStudio.Controls;

namespace ArisenStudio.Tests.SelfCheck
{
    /// <summary>
    /// Self-checks for Controls/Theme/OldDarkSkin.cs: the cited palette values, the Enabled default, theming of a synthetic
    /// control tree, idempotence, the custom-colour skip, controls added later, the Enabled switch, Revert and null input.
    /// Registration: add <c>OldDarkSkinChecks.AddTo(cases);</c> to SelfCheckRunner.Run, and add
    /// <c>Tests\SelfCheck\OldDarkSkinChecks.cs</c> and <c>Controls\Theme\OldDarkSkin.cs</c> to the csproj (coordinator, REQUESTS.md).
    /// No window is shown: every form is created, checked and disposed in a using block.
    /// </summary>
    internal static class OldDarkSkinChecks
    {
        public static void AddTo(List<SelfCheckCase> cases)
        {
            cases.Add(new SelfCheckCase("OldDarkSkin.Palette.CitedValues", PaletteCitedValues));
            cases.Add(new SelfCheckCase("OldDarkSkin.Enabled.DefaultsOn", EnabledDefaultsOn));
            cases.Add(new SelfCheckCase("OldDarkSkin.Apply.ThemesSyntheticTree", ApplyThemesSyntheticTree));
            cases.Add(new SelfCheckCase("OldDarkSkin.Apply.IsIdempotent", ApplyIsIdempotent));
            cases.Add(new SelfCheckCase("OldDarkSkin.Apply.SkipsCustomMarkedButThemesChildren", SkipsCustomMarkedButThemesChildren));
            cases.Add(new SelfCheckCase("OldDarkSkin.Apply.SkipsUnmarkedCustomColour", SkipsUnmarkedCustomColour));
            cases.Add(new SelfCheckCase("OldDarkSkin.Apply.ThemesControlsAddedLater", ThemesControlsAddedLater));
            cases.Add(new SelfCheckCase("OldDarkSkin.Apply.DisabledChangesNothing", DisabledChangesNothing));
            cases.Add(new SelfCheckCase("OldDarkSkin.Revert.RestoresStockColours", RevertRestoresStockColours));
            cases.Add(new SelfCheckCase("OldDarkSkin.Apply.NullNeverThrows", NullNeverThrows));
            cases.Add(new SelfCheckCase("OldDarkSkin.Apply.FormWithoutIconGetsAppIcon", FormWithoutIconGetsAppIcon));
            cases.Add(new SelfCheckCase("OldDarkSkin.Apply.InheritedColourIsNotCustom", InheritedColourIsNotCustom));
            cases.Add(new SelfCheckCase("OldDarkSkin.Layout.RaisesSmallFontOnly", LayoutRaisesSmallFontOnly));
            cases.Add(new SelfCheckCase("OldDarkSkin.Layout.ListsAndTreesGetRowHeight", ListsAndTreesGetRowHeight));
            cases.Add(new SelfCheckCase("OldDarkSkin.Layout.RevertRestoresFontBorderAndImageList", RevertRestoresLayout));
            cases.Add(new SelfCheckCase("OldDarkSkin.Layout.TreeItemHeightRule", TreeItemHeightRule));
        }

        // Pure: an unset tree (any height at or below 16, as Mono may report) is raised; a page's own height is kept.
        private static void TreeItemHeightRule()
        {
            SelfCheckAssert.True(OldDarkSkin.ShouldRaiseTreeItemHeight(16, 33, 15), "the WinForms default 16 is raised to the row height");
            SelfCheckAssert.True(OldDarkSkin.ShouldRaiseTreeItemHeight(-1, 33, 15), "an unset tree (-1) is raised to the row height");
            SelfCheckAssert.True(!OldDarkSkin.ShouldRaiseTreeItemHeight(30, 33, 15), "a page height of 30 (NavListPanel font + 12) is kept");
            SelfCheckAssert.True(!OldDarkSkin.ShouldRaiseTreeItemHeight(40, 33, 15), "a page height above the row height is kept");
            SelfCheckAssert.True(!OldDarkSkin.ShouldRaiseTreeItemHeight(16, 10, 15), "no raise when the row height is not larger than the default");
            SelfCheckAssert.True(OldDarkSkin.ShouldRaiseTreeItemHeight(18, 33, 15), "a font-derived height (18 for a 15 px font, as Mono reports) is raised");
        }

        private static void LayoutRaisesSmallFontOnly()
        {
            using (Button small = new Button())
            using (Label large = new Label())
            {
                small.Font = new Font(FontFamily.GenericSansSerif, 7F);
                large.Font = new Font(FontFamily.GenericSansSerif, 14.5F);

                OldDarkSkin.Apply(small);
                OldDarkSkin.Apply(large);

                SelfCheckAssert.True(small.Font.Size >= OldDarkSkin.MinimumFontSize - 0.01F, "a 7 pt font is raised to the minimum size");
                SelfCheckAssert.True(Math.Abs(large.Font.Size - 14.5F) < 0.01F, "a 14.5 pt font is left as it is");
            }
        }

        private static void ListsAndTreesGetRowHeight()
        {
            using (TreeView tree = new TreeView())
            using (ListView list = new ListView())
            {
                OldDarkSkin.Apply(tree);
                OldDarkSkin.Apply(list);

                SelfCheckAssert.True(tree.ItemHeight >= tree.Font.Height + OldDarkSkin.RowPadding,
                    "tree rows are taller than the font plus the row padding (ItemHeight=" + tree.ItemHeight + ", Font.Height=" + tree.Font.Height
                    + ", RowPadding=" + OldDarkSkin.RowPadding + ", Font=" + tree.Font.Name + " " + tree.Font.SizeInPoints + "pt)");
                SelfCheckAssert.NotNull(list.SmallImageList, "a list gets the row spacer image list");
                SelfCheckAssert.True(list.SmallImageList.ImageSize.Height >= list.Font.Height + OldDarkSkin.RowPadding, "list rows are as tall as the spacer");
                SelfCheckAssert.Equal(BorderStyle.FixedSingle, list.BorderStyle, "a list has a single border");
            }
        }

        private static void RevertRestoresLayout()
        {
            using (ListView list = new ListView())
            {
                list.Font = new Font(FontFamily.GenericSansSerif, 7F);
                list.BorderStyle = BorderStyle.Fixed3D;

                OldDarkSkin.Apply(list);
                SelfCheckAssert.Equal(BorderStyle.FixedSingle, list.BorderStyle, "themed list border");

                OldDarkSkin.Enabled = false;
                try
                {
                    OldDarkSkin.Revert(list);
                }
                finally
                {
                    OldDarkSkin.Enabled = true;
                }

                SelfCheckAssert.Equal(BorderStyle.Fixed3D, list.BorderStyle, "border restored");
                SelfCheckAssert.True(Math.Abs(list.Font.Size - 7F) < 0.01F, "font size restored");
                SelfCheckAssert.True(list.SmallImageList == null, "row spacer removed");
            }
        }

        private static void InheritedColourIsNotCustom()
        {
            // The panel keeps its own red (marked custom). The button keeps its stock Control colour (a Button does not inherit its
            // parent's colour), so it is stock, not custom: the skin must still theme it to the palette colour.
            using (Form form = new Form())
            using (System.Windows.Forms.Panel panel = new System.Windows.Forms.Panel())
            using (Button button = new Button())
            {
                panel.BackColor = Color.Red;
                OldDarkSkin.MarkCustomColours(panel);
                panel.Controls.Add(button);
                form.Controls.Add(panel);

                OldDarkSkin.Apply(form);

                SelfCheckAssert.Equal(Color.Red.ToArgb(), panel.BackColor.ToArgb(), "the marked panel keeps its red");
                SelfCheckAssert.Equal(OldDarkSkin.SurfaceRaised.ToArgb(), button.BackColor.ToArgb(), "a child that only inherits a custom colour is themed");
            }
        }

        private static void FormWithoutIconGetsAppIcon()
        {
            if (ArisenStudio.Forms.Pages.AppIcons.Load() == null)
            {
                SelfCheckAssert.Skip("arisenstudio.ico is not in this build (needs builder)");
                return;
            }

            using (Form form = new Form())
            {
                OldDarkSkin.Apply(form);
                SelfCheckAssert.NotNull(form.Icon, "a themed form without an icon gets the application icon");
            }
        }

        private static void PaletteCitedValues()
        {
            SelfCheckAssert.Equal(Color.FromArgb(12, 13, 15).ToArgb(), OldDarkSkin.Window.ToArgb(), "Window (#0c0d0f ModDeck carbon ground)");
            SelfCheckAssert.Equal(Color.FromArgb(20, 21, 24).ToArgb(), OldDarkSkin.Panel.ToArgb(), "Panel (#141518 ModDeck anodized surface)");
            SelfCheckAssert.Equal(Color.FromArgb(28, 30, 34).ToArgb(), OldDarkSkin.Input.ToArgb(), "Input (#1c1e22 ModDeck raised control surface)");
            SelfCheckAssert.Equal(Color.FromArgb(34, 37, 43).ToArgb(), OldDarkSkin.Selection.ToArgb(), "Selection (#22252b ModDeck selected row)");
            SelfCheckAssert.Equal(Color.FromArgb(38, 41, 48).ToArgb(), OldDarkSkin.Hover.ToArgb(), "Hover (#262930 ModDeck hover state)");
            SelfCheckAssert.Equal(Color.FromArgb(243, 242, 238).ToArgb(), OldDarkSkin.Text.ToArgb(), "Text (#f3f2ee ModDeck warm off-white ink)");
            SelfCheckAssert.Equal(Color.FromArgb(17, 18, 21).ToArgb(), OldDarkSkin.DocumentBack.ToArgb(), "DocumentBack (#111215 ModDeck recessed document surface)");
            SelfCheckAssert.Equal(Color.FromArgb(255, 90, 38).ToArgb(), OldDarkSkin.Accent.ToArgb(), "Accent (#ff5a26 ModDeck Signal Vermilion)");
        }

        private static void EnabledDefaultsOn()
        {
            SelfCheckAssert.True(OldDarkSkin.Enabled, "OldDarkSkin.Enabled defaults to true (owner decision)");
        }

        private static void ApplyThemesSyntheticTree()
        {
            using (Form form = new Form())
            using (System.Windows.Forms.Panel panel = new System.Windows.Forms.Panel())
            using (Button button = new Button())
            using (TextBox box = new TextBox())
            using (Label label = new Label())
            using (DataGridView grid = new DataGridView())
            {
                panel.Controls.Add(button);
                panel.Controls.Add(box);
                panel.Controls.Add(label);
                panel.Controls.Add(grid);
                form.Controls.Add(panel);

                OldDarkSkin.Apply(form);

                SelfCheckAssert.Equal(OldDarkSkin.Window.ToArgb(), form.BackColor.ToArgb(), "form background");
                SelfCheckAssert.Equal(OldDarkSkin.Text.ToArgb(), form.ForeColor.ToArgb(), "form text");
                SelfCheckAssert.Equal(OldDarkSkin.Panel.ToArgb(), panel.BackColor.ToArgb(), "panel background");
                SelfCheckAssert.Equal(FlatStyle.Flat, button.FlatStyle, "button flat style");
                SelfCheckAssert.Equal(OldDarkSkin.SurfaceRaised.ToArgb(), button.BackColor.ToArgb(), "button background");
                SelfCheckAssert.Equal(OldDarkSkin.Input.ToArgb(), box.BackColor.ToArgb(), "text box background");
                SelfCheckAssert.Equal(OldDarkSkin.Text.ToArgb(), box.ForeColor.ToArgb(), "text box text");
                SelfCheckAssert.Equal(Color.Transparent.ToArgb(), label.BackColor.ToArgb(), "label background");
                SelfCheckAssert.Equal(OldDarkSkin.Window.ToArgb(), grid.DefaultCellStyle.BackColor.ToArgb(), "grid cell background (one row colour, DarkGridRules)");
                SelfCheckAssert.Equal(OldDarkSkin.Selection.ToArgb(), grid.DefaultCellStyle.SelectionBackColor.ToArgb(), "grid selection background");
            }
        }

        private static void ApplyIsIdempotent()
        {
            using (Form form = new Form())
            using (Button button = new Button())
            {
                form.Controls.Add(button);

                OldDarkSkin.Apply(form);
                int firstBack = button.BackColor.ToArgb();
                int firstFore = button.ForeColor.ToArgb();

                OldDarkSkin.Apply(form);
                OldDarkSkin.Apply(form);

                SelfCheckAssert.Equal(firstBack, button.BackColor.ToArgb(), "button background stays the same");
                SelfCheckAssert.Equal(firstFore, button.ForeColor.ToArgb(), "button text stays the same");
                SelfCheckAssert.Equal(OldDarkSkin.SurfaceRaised.ToArgb(), button.BackColor.ToArgb(), "button background is the palette");
            }
        }

        private static void SkipsCustomMarkedButThemesChildren()
        {
            using (Form form = new Form())
            using (System.Windows.Forms.Panel panel = new System.Windows.Forms.Panel())
            using (Label label = new Label())
            {
                panel.BackColor = Color.Red;
                OldDarkSkin.MarkCustomColours(panel);
                panel.Controls.Add(label);
                form.Controls.Add(panel);

                OldDarkSkin.Apply(form);

                SelfCheckAssert.Equal(Color.Red.ToArgb(), panel.BackColor.ToArgb(), "a marked custom colour is kept");
                SelfCheckAssert.Equal(OldDarkSkin.Text.ToArgb(), label.ForeColor.ToArgb(), "children of a marked control are still themed");
            }
        }

        private static void SkipsUnmarkedCustomColour()
        {
            using (Form form = new Form())
            using (System.Windows.Forms.Panel panel = new System.Windows.Forms.Panel())
            {
                panel.BackColor = Color.Red;
                form.Controls.Add(panel);

                OldDarkSkin.Apply(form);

                SelfCheckAssert.Equal(Color.Red.ToArgb(), panel.BackColor.ToArgb(), "an unmarked non-stock colour is treated as custom");
            }
        }

        private static void ThemesControlsAddedLater()
        {
            using (Form form = new Form())
            using (System.Windows.Forms.Panel host = new System.Windows.Forms.Panel())
            {
                form.Controls.Add(host);
                OldDarkSkin.Apply(form);

                TextBox late = new TextBox();
                try
                {
                    host.Controls.Add(late);
                    SelfCheckAssert.Equal(OldDarkSkin.Input.ToArgb(), late.BackColor.ToArgb(), "a text box added after Apply is themed");
                }
                finally
                {
                    late.Dispose();
                }
            }
        }

        private static void DisabledChangesNothing()
        {
            bool before = OldDarkSkin.Enabled;
            try
            {
                using (Form form = new Form())
                {
                    Color stock = form.BackColor;
                    OldDarkSkin.Enabled = false;

                    OldDarkSkin.Apply(form);

                    SelfCheckAssert.Equal(stock.ToArgb(), form.BackColor.ToArgb(), "Enabled=false leaves the stock colour");
                }
            }
            finally
            {
                OldDarkSkin.Enabled = before;
            }
        }

        private static void RevertRestoresStockColours()
        {
            using (Form form = new Form())
            using (Button button = new Button())
            {
                form.Controls.Add(button);
                Color stockForm = form.BackColor;
                Color stockButton = button.BackColor;
                FlatStyle stockFlat = button.FlatStyle;

                OldDarkSkin.Apply(form);
                SelfCheckAssert.Equal(OldDarkSkin.Window.ToArgb(), form.BackColor.ToArgb(), "themed before revert");

                OldDarkSkin.Enabled = false;
                try
                {
                    OldDarkSkin.Revert(form);
                }
                finally
                {
                    OldDarkSkin.Enabled = true;
                }

                SelfCheckAssert.Equal(stockForm.ToArgb(), form.BackColor.ToArgb(), "form background restored");
                SelfCheckAssert.Equal(stockButton.ToArgb(), button.BackColor.ToArgb(), "button background restored");
                SelfCheckAssert.Equal(stockFlat, button.FlatStyle, "button flat style restored");
            }
        }

        private static void NullNeverThrows()
        {
            OldDarkSkin.Apply(null);
            OldDarkSkin.Revert(null);
            OldDarkSkin.MarkCustomColours(null);
            SelfCheckAssert.True(true, "null input is accepted");
        }
    }
}
#endif
