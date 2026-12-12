#if SELFCHECK
using System;
using System.Collections.Generic;
using ArisenStudio.Services;
using ArisenStudio.Services.Extra;

namespace ArisenStudio.Tests.SelfCheck
{
    /// <summary>
    /// Pure-logic checks for the install rules of the PS3 transfer (Delaunay, 2026-11-28): the ask-once backup rule
    /// (BackupDecision, old TransferDialog.cs:958-1000), the backup steps (InstallBackupPlanner.PlanBackup), the USB device
    /// rule (InstallBackupPlanner.CanInstall, old :1043) and the game region rules (GameRegionPlanner.CheckInstallRegion,
    /// old :858-887 with the legacy inverted folder check behind a flag). No console, dialog or FTP is needed.
    /// Registration: Tests/SelfCheck/SelfCheckRunner.cs and the csproj (see REQUESTS.md, Feininger).
    /// </summary>
    internal static class InstallRulesChecks
    {
        private static readonly string[] Regions = { "USA", "EUR", "JPN" };

        public static void AddTo(List<SelfCheckCase> cases)
        {
            cases.Add(new SelfCheckCase("InstallRules.Backup.AskedOnceThenKeepsAnswer", BackupAskedOnceThenKeepsAnswer));
            cases.Add(new SelfCheckCase("InstallRules.Backup.NoAskWhenAlwaysBackup", BackupNoAskWhenAlwaysBackup));
            cases.Add(new SelfCheckCase("InstallRules.Backup.ExistingRecordDoesNotAsk", BackupExistingRecordDoesNotAsk));
            cases.Add(new SelfCheckCase("InstallRules.Backup.NoAnswerNoBackup", BackupNoAnswerNoBackup));
            cases.Add(new SelfCheckCase("InstallRules.PlanBackup.Steps", PlanBackupSteps));
            cases.Add(new SelfCheckCase("InstallRules.Usb.NeedsDevice", UsbNeedsDevice));
            cases.Add(new SelfCheckCase("InstallRules.Region.NoSelection", RegionNoSelection));
            cases.Add(new SelfCheckCase("InstallRules.Region.NotSupportedForAnyRegionMod", RegionNotSupported));
            cases.Add(new SelfCheckCase("InstallRules.Region.DefaultCancelsWhenFolderMissing", RegionDefaultCancelsWhenFolderMissing));
            cases.Add(new SelfCheckCase("InstallRules.Region.DefaultInstallsWhenFolderPresent", RegionDefaultInstallsWhenFolderPresent));
            cases.Add(new SelfCheckCase("InstallRules.Region.LegacyCancelsWhenFolderPresent", RegionLegacyCancelsWhenFolderPresent));
            cases.Add(new SelfCheckCase("InstallRules.Region.RememberOnlyWhenSettingOn", RegionRememberOnlyWhenSettingOn));
        }

        private static void BackupAskedOnceThenKeepsAnswer()
        {
            BackupDecision decision = new BackupDecision();
            int asks = 0;
            Func<bool> ask = delegate { asks++; return true; };

            SelfCheckAssert.True(decision.Evaluate(false, false, ask), "the first file without a record: Yes answer backs it up");
            SelfCheckAssert.True(decision.Evaluate(false, false, ask), "the second file keeps the first answer");
            SelfCheckAssert.Equal(1, asks, "the user is asked once per install (old askedToBackupFiles)");
        }

        private static void BackupNoAskWhenAlwaysBackup()
        {
            BackupDecision decision = new BackupDecision();
            int asks = 0;
            Func<bool> ask = delegate { asks++; return false; };

            SelfCheckAssert.True(decision.Evaluate(false, true, ask), "Settings.AlwaysBackupGameFiles backs up without asking");
            SelfCheckAssert.Equal(0, asks, "no question when the setting is on (old TransferDialog.cs:~970)");
        }

        private static void BackupExistingRecordDoesNotAsk()
        {
            BackupDecision decision = new BackupDecision();
            int asks = 0;
            Func<bool> ask = delegate { asks++; return true; };

            SelfCheckAssert.True(!decision.Evaluate(true, false, ask), "a file with a backup record is not asked about, and the carried answer is No");
            SelfCheckAssert.Equal(0, asks, "no question for a file that already has a record");
        }

        private static void BackupNoAnswerNoBackup()
        {
            BackupDecision decision = new BackupDecision();
            Func<bool> ask = delegate { return false; };

            SelfCheckAssert.True(!decision.Evaluate(false, false, ask), "answer No: the file is not backed up");
            SelfCheckAssert.True(decision.Asked, "after the question the decision is marked as asked");
        }

        private static void PlanBackupSteps()
        {
            SelfCheckAssert.Equal(BackupStep.None, InstallBackupPlanner.PlanBackup(false, false, false), "no backup when not wanted");
            SelfCheckAssert.Equal(BackupStep.CreateNew, InstallBackupPlanner.PlanBackup(true, false, false), "wanted, no record: create one");
            SelfCheckAssert.Equal(BackupStep.KeepRecord, InstallBackupPlanner.PlanBackup(true, true, true), "record and local copy: keep it");
            SelfCheckAssert.Equal(BackupStep.Redownload, InstallBackupPlanner.PlanBackup(true, true, false), "record but no local copy: download again");
        }

        private static void UsbNeedsDevice()
        {
            SelfCheckAssert.True(!InstallBackupPlanner.CanInstall(InstallTarget.UsbDevice, string.Empty), "a USB install without a device is skipped (old TransferDialog.cs:1043)");
            SelfCheckAssert.True(!InstallBackupPlanner.CanInstall(InstallTarget.UsbDevice, null), "a null device is skipped too");
            SelfCheckAssert.True(InstallBackupPlanner.CanInstall(InstallTarget.UsbDevice, "/dev_usb000"), "a USB install with a device can go ahead");
            SelfCheckAssert.True(InstallBackupPlanner.CanInstall(InstallTarget.Other, string.Empty), "a non-USB install never needs a device");
        }

        private static void RegionNoSelection()
        {
            GameRegionDecision d = GameRegionPlanner.CheckInstallRegion(true, string.Empty, false, Regions, new string[0], false, false);
            SelfCheckAssert.True(!d.CanInstall, "no region picked: the install stops");
            SelfCheckAssert.Equal(GameRegionFailure.NoRegionSelected, d.Failure, "failure is NoRegionSelected (old NO_GAME_REGION_SELECTED)");
        }

        private static void RegionNotSupported()
        {
            GameRegionDecision d = GameRegionPlanner.CheckInstallRegion(true, "ASIA", true, Regions, new string[0], false, false);
            SelfCheckAssert.True(!d.CanInstall, "an any-region mod with an unsupported region stops");
            SelfCheckAssert.Equal(GameRegionFailure.NotSupported, d.Failure, "failure is NotSupported (old TransferDialog.cs:871)");
        }

        private static void RegionDefaultCancelsWhenFolderMissing()
        {
            // The old message "Unable to find the game update folder for this region" (en_US.resx:1426) means: cancel when missing.
            GameRegionDecision d = GameRegionPlanner.CheckInstallRegion(true, "EUR", false, Regions, new[] { "BLES" }, false, false);
            SelfCheckAssert.True(!d.CanInstall, "default: the region folder is missing, so cancel");
            SelfCheckAssert.Equal(GameRegionFailure.NoRegionFolder, d.Failure, "failure is NoRegionFolder");
        }

        private static void RegionDefaultInstallsWhenFolderPresent()
        {
            GameRegionDecision d = GameRegionPlanner.CheckInstallRegion(true, "EUR", false, Regions, new[] { "BLES_EUR_folder" }, false, false);
            SelfCheckAssert.True(d.CanInstall, "default: the region folder is present, so install");
            SelfCheckAssert.Equal("EUR", d.Region, "the chosen region is returned");
        }

        private static void RegionLegacyCancelsWhenFolderPresent()
        {
            // Old code (TransferDialog.cs:881): cancels when a folder for the region IS found. Kept behind the flag only.
            GameRegionDecision d = GameRegionPlanner.CheckInstallRegion(true, "EUR", false, Regions, new[] { "EUR" }, false, true);
            SelfCheckAssert.True(!d.CanInstall, "legacy flag: a present folder cancels");
        }

        private static void RegionRememberOnlyWhenSettingOn()
        {
            GameRegionDecision on = GameRegionPlanner.CheckInstallRegion(true, "USA", false, Regions, new[] { "USA" }, true, false);
            GameRegionDecision off = GameRegionPlanner.CheckInstallRegion(true, "USA", false, Regions, new[] { "USA" }, false, false);
            SelfCheckAssert.True(on.RememberRegion, "RememberGameRegions on: the region is remembered (old :889-894)");
            SelfCheckAssert.True(!off.RememberRegion, "RememberGameRegions off: nothing is remembered");
        }
    }
}
#endif
