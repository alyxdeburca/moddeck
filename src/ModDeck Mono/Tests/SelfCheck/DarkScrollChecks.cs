#if SELFCHECK
using System.Collections.Generic;
using ArisenStudio.Controls;

namespace ArisenStudio.Tests.SelfCheck
{
    /// <summary>
    /// Pure checks of the dark scrollbar geometry (Controls/DarkScrollBar.cs, DarkScrollGeometry). No window is created.
    /// Registration: add <c>DarkScrollChecks.AddTo(cases);</c> to SelfCheckRunner.Run, and add <c>Tests\SelfCheck\DarkScrollChecks.cs</c>
    /// to the csproj (coordinator, REQUESTS.md).
    /// </summary>
    internal static class DarkScrollChecks
    {
        public static void AddTo(List<SelfCheckCase> cases)
        {
            cases.Add(new SelfCheckCase("DarkScroll.Thumb.FillsTrackWhenAllVisible", ThumbFillsTrackWhenAllVisible));
            cases.Add(new SelfCheckCase("DarkScroll.Thumb.LengthAndTravel", ThumbLengthAndTravel));
            cases.Add(new SelfCheckCase("DarkScroll.Thumb.MiddleValue", ThumbMiddleValue));
            cases.Add(new SelfCheckCase("DarkScroll.Thumb.MinimumLength", ThumbMinimumLength));
            cases.Add(new SelfCheckCase("DarkScroll.ValueAt.RoundTrip", ValueAtRoundTrip));
            cases.Add(new SelfCheckCase("DarkScroll.NativeBars.NoFieldNoChange", NativeBarsNoFieldNoChange));
            cases.Add(new SelfCheckCase("DarkScroll.Layout.ExplicitTreeHeightKept", ExplicitTreeHeightKept));
        }

        private static void NativeBarsNoFieldNoChange()
        {
            using (System.Windows.Forms.Label label = new System.Windows.Forms.Label())
            {
                SelfCheckAssert.Equal(0, NativeScrollBarSkin.TryRecolour(label), "a control with no ScrollBar field finds nothing");
                SelfCheckAssert.Equal(0, NativeScrollBarSkin.TryRecolour(null), "null finds nothing");
            }
        }

        private static void ExplicitTreeHeightKept()
        {
            using (System.Windows.Forms.TreeView tree = new System.Windows.Forms.TreeView())
            {
                tree.ItemHeight = 40;
                OldDarkSkin.Apply(tree);
                SelfCheckAssert.Equal(40, tree.ItemHeight, "a page's own tree row height is not overridden");
            }
        }

        private static void ThumbFillsTrackWhenAllVisible()
        {
            int start;
            int length;
            DarkScrollGeometry.Thumb(100, 0, 9, 10, 0, 24, out start, out length);
            SelfCheckAssert.Equal(0, start, "start when everything is visible");
            SelfCheckAssert.Equal(100, length, "length fills the track");
        }

        private static void ThumbLengthAndTravel()
        {
            int start;
            int length;
            // 100 values, page 10: the thumb is a tenth of the track; the last reachable value is 90, so the travel is 90.
            DarkScrollGeometry.Thumb(100, 0, 99, 10, 0, 1, out start, out length);
            SelfCheckAssert.Equal(10, length, "thumb length is page over range");
            SelfCheckAssert.Equal(0, start, "thumb at the top");

            DarkScrollGeometry.Thumb(100, 0, 99, 10, 90, 1, out start, out length);
            SelfCheckAssert.Equal(90, start, "thumb at the bottom is the full travel");
        }

        private static void ThumbMiddleValue()
        {
            int start;
            int length;
            DarkScrollGeometry.Thumb(100, 0, 99, 10, 45, 1, out start, out length);
            SelfCheckAssert.Equal(45, start, "a value halfway through the travel is halfway down the track");
        }

        private static void ThumbMinimumLength()
        {
            int start;
            int length;
            // A huge range would give a 1 px thumb; the minimum keeps it grabbable.
            DarkScrollGeometry.Thumb(100, 0, 1000, 10, 0, 24, out start, out length);
            SelfCheckAssert.Equal(24, length, "the thumb is never shorter than the minimum");
        }

        private static void ValueAtRoundTrip()
        {
            SelfCheckAssert.Equal(0, DarkScrollGeometry.ValueAt(100, 0, 99, 10, 0, 1), "top of the track is the first value");
            SelfCheckAssert.Equal(90, DarkScrollGeometry.ValueAt(100, 0, 99, 10, 90, 1), "bottom of the track is the last value");
            SelfCheckAssert.Equal(45, DarkScrollGeometry.ValueAt(100, 0, 99, 10, 45, 1), "middle of the track is the middle value");
        }
    }
}
#endif
