#if SELFCHECK
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;
using ArisenStudio.Shell;

namespace ArisenStudio.Tests.SelfCheck
{
    /// <summary>
    /// Window state checks for <see cref="WindowStatePolicy" />. Pure and offline: no form is created, no file is read or
    /// written, no screen is queried (the working areas are fixed rectangles). Each case names one rule of the old app
    /// (MainWindow.cs:199 restore, :248-255 save) or one safety rule of the port (never Minimized, off-screen bounds).
    /// Registration: add <c>WindowStateChecks.AddTo(cases);</c> to SelfCheckRunner.Run after FakeServerPs3ControlChecks.AddTo,
    /// and add <c>Tests\SelfCheck\WindowStateChecks.cs</c> to the csproj. Not compiled or run when written.
    /// </summary>
    internal static class WindowStateChecks
    {
        private static readonly Rectangle Primary = new Rectangle(0, 0, 1920, 1040);
        private static readonly Rectangle Secondary = new Rectangle(1920, 0, 1920, 1040);

        public static void AddTo(List<SelfCheckCase> cases)
        {
            cases.Add(new SelfCheckCase("WindowState.Save.NormalAndMinimizedSaveNormal", SaveNormalAndMinimized));
            cases.Add(new SelfCheckCase("WindowState.Save.MaximizedSavesMaximized", SaveMaximized));
            cases.Add(new SelfCheckCase("WindowState.Restore.Normal", RestoreNormal));
            cases.Add(new SelfCheckCase("WindowState.Restore.Maximized", RestoreMaximized));
            cases.Add(new SelfCheckCase("WindowState.Restore.MinimizedNeverApplied", RestoreMinimizedNeverApplied));
            cases.Add(new SelfCheckCase("WindowState.Restore.UnknownValueIsNormal", RestoreUnknownValue));
            cases.Add(new SelfCheckCase("WindowState.Restore.NullSettingsIsNormal", RestoreNullSettings));
            cases.Add(new SelfCheckCase("WindowState.Bounds.OffscreenUsesDefault", BoundsOffscreen));
            cases.Add(new SelfCheckCase("WindowState.Bounds.OnscreenKept", BoundsOnscreen));
            cases.Add(new SelfCheckCase("WindowState.Bounds.SecondScreenKept", BoundsSecondScreen));
            cases.Add(new SelfCheckCase("WindowState.Bounds.BarelyVisibleUsesDefault", BoundsBarelyVisible));
            cases.Add(new SelfCheckCase("WindowState.Bounds.TooSmallUsesDefault", BoundsTooSmall));
            cases.Add(new SelfCheckCase("WindowState.Bounds.NoScreensUsesDefault", BoundsNoScreens));
            cases.Add(new SelfCheckCase("WindowState.Bounds.MaximizedKeepsUsableBounds", BoundsMaximizedKept));
        }

        private static void SaveNormalAndMinimized()
        {
            SelfCheckAssert.Equal(FormWindowState.Normal, WindowStatePolicy.StateToSave(FormWindowState.Normal), "Normal saves Normal");
            SelfCheckAssert.Equal(FormWindowState.Normal, WindowStatePolicy.StateToSave(FormWindowState.Minimized), "Minimized saves Normal");
        }

        private static void SaveMaximized()
        {
            SelfCheckAssert.Equal(FormWindowState.Maximized, WindowStatePolicy.StateToSave(FormWindowState.Maximized), "Maximized saves Maximized");
        }

        private static void RestoreNormal()
        {
            WindowRestoreDecision d = WindowStatePolicy.Decide(FormWindowState.Normal, null, new[] { Primary });
            SelfCheckAssert.Equal(FormWindowState.Normal, d.State, "saved Normal restores Normal");
            SelfCheckAssert.True(!d.Bounds.HasValue, "no saved bounds: no bounds applied");
        }

        private static void RestoreMaximized()
        {
            WindowRestoreDecision d = WindowStatePolicy.Decide(FormWindowState.Maximized, null, new[] { Primary });
            SelfCheckAssert.Equal(FormWindowState.Maximized, d.State, "saved Maximized restores Maximized");
        }

        private static void RestoreMinimizedNeverApplied()
        {
            WindowRestoreDecision d = WindowStatePolicy.Decide(FormWindowState.Minimized, null, new[] { Primary });
            SelfCheckAssert.Equal(FormWindowState.Normal, d.State, "saved Minimized restores Normal");
            foreach (FormWindowState value in Enum.GetValues(typeof(FormWindowState)))
            {
                WindowRestoreDecision each = WindowStatePolicy.Decide(value, null, new[] { Primary });
                SelfCheckAssert.True(each.State != FormWindowState.Minimized, "no saved value may restore Minimized (" + value + ")");
            }
        }

        private static void RestoreUnknownValue()
        {
            WindowRestoreDecision d = WindowStatePolicy.Decide((FormWindowState)7, null, new[] { Primary });
            SelfCheckAssert.Equal(FormWindowState.Normal, d.State, "an unknown saved number restores Normal");
        }

        private static void RestoreNullSettings()
        {
            WindowRestoreDecision d = WindowStatePolicy.Decide(null, null, new[] { Primary });
            SelfCheckAssert.Equal(FormWindowState.Normal, d.State, "null settings restore Normal");
            SelfCheckAssert.True(!d.Bounds.HasValue, "null settings apply no bounds");
        }

        private static void BoundsOffscreen()
        {
            WindowRestoreDecision d = WindowStatePolicy.Decide(FormWindowState.Normal, new Rectangle(5000, 5000, 800, 600), new[] { Primary });
            SelfCheckAssert.True(!d.Bounds.HasValue, "bounds far off every screen must be ignored");
        }

        private static void BoundsOnscreen()
        {
            Rectangle saved = new Rectangle(100, 100, 1000, 700);
            WindowRestoreDecision d = WindowStatePolicy.Decide(FormWindowState.Normal, saved, new[] { Primary });
            SelfCheckAssert.True(d.Bounds.HasValue && d.Bounds.Value == saved, "on-screen bounds must be kept as saved");
        }

        private static void BoundsSecondScreen()
        {
            Rectangle saved = new Rectangle(2000, 100, 1000, 700);
            WindowRestoreDecision d = WindowStatePolicy.Decide(FormWindowState.Normal, saved, new[] { Primary, Secondary });
            SelfCheckAssert.True(d.Bounds.HasValue && d.Bounds.Value == saved, "bounds on a second screen must be kept");
        }

        private static void BoundsBarelyVisible()
        {
            // Overlaps the only screen by 20 pixels wide: below MinVisibleWidth, so it is off-screen for this purpose.
            WindowRestoreDecision d = WindowStatePolicy.Decide(FormWindowState.Normal, new Rectangle(1900, 100, 800, 600), new[] { Primary });
            SelfCheckAssert.True(!d.Bounds.HasValue, "bounds with only a sliver on screen must be ignored");
        }

        private static void BoundsTooSmall()
        {
            WindowRestoreDecision d = WindowStatePolicy.Decide(FormWindowState.Normal, new Rectangle(10, 10, 50, 40), new[] { Primary });
            SelfCheckAssert.True(!d.Bounds.HasValue, "bounds smaller than the minimum size must be ignored");
        }

        private static void BoundsNoScreens()
        {
            Rectangle saved = new Rectangle(100, 100, 1000, 700);
            WindowRestoreDecision none = WindowStatePolicy.Decide(FormWindowState.Normal, saved, new Rectangle[0]);
            SelfCheckAssert.True(!none.Bounds.HasValue, "no working areas: bounds must be ignored");
            WindowRestoreDecision nullAreas = WindowStatePolicy.Decide(FormWindowState.Normal, saved, null);
            SelfCheckAssert.True(!nullAreas.Bounds.HasValue, "null working areas: bounds must be ignored");
        }

        private static void BoundsMaximizedKept()
        {
            Rectangle saved = new Rectangle(100, 100, 1000, 700);
            WindowRestoreDecision d = WindowStatePolicy.Decide(FormWindowState.Maximized, saved, new[] { Primary });
            SelfCheckAssert.Equal(FormWindowState.Maximized, d.State, "maximized stays maximized with usable bounds");
            SelfCheckAssert.True(d.Bounds.HasValue && d.Bounds.Value == saved, "usable bounds are kept for a maximized window too");
        }
    }
}
#endif
