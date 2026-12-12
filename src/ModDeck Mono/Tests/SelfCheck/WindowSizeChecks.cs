#if SELFCHECK
using System;
using System.Collections.Generic;
using System.Drawing;
using ArisenStudio.Shell;

namespace ArisenStudio.Tests.SelfCheck
{
    /// <summary>
    /// Pure checks for WindowSizeDefaults. No screen, no form, no window is created. The Pi cases use a 1280 pixel wide
    /// working area, the width of the Raspberry Pi display the port must not clip. The chrome value is a fixed sample.
    /// Registration: add <c>WindowSizeChecks.AddTo(cases);</c> to SelfCheckRunner.Run, and add
    /// <c>Tests\SelfCheck\WindowSizeChecks.cs</c> and <c>Forms\Shell\WindowSizeDefaults.cs</c> to the csproj.
    /// </summary>
    internal static class WindowSizeChecks
    {
        private static readonly Size SampleChrome = new Size(16, 39);
        private static readonly Rectangle FullHd = new Rectangle(0, 0, 1920, 1080);
        private static readonly Rectangle Pi1280x800 = new Rectangle(0, 0, 1280, 800);
        private static readonly Rectangle Pi1280x720 = new Rectangle(0, 0, 1280, 720);

        public static void AddTo(List<SelfCheckCase> cases)
        {
            cases.Add(new SelfCheckCase("WindowSize.OldValues.Constants", OldValues));
            cases.Add(new SelfCheckCase("WindowSize.Fit.FullHdKeepsOldClientSize", FitFullHdKeepsOldSize));
            cases.Add(new SelfCheckCase("WindowSize.Fit.Pi1280x800FitsWidth", FitPi1280x800));
            cases.Add(new SelfCheckCase("WindowSize.Fit.Pi1280x720FitsHeight", FitPi1280x720));
            cases.Add(new SelfCheckCase("WindowSize.Fit.WindowNeverExceedsWorkArea", FitNeverExceeds));
            cases.Add(new SelfCheckCase("WindowSize.Fit.EmptyWorkAreaKeepsDesired", FitEmptyWorkArea));
            cases.Add(new SelfCheckCase("WindowSize.Fit.TinyWorkAreaFloorsAtOne", FitTinyWorkArea));
            cases.Add(new SelfCheckCase("WindowSize.Minimum.FullHdKeepsOldMinimum", MinimumFullHd));
            cases.Add(new SelfCheckCase("WindowSize.Minimum.Pi1280ClampsWidth", MinimumPi1280));
            cases.Add(new SelfCheckCase("WindowSize.Minimum.ShortScreenClampsHeight", MinimumShortScreen));
            cases.Add(new SelfCheckCase("WindowSize.Minimum.EmptyWorkAreaKeepsDesired", MinimumEmptyWorkArea));
        }

        private static void OldValues()
        {
            SelfCheckAssert.Equal(new Size(1654, 876), WindowSizeDefaults.OldClientSize, "old ClientSize (MainWindow.Designer.cs:14581)");
            SelfCheckAssert.Equal(new Size(1300, 700), WindowSizeDefaults.OldMinimumSize, "old MinimumSize (MainWindow.Designer.cs:14599)");
        }

        private static void FitFullHdKeepsOldSize()
        {
            Size client = WindowSizeDefaults.FitClientSize(WindowSizeDefaults.OldClientSize, FullHd, SampleChrome);
            SelfCheckAssert.Equal(new Size(1654, 876), client, "1654x876 fits 1920x1080");
        }

        private static void FitPi1280x800()
        {
            // Width: 1280 minus 16 chrome is 1264. Height: 800 minus 39 is 761, and 876 is larger, so height is 761.
            Size client = WindowSizeDefaults.FitClientSize(WindowSizeDefaults.OldClientSize, Pi1280x800, SampleChrome);
            SelfCheckAssert.Equal(new Size(1264, 761), client, "1280x800 work area");
        }

        private static void FitPi1280x720()
        {
            // Height: 720 minus 39 is 681.
            Size client = WindowSizeDefaults.FitClientSize(WindowSizeDefaults.OldClientSize, Pi1280x720, SampleChrome);
            SelfCheckAssert.Equal(new Size(1264, 681), client, "1280x720 work area");
        }

        private static void FitNeverExceeds()
        {
            Rectangle[] areas = { FullHd, Pi1280x800, Pi1280x720, new Rectangle(0, 0, 1024, 600), new Rectangle(0, 0, 800, 480) };
            foreach (Rectangle area in areas)
            {
                Size client = WindowSizeDefaults.FitClientSize(WindowSizeDefaults.OldClientSize, area, SampleChrome);
                SelfCheckAssert.True(client.Width + SampleChrome.Width <= area.Width, "window width exceeds " + area.ToString());
                SelfCheckAssert.True(client.Height + SampleChrome.Height <= area.Height, "window height exceeds " + area.ToString());
            }
        }

        private static void FitEmptyWorkArea()
        {
            Size client = WindowSizeDefaults.FitClientSize(WindowSizeDefaults.OldClientSize, Rectangle.Empty, SampleChrome);
            SelfCheckAssert.Equal(WindowSizeDefaults.OldClientSize, client, "empty work area returns desired size");
        }

        private static void FitTinyWorkArea()
        {
            Size client = WindowSizeDefaults.FitClientSize(WindowSizeDefaults.OldClientSize, new Rectangle(0, 0, 10, 10), SampleChrome);
            SelfCheckAssert.Equal(new Size(1, 1), client, "chrome larger than work area floors at 1x1");
        }

        private static void MinimumFullHd()
        {
            Size minimum = WindowSizeDefaults.FitMinimumSize(WindowSizeDefaults.OldMinimumSize, FullHd);
            SelfCheckAssert.Equal(new Size(1300, 700), minimum, "1300x700 fits 1920x1080");
        }

        private static void MinimumPi1280()
        {
            Size minimum = WindowSizeDefaults.FitMinimumSize(WindowSizeDefaults.OldMinimumSize, Pi1280x800);
            SelfCheckAssert.Equal(new Size(1280, 700), minimum, "minimum width clamps to 1280");
        }

        private static void MinimumShortScreen()
        {
            Size minimum = WindowSizeDefaults.FitMinimumSize(WindowSizeDefaults.OldMinimumSize, new Rectangle(0, 0, 1920, 600));
            SelfCheckAssert.Equal(new Size(1300, 600), minimum, "minimum height clamps to 600");
        }

        private static void MinimumEmptyWorkArea()
        {
            Size minimum = WindowSizeDefaults.FitMinimumSize(WindowSizeDefaults.OldMinimumSize, Rectangle.Empty);
            SelfCheckAssert.Equal(WindowSizeDefaults.OldMinimumSize, minimum, "empty work area returns desired minimum");
        }
    }
}
#endif
