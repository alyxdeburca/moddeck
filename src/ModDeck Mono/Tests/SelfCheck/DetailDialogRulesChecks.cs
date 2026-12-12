#if SELFCHECK
using System;
using System.Collections.Generic;
using ArisenStudio.Forms.Dialogs.Details;
using ArisenStudio.Models.Database;

namespace ArisenStudio.Tests.SelfCheck
{
    /// <summary>
    /// Self-checks for DetailDialogRules: the Install enable and visibility rules, the uninstall choice, the latest-file
    /// choice, the picker threshold and the picker value round trip. Pure functions only: no form is created, nothing is
    /// shown, no settings are read and no network is touched. Registered in SelfCheckRunner.Run after TransferDialogChecks.AddTo.
    /// </summary>
    internal static class DetailDialogRulesChecks
    {
        public static void AddTo(List<SelfCheckCase> cases)
        {
            cases.Add(new SelfCheckCase("DetailDialogRules.HeaderInstallNeedsFiles", HeaderInstallNeedsFilesCheck));
            cases.Add(new SelfCheckCase("DetailDialogRules.HeaderInstallNeedsConsoleOrFlag", HeaderInstallNeedsConsoleOrFlagCheck));
            cases.Add(new SelfCheckCase("DetailDialogRules.RowInstallVisible", RowInstallVisibleCheck));
            cases.Add(new SelfCheckCase("DetailDialogRules.RowInstallUninstallsWhenInstalled", RowInstallUninstallsWhenInstalledCheck));
            cases.Add(new SelfCheckCase("DetailDialogRules.LatestFileIsLast", LatestFileIsLastCheck));
            cases.Add(new SelfCheckCase("DetailDialogRules.NeedsFilePickerOnlyForSeveral", NeedsFilePickerOnlyForSeveralCheck));
            cases.Add(new SelfCheckCase("DetailDialogRules.PickerValueRoundTrip", PickerValueRoundTripCheck));
            cases.Add(new SelfCheckCase("DetailDialogRules.PickerValueRejectsBadInput", PickerValueRejectsBadInputCheck));
        }

        private static void HeaderInstallNeedsFilesCheck()
        {
            SelfCheckAssert.True(!DetailDialogRules.HeaderInstallEnabled(0, true, true), "no files must disable header Install");
        }

        private static void HeaderInstallNeedsConsoleOrFlagCheck()
        {
            SelfCheckAssert.True(!DetailDialogRules.HeaderInstallEnabled(1, false, false), "no console and no flag must disable header Install");
            SelfCheckAssert.True(DetailDialogRules.HeaderInstallEnabled(1, true, false), "a connected console must enable header Install");
            SelfCheckAssert.True(DetailDialogRules.HeaderInstallEnabled(2, false, true), "the USB flag must enable header Install");
        }

        private static void RowInstallVisibleCheck()
        {
            SelfCheckAssert.True(!DetailDialogRules.RowInstallVisible(false, false), "no console and no flag must hide row Install");
            SelfCheckAssert.True(DetailDialogRules.RowInstallVisible(true, false), "a connected console must show row Install");
            SelfCheckAssert.True(DetailDialogRules.RowInstallVisible(false, true), "the USB flag must show row Install");
        }

        private static void RowInstallUninstallsWhenInstalledCheck()
        {
            SelfCheckAssert.Equal(TransferType.InstallMods, DetailDialogRules.RowInstallTransfer(false), "a file not installed must Install");
            SelfCheckAssert.Equal(TransferType.UninstallMods, DetailDialogRules.RowInstallTransfer(true), "an installed file must Uninstall");
        }

        private static void LatestFileIsLastCheck()
        {
            DownloadFiles first = new DownloadFiles { Name = "first.zip" };
            DownloadFiles second = new DownloadFiles { Name = "second.zip" };
            DownloadFiles third = new DownloadFiles { Name = "third.zip" };
            List<DownloadFiles> files = new List<DownloadFiles> { first, second, third };

            SelfCheckAssert.True(ReferenceEquals(DetailDialogRules.LatestFile(files), third), "the latest file must be the last one");
            SelfCheckAssert.True(DetailDialogRules.LatestFile(new List<DownloadFiles>()) == null, "an empty list must give no latest file");
            SelfCheckAssert.True(DetailDialogRules.LatestFile(null) == null, "a null list must give no latest file");
        }

        private static void NeedsFilePickerOnlyForSeveralCheck()
        {
            SelfCheckAssert.True(!DetailDialogRules.NeedsFilePicker(0), "no files must not show the picker");
            SelfCheckAssert.True(!DetailDialogRules.NeedsFilePicker(1), "one file must not show the picker");
            SelfCheckAssert.True(DetailDialogRules.NeedsFilePicker(2), "two files must show the picker");
        }

        private static void PickerValueRoundTripCheck()
        {
            for (int i = 0; i < 5; i++)
            {
                int back;
                SelfCheckAssert.True(DetailDialogRules.TryParsePickerValue(DetailDialogRules.PickerValue(i), 5, out back), "picker value " + i + " must parse");
                SelfCheckAssert.Equal(i, back, "picker value round trip");
            }
        }

        private static void PickerValueRejectsBadInputCheck()
        {
            string[] bad = { null, string.Empty, "5", "-1", "+1", " 1", "1 ", "x", "1.0" };
            foreach (string value in bad)
            {
                int index;
                SelfCheckAssert.True(!DetailDialogRules.TryParsePickerValue(value, 5, out index), "bad picker value must be rejected: [" + (value ?? "null") + "]");
            }
        }
    }
}
#endif
