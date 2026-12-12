#if SELFCHECK
using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using ArisenStudio.Models.Database;
using ArisenStudio.Services.Adapters;
using ArisenStudio.Services.Extra;

namespace ArisenStudio.Tests.SelfCheck
{
    /// <summary>
    /// Checks for the PS4 application copy to a local USB device (Delaunay, 2026-11-28): the destination shape (old
    /// TransferDialog.cs:1869), the name and root rules, the plan, the overwrite decision, the app planner (PS4 allowed, PS3
    /// still refused) and one copy round-trip. The round-trip writes only under a fresh scratch folder beside the binary
    /// (AppDomain base directory), never under a real device, and deletes nothing.
    /// Not compiled or run when written (no Mono on the drafting host). Registration: see REQUESTS.md (Feininger).
    /// </summary>
    internal static class Ps4UsbCopyChecks
    {
        public static void AddTo(List<SelfCheckCase> cases)
        {
            cases.Add(new SelfCheckCase("Ps4Usb.Destination.OldShape", DestinationOldShape));
            cases.Add(new SelfCheckCase("Ps4Usb.Name.Rules", NameRules));
            cases.Add(new SelfCheckCase("Ps4Usb.Root.Inside", RootInside));
            cases.Add(new SelfCheckCase("Ps4Usb.Root.SiblingPrefixRefused", RootSiblingPrefixRefused));
            cases.Add(new SelfCheckCase("Ps4Usb.Plan.UnsafeNameRefused", PlanUnsafeNameRefused));
            cases.Add(new SelfCheckCase("Ps4Usb.Plan.OutsideRootRefused", PlanOutsideRootRefused));
            cases.Add(new SelfCheckCase("Ps4Usb.Plan.ExistsFlags", PlanExistsFlags));
            cases.Add(new SelfCheckCase("Ps4Usb.Plan.EmptyRefused", PlanEmptyRefused));
            cases.Add(new SelfCheckCase("Ps4Usb.Overwrite.Rules", OverwriteRules));
            cases.Add(new SelfCheckCase("Ps4Usb.Ps4Application.ByPlatformText", Ps4ApplicationByPlatformText));
            cases.Add(new SelfCheckCase("Ps4Usb.Planner.Ps4LocalUsbAllowed", PlannerPs4LocalUsbAllowed));
            cases.Add(new SelfCheckCase("Ps4Usb.Planner.Ps3LocalUsbStillRefused", PlannerPs3LocalUsbRefused));
            cases.Add(new SelfCheckCase("Ps4Usb.Copy.NewThenKeepThenOverwrite", CopyNewThenKeepThenOverwrite));
            cases.Add(new SelfCheckCase("Ps4Usb.Cleanup.RefusesOutsideDownloads", CleanupRefusesOutsideDownloads));
            cases.Add(new SelfCheckCase("Ps4Usb.Cleanup.RefusesRootAndTraversal", CleanupRefusesRootAndTraversal));
            cases.Add(new SelfCheckCase("Ps4Usb.Cleanup.AllowsFolderInsideDownloads", CleanupAllowsFolderInsideDownloads));
            cases.Add(new SelfCheckCase("Ps4Usb.Verify.SizesMatchOnly", VerifySizesMatchOnly));
        }

        private const string Root = "/media/usb";

        private static void DestinationOldShape()
        {
            string destination = Ps4UsbCopyRules.DestinationFolder(Root, "Games", "Sample App");
            SelfCheckAssert.True(destination.Replace('\\', '/').EndsWith("PS4/Homebrew/Games/Sample App/", StringComparison.Ordinal),
                "the destination is root/PS4/Homebrew/<category>/<application>/ (old TransferDialog.cs:1869)");
            SelfCheckAssert.True(destination.StartsWith(Root, StringComparison.Ordinal), "the destination starts with the chosen root");
        }

        private static void NameRules()
        {
            SelfCheckAssert.True(Ps4UsbCopyRules.IsSafeFileName("app.pkg"), "a plain file name is safe");
            SelfCheckAssert.True(!Ps4UsbCopyRules.IsSafeFileName(".."), "'..' is refused");
            SelfCheckAssert.True(!Ps4UsbCopyRules.IsSafeFileName("."), "'.' is refused");
            SelfCheckAssert.True(!Ps4UsbCopyRules.IsSafeFileName("a/b"), "a slash is refused");
            SelfCheckAssert.True(!Ps4UsbCopyRules.IsSafeFileName("a\\b"), "a backslash is refused");
            SelfCheckAssert.True(!Ps4UsbCopyRules.IsSafeFileName("C:x"), "a colon is refused");
            SelfCheckAssert.True(!Ps4UsbCopyRules.IsSafeFileName(string.Empty), "an empty name is refused");
            SelfCheckAssert.True(!Ps4UsbCopyRules.IsSafeFileName(null), "a null name is refused");
        }

        private static void RootInside()
        {
            SelfCheckAssert.True(Ps4UsbCopyRules.IsInsideRoot(Root, "/media/usb/PS4/Homebrew/Games/App/"), "a folder under the root is inside");
            SelfCheckAssert.True(!Ps4UsbCopyRules.IsInsideRoot(Root, "/media/usb/../etc/app"), "'..' that climbs out is refused");
            SelfCheckAssert.True(!Ps4UsbCopyRules.IsInsideRoot(Root, "/media/other/app"), "a folder on another device is refused");
            SelfCheckAssert.True(!Ps4UsbCopyRules.IsInsideRoot(string.Empty, "/media/usb/app"), "an empty root is refused");
        }

        private static void RootSiblingPrefixRefused()
        {
            SelfCheckAssert.True(!Ps4UsbCopyRules.IsInsideRoot(Root, "/media/usb2/PS4/app"), "/media/usb2 is not inside /media/usb (prefix trap)");
        }

        private static void PlanUnsafeNameRefused()
        {
            string problem;
            string destination = Root + "/PS4/Homebrew/Games/App/";
            IList<Ps4UsbCopyItem> plan = Ps4UsbCopyRules.BuildPlan(Root, destination, new[] { "/local/..", "/local/ok.pkg" }, p => false, out problem);

            SelfCheckAssert.True(problem != null, "an unsafe local name refuses the whole plan");
            SelfCheckAssert.Equal(0, plan.Count, "a refused plan has no items");
        }

        private static void PlanOutsideRootRefused()
        {
            string problem;
            IList<Ps4UsbCopyItem> plan = Ps4UsbCopyRules.BuildPlan(Root, "/elsewhere/PS4/app/", new[] { "/local/app.pkg" }, p => false, out problem);

            SelfCheckAssert.True(problem != null, "a destination outside the root is refused");
            SelfCheckAssert.Equal(0, plan.Count, "a refused plan has no items");
        }

        private static void PlanExistsFlags()
        {
            string problem;
            string destination = Root + "/PS4/Homebrew/Games/App/";
            IList<Ps4UsbCopyItem> plan = Ps4UsbCopyRules.BuildPlan(Root, destination, new[] { "/local/a.pkg", "/local/b.pkg" },
                p => p.EndsWith("a.pkg", StringComparison.Ordinal), out problem);

            SelfCheckAssert.True(problem == null, "a valid plan has no problem");
            SelfCheckAssert.Equal(2, plan.Count, "two files are planned");
            SelfCheckAssert.True(plan[0].Exists, "a.pkg exists in the destination");
            SelfCheckAssert.True(!plan[1].Exists, "b.pkg is new");
            SelfCheckAssert.True(Ps4UsbCopyRules.AnyExisting(plan), "AnyExisting is true when one file exists");
        }

        private static void PlanEmptyRefused()
        {
            string problem;
            IList<Ps4UsbCopyItem> plan = Ps4UsbCopyRules.BuildPlan(Root, Root + "/PS4/app/", new string[0], p => false, out problem);

            SelfCheckAssert.True(problem != null, "no files to copy is a refusal");
            SelfCheckAssert.Equal(0, plan.Count, "no items");
        }

        private static void OverwriteRules()
        {
            SelfCheckAssert.True(Ps4UsbCopyRules.ShouldCopy(false, false), "a new file is always copied");
            SelfCheckAssert.True(Ps4UsbCopyRules.ShouldCopy(false, true), "a new file is copied when overwrite is allowed too");
            SelfCheckAssert.True(!Ps4UsbCopyRules.ShouldCopy(true, false), "an existing file is kept when the user did not say yes");
            SelfCheckAssert.True(Ps4UsbCopyRules.ShouldCopy(true, true), "an existing file is replaced only after a yes");
            SelfCheckAssert.True(!Ps4UsbCopyRules.AnyExisting(null), "no plan means nothing exists");
        }

        private static void Ps4ApplicationByPlatformText()
        {
            SelfCheckAssert.True(Ps4UsbCopyRules.IsPs4Application(new AppItemData { Platform = "PS4" }), "PS4 text is a PS4 application");
            SelfCheckAssert.True(Ps4UsbCopyRules.IsPs4Application(new AppItemData { Platform = " ps4 " }), "the check ignores case and spaces");
            SelfCheckAssert.True(!Ps4UsbCopyRules.IsPs4Application(new AppItemData { Platform = "PS3" }), "a PS3 application is not a PS4 application");
            SelfCheckAssert.True(!Ps4UsbCopyRules.IsPs4Application(null), "no application is not a PS4 application");
        }

        private static AppItemData SampleApp(string platform)
        {
            return new AppItemData { Platform = platform, Id = 7, CategoryId = "apps", Name = "Sample App", CreatedBy = "Author", Version = "1.00" };
        }

        private static void PlannerPs4LocalUsbAllowed()
        {
            AppInstallPlan plan = AppInstallPlanner.PlanInstall(SampleApp("PS4"), new AppItemFile { Name = "app", Version = "1.00" },
                "local/app.pkg", Platform.PS4, true);

            SelfCheckAssert.True(plan.IsValid, "a PS4 local USB copy is no longer refused");
            SelfCheckAssert.True(plan.LocalUsbCopy, "the plan is marked as a local USB copy");
            SelfCheckAssert.Equal(0, plan.Uploads.Count, "nothing is uploaded to a console for the local copy");
        }

        private static void PlannerPs3LocalUsbRefused()
        {
            AppInstallPlan plan = AppInstallPlanner.PlanInstall(SampleApp("PS3"), new AppItemFile { Name = "app", Version = "1.00" },
                "local/app.pkg", Platform.PS3, true);

            SelfCheckAssert.True(!plan.IsValid, "a PS3 local USB install is still refused (no picker for PS3 apps)");
        }

        private static void CleanupRefusesOutsideDownloads()
        {
            const string downloads = "/srv/ArisenDownloads";

            SelfCheckAssert.True(!Ps4UsbCopyRules.CanDeleteDownloadFolder(downloads, "/srv/other/app"), "a folder outside the downloads folder is refused");
            SelfCheckAssert.True(!Ps4UsbCopyRules.CanDeleteDownloadFolder(downloads, "/srv"), "a parent of the downloads folder is refused");
            SelfCheckAssert.True(!Ps4UsbCopyRules.CanDeleteDownloadFolder(downloads, "/"), "the file system root is refused");
            SelfCheckAssert.True(!Ps4UsbCopyRules.CanDeleteArchiveFile(downloads, "/srv/other/app.zip", "/srv/other/app.zip"), "an archive outside the downloads folder is refused");
            SelfCheckAssert.True(!Ps4UsbCopyRules.CanDeleteArchiveFile(downloads, string.Empty, "/srv/ArisenDownloads/app.zip"), "an empty archive path is refused");
            SelfCheckAssert.True(!Ps4UsbCopyRules.CanDeleteArchiveFile(string.Empty, "/srv/ArisenDownloads/app.zip", "/srv/ArisenDownloads/app.zip"), "an empty downloads root refuses everything");
        }

        private static void CleanupRefusesRootAndTraversal()
        {
            const string downloads = "/srv/ArisenDownloads";

            SelfCheckAssert.True(!Ps4UsbCopyRules.CanDeleteDownloadFolder(downloads, downloads), "the downloads folder itself is refused");
            SelfCheckAssert.True(!Ps4UsbCopyRules.CanDeleteDownloadFolder(downloads, downloads + "/../x"), "'..' that climbs out is refused");
            SelfCheckAssert.True(!Ps4UsbCopyRules.CanDeleteArchiveFile(downloads, downloads + "/../app.zip", downloads + "/../app.zip"), "an archive reached by '..' is refused");
            SelfCheckAssert.True(!Ps4UsbCopyRules.CanDeleteArchiveFile(downloads, downloads + "/x/..", downloads + "/x/.."), "an archive whose name is '..' is refused");
            SelfCheckAssert.True(!Ps4UsbCopyRules.CanDeleteArchiveFile(downloads, downloads, downloads), "the downloads folder is not an archive file");
        }

        private static void CleanupAllowsFolderInsideDownloads()
        {
            string downloads = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "selfcheck-scratch", Guid.NewGuid().ToString("N"), "Downloads");
            string folder = Path.Combine(downloads, "Apps", "Sample App");
            string archive = Path.Combine(downloads, "Apps", "Sample App", "app.zip");
            _ = Directory.CreateDirectory(folder);
            File.WriteAllText(archive, "archive");

            SelfCheckAssert.True(Ps4UsbCopyRules.CanDeleteDownloadFolder(downloads, folder), "a folder inside the downloads folder may be deleted");
            SelfCheckAssert.True(Ps4UsbCopyRules.CanDeleteArchiveFile(downloads, archive, archive), "the recorded archive inside the downloads folder may be deleted");
            SelfCheckAssert.True(!Ps4UsbCopyRules.CanDeleteArchiveFile(downloads, Path.Combine(downloads, "Apps", "Other", "other.zip"), archive), "another file in a subfolder is refused when it is not the recorded archive");
        }

        private static void VerifySizesMatchOnly()
        {
            string scratch = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "selfcheck-scratch", Guid.NewGuid().ToString("N"));
            string source = Path.Combine(scratch, "src.pkg");
            string copy = Path.Combine(scratch, "dst.pkg");
            string missing = Path.Combine(scratch, "missing.pkg");
            _ = Directory.CreateDirectory(scratch);
            File.WriteAllText(source, "same length");
            File.Copy(source, copy, false);

            List<Ps4UsbCopyItem> good = new List<Ps4UsbCopyItem> { new Ps4UsbCopyItem { Source = source, Destination = copy } };
            SelfCheckAssert.True(Ps4UsbCopier.VerifyCopies(good), "a copy with the same size verifies");

            File.WriteAllText(copy, "short");
            SelfCheckAssert.True(!Ps4UsbCopier.VerifyCopies(good), "a copy with a different size does not verify");

            List<Ps4UsbCopyItem> absent = new List<Ps4UsbCopyItem> { new Ps4UsbCopyItem { Source = source, Destination = missing } };
            SelfCheckAssert.True(!Ps4UsbCopier.VerifyCopies(absent), "a missing copy does not verify");
            SelfCheckAssert.True(!Ps4UsbCopier.VerifyCopies(new List<Ps4UsbCopyItem>()), "an empty plan does not verify");
        }

        private static void CopyNewThenKeepThenOverwrite()
        {
            string scratch = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "selfcheck-scratch", Guid.NewGuid().ToString("N"));
            string source = Path.Combine(scratch, "local");
            string device = Path.Combine(scratch, "usb");
            string destination = Path.Combine(device, "PS4", "Homebrew", "Games", "App");

            _ = Directory.CreateDirectory(source);
            File.WriteAllText(Path.Combine(source, "one.pkg"), "first");
            File.WriteAllText(Path.Combine(source, "two.pkg"), "second");

            string[] files = { Path.Combine(source, "one.pkg"), Path.Combine(source, "two.pkg") };

            string problem;
            IList<Ps4UsbCopyItem> plan = Ps4UsbCopyRules.BuildPlan(device, destination, files, File.Exists, out problem);
            SelfCheckAssert.True(problem == null, "the scratch plan is valid");

            Ps4UsbCopyResult first = Ps4UsbCopier.Copy(plan, destination, false, null, CancellationToken.None);
            SelfCheckAssert.Equal(2, first.Copied, "two new files are copied");
            SelfCheckAssert.True(File.Exists(Path.Combine(destination, "one.pkg")), "one.pkg is in the destination");

            // Second run: the files exist now. Without a yes they are kept, and their content does not change.
            File.WriteAllText(Path.Combine(source, "one.pkg"), "changed");
            IList<Ps4UsbCopyItem> again = Ps4UsbCopyRules.BuildPlan(device, destination, files, File.Exists, out problem);
            SelfCheckAssert.True(Ps4UsbCopyRules.AnyExisting(again), "the second plan sees the existing files");

            Ps4UsbCopyResult kept = Ps4UsbCopier.Copy(again, destination, false, null, CancellationToken.None);
            SelfCheckAssert.Equal(2, kept.Skipped, "without a yes both existing files are kept");
            SelfCheckAssert.Equal("first", File.ReadAllText(Path.Combine(destination, "one.pkg")), "a kept file is not changed");

            // With a yes the existing files are replaced.
            Ps4UsbCopyResult replaced = Ps4UsbCopier.Copy(again, destination, true, null, CancellationToken.None);
            SelfCheckAssert.Equal(2, replaced.Copied, "with a yes both files are replaced");
            SelfCheckAssert.Equal("changed", File.ReadAllText(Path.Combine(destination, "one.pkg")), "the replaced file has the new content");
        }
    }
}
#endif
