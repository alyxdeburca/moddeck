#if SELFCHECK
using System;
using System.Collections.Generic;
using System.IO;
using ArisenStudio.Localization;
using ArisenStudio.Services.Extra;

namespace ArisenStudio.Tests.SelfCheck
{
    /// <summary>
    /// Self-checks for the Downloads page's Delete All command (old MainWindow.cs:2074-2086). The Plan checks are string
    /// work only and create nothing. The Execute checks create their own folder under the system temp folder, check
    /// that the folder is gone at the end, and never touch the real downloads folder. Not compiled or run when written
    /// (no Mono on the drafting host).
    /// Registration: add <c>DownloadsDeleteAllChecks.AddTo(cases);</c> to SelfCheckRunner.Run after IntegrationChecks.AddTo,
    /// and add <c>Tests\SelfCheck\DownloadsDeleteAllChecks.cs</c> to the csproj.
    /// </summary>
    internal static class DownloadsDeleteAllChecks
    {
        public static void AddTo(List<SelfCheckCase> cases)
        {
            cases.Add(new SelfCheckCase("DownloadsDeleteAll.Plan.ZipOnlyAnyCase", PlanZipOnlyAnyCase));
            cases.Add(new SelfCheckCase("DownloadsDeleteAll.Plan.NestedFilesInside", PlanNestedFilesInside));
            cases.Add(new SelfCheckCase("DownloadsDeleteAll.Plan.RefusesOutsideRoot", PlanRefusesOutsideRoot));
            cases.Add(new SelfCheckCase("DownloadsDeleteAll.Plan.SiblingPrefixRefused", PlanSiblingPrefixRefused));
            cases.Add(new SelfCheckCase("DownloadsDeleteAll.Plan.EmptyRootRefusesZips", PlanEmptyRootRefusesZips));
            cases.Add(new SelfCheckCase("DownloadsDeleteAll.Plan.NullAndBlankCandidates", PlanNullAndBlankCandidates));
            cases.Add(new SelfCheckCase("DownloadsDeleteAll.Execute.DeletesOnlyZipsRecursively", ExecuteDeletesOnlyZips));
            cases.Add(new SelfCheckCase("DownloadsDeleteAll.Execute.MissingFolderIsEmpty", ExecuteMissingFolderIsEmpty));
            cases.Add(new SelfCheckCase("DownloadsDeleteAll.Text.ConfirmStringsMatchOld", TextMatchesOld));
        }

        // A root that nothing has to exist under: Plan is string work only.
        private static string PlanRoot()
        {
            return Path.Combine(Path.GetTempPath(), "arisen-dda-plan-root");
        }

        private static void PlanZipOnlyAnyCase()
        {
            string root = PlanRoot();
            DownloadsDeleteAllPlan plan = DownloadsDeleteAllPlanner.Plan(root, new[]
            {
                Path.Combine(root, "a.zip"),
                Path.Combine(root, "B.ZIP"),
                Path.Combine(root, "c.txt"),
                Path.Combine(root, "d.zip.bak"),
                Path.Combine(root, "e.rar")
            });

            SelfCheckAssert.Equal(2, plan.ToDelete.Count, "zip count (a.zip and B.ZIP only)");
            SelfCheckAssert.Equal(0, plan.Refused.Count, "nothing refused inside the root");
            SelfCheckAssert.True(plan.ToDelete[0].EndsWith("a.zip", StringComparison.Ordinal), "first planned file is a.zip");
            SelfCheckAssert.True(plan.ToDelete[1].EndsWith("B.ZIP", StringComparison.Ordinal), "second planned file is B.ZIP");
        }

        private static void PlanNestedFilesInside()
        {
            string root = PlanRoot();
            DownloadsDeleteAllPlan plan = DownloadsDeleteAllPlanner.Plan(root, new[]
            {
                Path.Combine(root, "sub", "deep", "x.zip")
            });

            SelfCheckAssert.Equal(1, plan.ToDelete.Count, "a zip in a subfolder is planned (old code used AllDirectories)");
        }

        private static void PlanRefusesOutsideRoot()
        {
            string root = PlanRoot();
            DownloadsDeleteAllPlan plan = DownloadsDeleteAllPlanner.Plan(root, new[]
            {
                Path.Combine(root, "..", "outside.zip")
            });

            SelfCheckAssert.Equal(0, plan.ToDelete.Count, "nothing planned for a path that leaves the root");
            SelfCheckAssert.Equal(1, plan.Refused.Count, "the escaping zip is refused");
        }

        private static void PlanSiblingPrefixRefused()
        {
            string root = PlanRoot();
            string sibling = Path.Combine(root + "-other", "x.zip");
            DownloadsDeleteAllPlan plan = DownloadsDeleteAllPlanner.Plan(root, new[] { sibling });

            SelfCheckAssert.Equal(0, plan.ToDelete.Count, "a sibling folder whose name starts with the root is not inside it");
            SelfCheckAssert.Equal(1, plan.Refused.Count, "the sibling zip is refused");
        }

        private static void PlanEmptyRootRefusesZips()
        {
            DownloadsDeleteAllPlan plan = DownloadsDeleteAllPlanner.Plan(string.Empty, new[]
            {
                Path.Combine(PlanRoot(), "a.zip")
            });

            SelfCheckAssert.Equal(0, plan.ToDelete.Count, "an empty root plans nothing");
            SelfCheckAssert.Equal(1, plan.Refused.Count, "an empty root refuses the zip");
        }

        private static void PlanNullAndBlankCandidates()
        {
            DownloadsDeleteAllPlan none = DownloadsDeleteAllPlanner.Plan(PlanRoot(), null);
            SelfCheckAssert.Equal(0, none.ToDelete.Count, "null list gives an empty plan");

            DownloadsDeleteAllPlan blanks = DownloadsDeleteAllPlanner.Plan(PlanRoot(), new[] { null, string.Empty });
            SelfCheckAssert.Equal(0, blanks.ToDelete.Count, "null and blank entries are skipped");
            SelfCheckAssert.Equal(0, blanks.Refused.Count, "null and blank entries are not refused either");
        }

        private static void ExecuteDeletesOnlyZips()
        {
            string temp = Path.Combine(Path.GetTempPath(), "arisen-dda-" + Guid.NewGuid().ToString("N"));
            try
            {
                string sub = Path.Combine(temp, "sub");
                Directory.CreateDirectory(sub);
                File.WriteAllText(Path.Combine(temp, "a.zip"), "x");
                File.WriteAllText(Path.Combine(temp, "B.ZIP"), "x");
                File.WriteAllText(Path.Combine(sub, "c.zip"), "x");
                File.WriteAllText(Path.Combine(temp, "keep.txt"), "x");
                File.WriteAllText(Path.Combine(sub, "keep.dat"), "x");

                DownloadsDeleteAllResult result = DownloadsDeleteAllPlanner.Execute(temp);

                SelfCheckAssert.True(result.ListError == null, "listing the temp folder should not fail");
                SelfCheckAssert.Equal(3, result.Deleted.Count, "deleted file count");
                SelfCheckAssert.Equal(0, result.Failed.Count, "failed file count");
                SelfCheckAssert.True(!File.Exists(Path.Combine(temp, "a.zip")), "a.zip should be gone");
                SelfCheckAssert.True(!File.Exists(Path.Combine(temp, "B.ZIP")), "B.ZIP should be gone");
                SelfCheckAssert.True(!File.Exists(Path.Combine(sub, "c.zip")), "sub/c.zip should be gone");
                SelfCheckAssert.True(File.Exists(Path.Combine(temp, "keep.txt")), "keep.txt must stay");
                SelfCheckAssert.True(File.Exists(Path.Combine(sub, "keep.dat")), "sub/keep.dat must stay");
                SelfCheckAssert.True(Directory.Exists(temp), "the root folder itself must stay");
            }
            finally
            {
                if (Directory.Exists(temp))
                {
                    Directory.Delete(temp, true);
                }
            }
        }

        private static void ExecuteMissingFolderIsEmpty()
        {
            string missing = Path.Combine(Path.GetTempPath(), "arisen-dda-missing-" + Guid.NewGuid().ToString("N"));

            DownloadsDeleteAllResult result = DownloadsDeleteAllPlanner.Execute(missing);

            SelfCheckAssert.True(result.ListError == null, "a folder that does not exist is not a listing error");
            SelfCheckAssert.Equal(0, result.Deleted.Count, "nothing deleted from a missing folder");
            SelfCheckAssert.True(!Directory.Exists(missing), "Execute must not create the folder");
        }

        private static void TextMatchesOld()
        {
            // Values copied from the old en_US.resx (CONFIRM_DELETE_ALL, CONFIRM_DELETE_ALL_ITEMS, LABEL_DELETE_ALL).
            SelfCheckAssert.Equal("Confirm Delete All", Lookup("CONFIRM_DELETE_ALL"), "confirm caption");
            SelfCheckAssert.Equal("Do you really want to delete all of these items?", Lookup("CONFIRM_DELETE_ALL_ITEMS"), "confirm message");
            SelfCheckAssert.Equal("Delete All", Lookup("LABEL_DELETE_ALL"), "button text");
        }

        private static string Lookup(string key)
        {
            string value;
            return EnglishKeyTable.DefinedInEnUs.TryGetValue(key, out value) ? value : null;
        }
    }
}
#endif
