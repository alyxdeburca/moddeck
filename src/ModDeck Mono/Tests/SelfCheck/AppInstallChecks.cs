#if SELFCHECK
using System;
using System.Collections.Generic;
using ArisenStudio.Models.Database;
using ArisenStudio.Services.Extra;

namespace ArisenStudio.Tests.SelfCheck
{
    /// <summary>
    /// Offline checks for <see cref="AppInstallPlanner"/>, using canned <see cref="AppItemData"/> and
    /// <see cref="AppItemFile"/> objects. Nothing is read, written, downloaded or sent to a console.
    /// Registration: add <c>AppInstallChecks.AddTo(cases);</c> to SelfCheckRunner.Run after
    /// <c>FakeServerPs3ControlChecks.AddTo(cases);</c>, and add <c>Tests\SelfCheck\AppInstallChecks.cs</c> to the csproj.
    /// The planner needs <c>Io\SafePath.cs</c> (features-b11/safe-path-helper) in the csproj as well.
    /// </summary>
    internal static class AppInstallChecks
    {
        private const string Template = "/dev_hdd0/packages/{title_id}-{name}-{version}.pkg";
        private const string LocalFile = "local/PS3/Homebrew/Sample App/Sample Author/app1.00-7.pkg";

        public static void AddTo(List<SelfCheckCase> cases)
        {
            cases.Add(new SelfCheckCase("AppInstall.Install.UploadsOneFileToResolvedPath", InstallUploadsOneFile));
            cases.Add(new SelfCheckCase("AppInstall.Install.SlashInLocalNameIsCleaned", InstallSlashInLocalNameIsCleaned));
            cases.Add(new SelfCheckCase("AppInstall.Install.BlankAppNameRefused", InstallBlankAppName));
            cases.Add(new SelfCheckCase("AppInstall.Install.DotDotAppNameRefused", InstallDotDotAppName));
            cases.Add(new SelfCheckCase("AppInstall.Install.BlankFileNameRefused", InstallBlankFileName));
            cases.Add(new SelfCheckCase("AppInstall.Install.DotDotFileNameRefused", InstallDotDotFileName));
            cases.Add(new SelfCheckCase("AppInstall.Install.DotDotVersionRefused", InstallDotDotVersion));
            cases.Add(new SelfCheckCase("AppInstall.Install.BlankTitleIdRefused", InstallBlankTitleId));
            cases.Add(new SelfCheckCase("AppInstall.Install.SeparatorInConsoleNameRefused", InstallSeparatorInConsoleName));
            cases.Add(new SelfCheckCase("AppInstall.Install.TraversalInTemplateRefused", InstallTraversalInTemplate));
            cases.Add(new SelfCheckCase("AppInstall.Install.PlaceholderLeftRefused", InstallPlaceholderLeft));
            cases.Add(new SelfCheckCase("AppInstall.Install.RelativePathRefused", InstallRelativePath));
            cases.Add(new SelfCheckCase("AppInstall.Install.NoFileNameRefused", InstallNoFileName));
            cases.Add(new SelfCheckCase("AppInstall.Install.Ps4ProfileRefused", InstallPs4Refused));
            cases.Add(new SelfCheckCase("AppInstall.Install.LocalUsbSettingRefused", InstallLocalUsbRefused));
            cases.Add(new SelfCheckCase("AppInstall.Install.NullFileRefused", InstallNullFileRefused));
            cases.Add(new SelfCheckCase("AppInstall.Install.BlankLocalPathRefused", InstallBlankLocalPathRefused));
            cases.Add(new SelfCheckCase("AppInstall.Uninstall.DeletesResolvedFile", UninstallDeletesResolvedFile));
            cases.Add(new SelfCheckCase("AppInstall.Uninstall.GameFolderFileRestoredNotDeleted", UninstallGameFolderRestored));
            cases.Add(new SelfCheckCase("AppInstall.Uninstall.NoFileNamePlansNothing", UninstallNoFileNamePlansNothing));
            cases.Add(new SelfCheckCase("AppInstall.Uninstall.DotDotFileNameRefused", UninstallDotDotFileNameRefused));
            cases.Add(new SelfCheckCase("AppInstall.Uninstall.Ps4ProfileRefused", UninstallPs4Refused));
        }

        // ---------------------------------------------------------------- canned data

        private static AppItemData Sample(string name)
        {
            return new AppItemData
            {
                Platform = "PS3",
                Id = 7,
                CategoryId = "ps3apps",
                Name = name,
                CreatedBy = "Sample Author",
                TitleId = "BLUS30001",
                DownloadFiles = new List<AppItemFile>()
            };
        }

        private static AppItemFile SampleFile(string name, string version, string installPath)
        {
            return new AppItemFile
            {
                Name = name,
                Version = version,
                InstallPath = installPath
            };
        }

        private static void ExpectInstallRefused(AppInstallPlan plan, string what)
        {
            SelfCheckAssert.True(plan.Refusal != null, what + ": the plan should be refused");
            SelfCheckAssert.Equal(0, plan.Uploads.Count, what + ": a refused plan has no uploads");
        }

        private static void ExpectUninstallRefused(AppUninstallPlan plan, string what)
        {
            SelfCheckAssert.True(plan.Refusal != null, what + ": the plan should be refused");
            SelfCheckAssert.Equal(0, plan.DeletePaths.Count, what + ": a refused plan deletes nothing");
            SelfCheckAssert.Equal(0, plan.RestorePaths.Count, what + ": a refused plan restores nothing");
        }

        // ---------------------------------------------------------------- install

        private static void InstallUploadsOneFile()
        {
            AppInstallPlan plan = AppInstallPlanner.PlanInstall(Sample("Sample App"), SampleFile("app", "1.00", Template), LocalFile, Platform.PS3, false);

            SelfCheckAssert.True(plan.Refusal == null, "A valid PS3 install is not refused: " + plan.Refusal);
            SelfCheckAssert.Equal(1, plan.Uploads.Count, "One file is planned");
            SelfCheckAssert.Equal(LocalFile, plan.Uploads[0].LocalFile, "The local file is the one given");
            SelfCheckAssert.Equal("/dev_hdd0/packages/BLUS30001-app-1.00.pkg", plan.Uploads[0].ConsolePath, "The console path is the resolved install path");
        }

        private static void InstallSlashInLocalNameIsCleaned()
        {
            // A slash in the app name is cleaned for the local folder only (as AppItemData does); the console path is unchanged.
            AppInstallPlan plan = AppInstallPlanner.PlanInstall(Sample("Sample/App"), SampleFile("app", "1.00", Template), LocalFile, Platform.PS3, false);

            SelfCheckAssert.True(plan.Refusal == null, "A cleaned local name is accepted: " + plan.Refusal);
            SelfCheckAssert.Equal("/dev_hdd0/packages/BLUS30001-app-1.00.pkg", plan.Uploads[0].ConsolePath, "The console path does not use the app name");
        }

        private static void InstallBlankAppName()
        {
            ExpectInstallRefused(AppInstallPlanner.PlanInstall(Sample("   "), SampleFile("app", "1.00", Template), LocalFile, Platform.PS3, false), "A blank app name");
            ExpectInstallRefused(AppInstallPlanner.PlanInstall(Sample(null), SampleFile("app", "1.00", Template), LocalFile, Platform.PS3, false), "A null app name");
        }

        private static void InstallDotDotAppName()
        {
            ExpectInstallRefused(AppInstallPlanner.PlanInstall(Sample(".."), SampleFile("app", "1.00", Template), LocalFile, Platform.PS3, false), "An app named '..'");
        }

        private static void InstallBlankFileName()
        {
            ExpectInstallRefused(AppInstallPlanner.PlanInstall(Sample("Sample App"), SampleFile("", "1.00", Template), LocalFile, Platform.PS3, false), "A blank file name");
        }

        private static void InstallDotDotFileName()
        {
            ExpectInstallRefused(AppInstallPlanner.PlanInstall(Sample("Sample App"), SampleFile("..", "1.00", Template), LocalFile, Platform.PS3, false), "A file named '..'");
        }

        private static void InstallDotDotVersion()
        {
            ExpectInstallRefused(AppInstallPlanner.PlanInstall(Sample("Sample App"), SampleFile("app", "..", Template), LocalFile, Platform.PS3, false), "A version of '..'");
        }

        private static void InstallBlankTitleId()
        {
            AppItemData app = Sample("Sample App");
            app.TitleId = "  ";

            ExpectInstallRefused(AppInstallPlanner.PlanInstall(app, SampleFile("app", "1.00", Template), LocalFile, Platform.PS3, false), "A blank title id in the path");
        }

        private static void InstallSeparatorInConsoleName()
        {
            ExpectInstallRefused(AppInstallPlanner.PlanInstall(Sample("Sample App"), SampleFile("x/../../dev_hdd0/game/evil", "1.00", Template), LocalFile, Platform.PS3, false), "A file name with separators");
        }

        private static void InstallTraversalInTemplate()
        {
            ExpectInstallRefused(AppInstallPlanner.PlanInstall(Sample("Sample App"), SampleFile("app", "1.00", "/dev_hdd0/../dev_hdd0/x.pkg"), LocalFile, Platform.PS3, false), "A '..' folder in the install path");
        }

        private static void InstallPlaceholderLeft()
        {
            ExpectInstallRefused(AppInstallPlanner.PlanInstall(Sample("Sample App"), SampleFile("app", "1.00", "/dev_hdd0/{region}/x.pkg"), LocalFile, Platform.PS3, false), "A placeholder that is not filled");
        }

        private static void InstallRelativePath()
        {
            ExpectInstallRefused(AppInstallPlanner.PlanInstall(Sample("Sample App"), SampleFile("app", "1.00", "dev_hdd0/packages/x.pkg"), LocalFile, Platform.PS3, false), "A path that is not absolute");
        }

        private static void InstallNoFileName()
        {
            ExpectInstallRefused(AppInstallPlanner.PlanInstall(Sample("Sample App"), SampleFile("app", "1.00", "/dev_hdd0/packages/"), LocalFile, Platform.PS3, false), "A path with no file name");
        }

        private static void InstallPs4Refused()
        {
            ExpectInstallRefused(AppInstallPlanner.PlanInstall(Sample("Sample App"), SampleFile("app", "1.00", Template), LocalFile, Platform.PS4, false), "A PS4 profile");
        }

        private static void InstallLocalUsbRefused()
        {
            ExpectInstallRefused(AppInstallPlanner.PlanInstall(Sample("Sample App"), SampleFile("app", "1.00", Template), LocalFile, Platform.PS3, true), "The local USB setting");
        }

        private static void InstallNullFileRefused()
        {
            ExpectInstallRefused(AppInstallPlanner.PlanInstall(Sample("Sample App"), null, LocalFile, Platform.PS3, false), "No download file");
        }

        private static void InstallBlankLocalPathRefused()
        {
            ExpectInstallRefused(AppInstallPlanner.PlanInstall(Sample("Sample App"), SampleFile("app", "1.00", Template), "  ", Platform.PS3, false), "A blank local path");
        }

        // ---------------------------------------------------------------- uninstall

        private static void UninstallDeletesResolvedFile()
        {
            AppUninstallPlan plan = AppInstallPlanner.PlanUninstall(Sample("Sample App"), SampleFile("app", "1.00", Template), Platform.PS3);

            SelfCheckAssert.True(plan.Refusal == null, "A valid PS3 uninstall is not refused: " + plan.Refusal);
            SelfCheckAssert.Equal(1, plan.DeletePaths.Count, "One file is deleted");
            SelfCheckAssert.Equal("/dev_hdd0/packages/BLUS30001-app-1.00.pkg", plan.DeletePaths[0], "The deleted path is the resolved install path");
            SelfCheckAssert.Equal(0, plan.RestorePaths.Count, "Nothing is restored");
        }

        private static void UninstallGameFolderRestored()
        {
            AppUninstallPlan plan = AppInstallPlanner.PlanUninstall(Sample("Sample App"), SampleFile("EBOOT.BIN", "1.00", "/dev_hdd0/game/BLUS30001/USRDIR/EBOOT.BIN"), Platform.PS3);

            SelfCheckAssert.True(plan.Refusal == null, "A game folder file is planned: " + plan.Refusal);
            SelfCheckAssert.Equal(0, plan.DeletePaths.Count, "A game folder file is not deleted");
            SelfCheckAssert.Equal(1, plan.RestorePaths.Count, "A game folder file is put back from the backup");
        }

        private static void UninstallNoFileNamePlansNothing()
        {
            AppUninstallPlan plan = AppInstallPlanner.PlanUninstall(Sample("Sample App"), SampleFile("app", "1.00", "/dev_hdd0/packages/"), Platform.PS3);

            SelfCheckAssert.True(plan.Refusal == null, "A path with no file name is not refused on uninstall: " + plan.Refusal);
            SelfCheckAssert.Equal(0, plan.DeletePaths.Count, "Nothing is deleted");
            SelfCheckAssert.Equal(0, plan.RestorePaths.Count, "Nothing is restored");
        }

        private static void UninstallDotDotFileNameRefused()
        {
            ExpectUninstallRefused(AppInstallPlanner.PlanUninstall(Sample("Sample App"), SampleFile("..", "1.00", Template), Platform.PS3), "A file named '..' on uninstall");
        }

        private static void UninstallPs4Refused()
        {
            ExpectUninstallRefused(AppInstallPlanner.PlanUninstall(Sample("Sample App"), SampleFile("app", "1.00", Template), Platform.PS4), "A PS4 profile on uninstall");
        }
    }
}
#endif
