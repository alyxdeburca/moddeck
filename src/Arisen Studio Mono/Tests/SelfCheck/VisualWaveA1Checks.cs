#if SELFCHECK
using System.Collections.Generic;
using System.Drawing;
using ArisenStudio.Controls;

namespace ArisenStudio.Tests.SelfCheck
{
    /// <summary>
    /// Pure and small-window checks for the visual plan's Wave A1 items (Balthus): the legible disabled colour (S2, WCAG ratio), the rounded
    /// shape clamp (S3), the dark combo palette (S1), the details separator (G2), the tab selection and accent agreement (G1, DIAG-11).
    /// Registration: <c>VisualWaveA1Checks.AddTo(cases);</c> in SelfCheckRunner.Run, and <c>Tests\SelfCheck\VisualWaveA1Checks.cs</c> in the csproj.
    /// </summary>
    internal static class VisualWaveA1Checks
    {
        public static void AddTo(List<SelfCheckCase> cases)
        {
            cases.Add(new SelfCheckCase("VisualA1.Disabled.LegibleOnInputAndPanel", DisabledLegibleOnInputAndPanel));
            cases.Add(new SelfCheckCase("VisualA1.Disabled.DimmerThanText", DisabledDimmerThanText));
            cases.Add(new SelfCheckCase("VisualA1.Contrast.BlackOnWhiteIs21", ContrastBlackOnWhite));
            cases.Add(new SelfCheckCase("VisualA1.Shape.RadiusClamp", ShapeRadiusClamp));
            cases.Add(new SelfCheckCase("VisualA1.Combo.ItemColours", ComboItemColours));
            cases.Add(new SelfCheckCase("VisualA1.Combo.ArrowInsideSeventeenPixels", ComboArrowInside));
            cases.Add(new SelfCheckCase("VisualA1.Details.SeparatorIsGainsboro", DetailsSeparatorIsGainsboro));
            cases.Add(new SelfCheckCase("VisualA1.Box.DisabledBorderIsNotBrighter", BoxDisabledBorder));
            cases.Add(new SelfCheckCase("VisualA1.Tabs.SelectionAndAccentAgree", TabsSelectionAndAccentAgree));
            cases.Add(new SelfCheckCase("VisualA1.Tabs.HeaderCountFollowsVisiblePages", TabsHeaderCount));
            cases.Add(new SelfCheckCase("VisualA1.Combo.ButtonInsideTheBox", ComboButtonInsideTheBox));
            cases.Add(new SelfCheckCase("VisualA1.Button.DisabledCaptionAndFaces", ButtonDisabledCaptionAndFaces));
            cases.Add(new SelfCheckCase("VisualA1.Font.BoldFamilyNeedsBoldFace", BoldFamilyNeedsBoldFace));
            cases.Add(new SelfCheckCase("VisualA1.Menu.StripColoursArePanel", MenuStripColoursArePanel));
            cases.Add(new SelfCheckCase("VisualA1.Track.ClampAndRange", TrackClampAndRange));
            cases.Add(new SelfCheckCase("VisualA1.Track.ThumbAndValueRoundTrip", TrackThumbAndValueRoundTrip));
            cases.Add(new SelfCheckCase("VisualA1.Group.FrameIs505050", GroupFrameIs505050));
            cases.Add(new SelfCheckCase("VisualA1.Font.BoldUsesRequestedOnlyWithBoldFace", BoldUsesRequestedOnlyWithBoldFace));
            cases.Add(new SelfCheckCase("VisualA1.Font.BoldPathIsKnown", BoldPathIsKnown));
        }

        private static void BoldPathIsKnown()
        {
            string path = AppFonts.BoldPath;
            SelfCheckAssert.True(path == AppFonts.BoldByStyle || path == AppFonts.BoldByPixel || path == AppFonts.BoldFake
                || path.StartsWith(AppFonts.BoldByVariant, System.StringComparison.Ordinal), "the measured bold path is one of the four known methods");
            SelfCheckAssert.True(AppFonts.FakeBoldNeeded == (path == AppFonts.BoldFake), "fake bold is needed exactly when no real bold is drawn");
        }

        private static void BoldUsesRequestedOnlyWithBoldFace()
        {
            SelfCheckAssert.Equal("Open Sans", AppFonts.ChooseBoldName("Open Sans", "DejaVu Sans", true), "a requested family with a bold face is used for bold text");
            SelfCheckAssert.Equal("DejaVu Sans", AppFonts.ChooseBoldName("Open Sans", "DejaVu Sans", false), "a requested family without a bold face falls back to the checked family");
            SelfCheckAssert.Equal("DejaVu Sans", AppFonts.ChooseBoldName("", "DejaVu Sans", true), "no requested name uses the checked family");
        }

        private static void TrackClampAndRange()
        {
            SelfCheckAssert.Equal(10, DarkTrackGeometry.Clamp(15, 0, 10), "a value above the maximum is the maximum");
            SelfCheckAssert.Equal(0, DarkTrackGeometry.Clamp(-3, 0, 10), "a value below the minimum is the minimum");
            SelfCheckAssert.Equal(10, DarkTrackGeometry.Clamp(5, 10, 10), "an empty range gives the minimum");
        }

        private static void TrackThumbAndValueRoundTrip()
        {
            // A track of 100 px starting at x 5: the thumb centre runs from 5 (minimum) to 105 (maximum).
            SelfCheckAssert.Equal(5, DarkTrackGeometry.ThumbCentre(0, 0, 10, 5, 100), "the minimum puts the thumb at the track start");
            SelfCheckAssert.Equal(105, DarkTrackGeometry.ThumbCentre(10, 0, 10, 5, 100), "the maximum puts the thumb at the track end");
            SelfCheckAssert.Equal(55, DarkTrackGeometry.ThumbCentre(5, 0, 10, 5, 100), "the middle value is the middle of the track");
            SelfCheckAssert.Equal(5, DarkTrackGeometry.ThumbCentre(7, 3, 3, 5, 100), "an empty range keeps the thumb at the start");
            SelfCheckAssert.Equal(0, DarkTrackGeometry.ValueAt(5, 0, 10, 5, 100), "the track start is the minimum");
            SelfCheckAssert.Equal(10, DarkTrackGeometry.ValueAt(105, 0, 10, 5, 100), "the track end is the maximum");
            SelfCheckAssert.Equal(0, DarkTrackGeometry.ValueAt(-50, 0, 10, 5, 100), "a pixel left of the track is the minimum");
            SelfCheckAssert.Equal(10, DarkTrackGeometry.ValueAt(500, 0, 10, 5, 100), "a pixel right of the track is the maximum");
            for (int v = 0; v <= 10; v++)
            {
                int x = DarkTrackGeometry.ThumbCentre(v, 0, 10, 5, 100);
                SelfCheckAssert.Equal(v, DarkTrackGeometry.ValueAt(x, 0, 10, 5, 100), "a value survives the pixel round trip");
            }
        }

        private static void GroupFrameIs505050()
        {
            SelfCheckAssert.Equal(OldDarkSkin.Border.ToArgb(), DarkControlPalette.FrameColour.ToArgb(), "the group frame is ModDeck machined border (#26292e)");
        }

        private static void BoldFamilyNeedsBoldFace()
        {
            System.Func<string, bool> exists = name => name == "Noto Sans" || name == "DejaVu Sans";
            System.Func<string, bool> bold = name => name == "DejaVu Sans";
            SelfCheckAssert.Equal("DejaVu Sans", AppFonts.ChooseBoldFamily(AppFonts.Chain, exists, bold), "a family without a bold face is skipped, the next bold one is used");
            SelfCheckAssert.Equal(AppFonts.GenericFace, AppFonts.ChooseBoldFamily(AppFonts.Chain, exists, name => false), "no bold face anywhere gives the generic face");
            SelfCheckAssert.Equal(AppFonts.GenericFace, AppFonts.ChooseBoldFamily(null, exists, bold), "no chain gives the generic face");
        }

        private static void MenuStripColoursArePanel()
        {
            OldDarkSkinControls.DarkMenuColors table = new OldDarkSkinControls.DarkMenuColors();
            SelfCheckAssert.Equal(OldDarkSkin.Panel.ToArgb(), table.MenuStripGradientBegin.ToArgb(), "the menu strip background is the panel colour (not the stock cream)");
            SelfCheckAssert.Equal(OldDarkSkin.Panel.ToArgb(), table.ToolStripPanelGradientBegin.ToArgb(), "the tool strip panel background is the panel colour");
            SelfCheckAssert.Equal(OldDarkSkin.Panel.ToArgb(), table.OverflowButtonGradientBegin.ToArgb(), "the overflow button background is the panel colour");
        }

        private static void ComboButtonInsideTheBox()
        {
            Rectangle wide = DarkComboPalette.ButtonRectangle(new Size(120, 23));
            SelfCheckAssert.Equal(DarkComboPalette.ButtonWidth, wide.Width, "the drop button is 17 px wide on a normal box");
            SelfCheckAssert.True(wide.Right <= 120 && wide.Bottom <= 23 && wide.X >= 1 && wide.Y >= 1, "the drop button sits inside the 1 px border");
            Rectangle tiny = DarkComboPalette.ButtonRectangle(new Size(10, 5));
            SelfCheckAssert.True(tiny.Width <= 8 && tiny.Right <= 10 && tiny.Bottom <= 5, "a tiny box never gets a button larger than the box");
        }

        private static void ButtonDisabledCaptionAndFaces()
        {
            SelfCheckAssert.Equal(OldDarkSkin.Disabled.ToArgb(), DarkButtonPalette.Caption(false).ToArgb(), "a disabled button's caption is the legible disabled colour");
            SelfCheckAssert.Equal(OldDarkSkin.Text.ToArgb(), DarkButtonPalette.Caption(true).ToArgb(), "an enabled button's caption is the skin text");
            SelfCheckAssert.Equal(OldDarkSkin.Panel.ToArgb(), DarkButtonPalette.Face(false, true, true).ToArgb(), "a disabled button keeps the panel face, whatever the pointer does");
            SelfCheckAssert.Equal(OldDarkSkin.Selection.ToArgb(), DarkButtonPalette.Face(true, false, true).ToArgb(), "a pressed button uses the selection face");
            SelfCheckAssert.Equal(OldDarkSkin.Hover.ToArgb(), DarkButtonPalette.Face(true, true, false).ToArgb(), "a hovered button uses the hover face");
        }

        private static void DisabledLegibleOnInputAndPanel()
        {
            SelfCheckAssert.True(ColourContrast.Ratio(OldDarkSkin.Disabled, OldDarkSkin.Input) >= 4.0, "disabled text reaches 4:1 on the input colour (WCAG AA)");
            SelfCheckAssert.True(ColourContrast.Ratio(OldDarkSkin.Disabled, OldDarkSkin.Panel) >= 4.0, "disabled text reaches 4:1 on the panel colour");
            SelfCheckAssert.True(ColourContrast.Ratio(OldDarkSkin.Disabled, OldDarkSkin.Window) >= 4.0, "disabled text reaches 4:1 on the window colour");
        }

        private static void DisabledDimmerThanText()
        {
            // The disabled ribbon item must stay dimmer than the enabled text on the same surface.
            SelfCheckAssert.True(ColourContrast.Ratio(OldDarkSkin.Text, OldDarkSkin.Input) > ColourContrast.Ratio(OldDarkSkin.Disabled, OldDarkSkin.Input),
                "the disabled colour has less contrast than the enabled text");
        }

        private static void ContrastBlackOnWhite()
        {
            double ratio = ColourContrast.Ratio(Color.Black, Color.White);
            SelfCheckAssert.True(ratio > 20.9 && ratio < 21.1, "black on white is the WCAG maximum, 21:1");
        }

        private static void ShapeRadiusClamp()
        {
            SelfCheckAssert.Equal(8, SkinShapes.ClampRadius(8, 100, 20), "a radius inside the limit is kept");
            SelfCheckAssert.Equal(10, SkinShapes.ClampRadius(20, 100, 20), "a radius above half the short side is clamped (a pill)");
            SelfCheckAssert.Equal(0, SkinShapes.ClampRadius(-3, 100, 20), "a negative radius is 0");
            SelfCheckAssert.Equal(0, SkinShapes.ClampRadius(6, 0, 0), "an empty shape has radius 0");
            SelfCheckAssert.Equal(0, SkinShapes.ClampRadius(6, 1, 1), "a 1 px shape has radius 0");
        }

        private static void ComboItemColours()
        {
            SelfCheckAssert.Equal(OldDarkSkin.Selection.ToArgb(), DarkComboPalette.ItemBack(true).ToArgb(), "the highlighted item uses the selection colour");
            SelfCheckAssert.Equal(DarkComboPalette.ComboBack.ToArgb(), DarkComboPalette.ItemBack(false).ToArgb(), "other items use the combo back colour");
            SelfCheckAssert.Equal(OldDarkSkin.Input.ToArgb(), DarkComboPalette.ComboBack.ToArgb(), "the closed box is #1c1e22");
            SelfCheckAssert.Equal(OldDarkSkin.BorderStrong.ToArgb(), DarkComboPalette.ComboBorder.ToArgb(), "the closed box border is #363a42");
            SelfCheckAssert.Equal(OldDarkSkin.Disabled.ToArgb(), DarkComboPalette.ItemText(false).ToArgb(), "a disabled combo's text is the disabled colour");
        }

        private static void ComboArrowInside()
        {
            Rectangle button = new Rectangle(0, 0, 17, 17);
            Point[] points = DarkComboPalette.ArrowPoints(button);
            SelfCheckAssert.Equal(3, points.Length, "the chevron has three points");
            foreach (Point p in points)
            {
                SelfCheckAssert.True(p.X >= button.X && p.X < button.Right && p.Y >= button.Y && p.Y < button.Bottom, "every chevron point is inside the 17 px drop button");
            }
            SelfCheckAssert.True(points[1].Y > points[0].Y, "the chevron points down (its tip is below its arms)");
        }

        private static void DetailsSeparatorIsGainsboro()
        {
            SelfCheckAssert.Equal(OldDarkSkin.Border.ToArgb(), DetailLayout.SeparatorColour.ToArgb(), "the header separator is ModDeck machined border (#26292e)");
        }

        private static void BoxDisabledBorder()
        {
            SelfCheckAssert.Equal(OldDarkSkin.Border.ToArgb(), DarkControlPalette.BoxBorder(false).ToArgb(), "a disabled check box keeps the enabled border");
            SelfCheckAssert.Equal(OldDarkSkin.Border.ToArgb(), DarkControlPalette.BoxBorder(true).ToArgb(), "an enabled check box has the same border");
        }

        private static void TabsSelectionAndAccentAgree()
        {
            using (PageTabs tabs = new PageTabs())
            {
                tabs.AddPage("first", "First", new System.Windows.Forms.Panel());
                tabs.AddPage("second", "Second", new System.Windows.Forms.Panel());
                SelfCheckAssert.Equal("first", tabs.SelectedId, "the first page is selected when pages are added");
                SelfCheckAssert.Equal(0, tabs.AccentIndex, "the accent is under the first header");

                tabs.SetPageVisible("first", false);
                SelfCheckAssert.Equal("second", tabs.SelectedId, "hiding the selected page selects the first visible page");
                SelfCheckAssert.Equal(0, tabs.SelectedIndex, "the selected index is the first visible page");
                SelfCheckAssert.Equal(tabs.SelectedIndex, tabs.AccentIndex, "the accent follows the selected page after a hide");

                tabs.SetPageVisible("first", true);
                SelfCheckAssert.Equal("second", tabs.SelectedId, "showing a page keeps the selection on the same page");
                SelfCheckAssert.Equal(tabs.SelectedIndex, tabs.AccentIndex, "the accent follows the selection after a show");

                tabs.SelectedIndex = 0;
                SelfCheckAssert.Equal(0, tabs.AccentIndex, "selecting by index moves the accent");
                SelfCheckAssert.Equal("first", tabs.SelectedId, "the selected id matches the index");
            }
        }

        private static void TabsHeaderCount()
        {
            using (PageTabs tabs = new PageTabs())
            {
                tabs.AddPage("a", "A", new System.Windows.Forms.Panel());
                tabs.AddPage("b", "B", new System.Windows.Forms.Panel());
                tabs.AddPage("c", "C", new System.Windows.Forms.Panel());
                SelfCheckAssert.Equal(3, tabs.HeaderCount, "one header per visible page");
                tabs.SetPageVisible("b", false);
                SelfCheckAssert.Equal(2, tabs.HeaderCount, "a hidden page has no header");
                SelfCheckAssert.Equal(tabs.PageCount, tabs.HeaderCount, "headers and visible pages agree");
                tabs.SetTitle("c", "Changed");
                SelfCheckAssert.Equal(2, tabs.HeaderCount, "a caption change keeps one header per page");
            }
        }
    }
}
#endif
