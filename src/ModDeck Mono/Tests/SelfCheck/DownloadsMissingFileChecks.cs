#if SELFCHECK
using System;
using System.Collections.Generic;
using ArisenStudio.Services.Adapters;

namespace ArisenStudio.Tests.SelfCheck
{
    /// <summary>Self-checks of the missing-file mark in the Downloads list (old FILE_MISSING text), see DownloadsDataSource.MarkMissing.</summary>
    internal static class DownloadsMissingFileChecks
    {
        /// <summary>Registers the pure self-checks of the missing-file mark.</summary>
        public static void AddTo(List<SelfCheckCase> cases)
        {
            cases.Add(new SelfCheckCase("Downloads.MissingFile.UsesOldText", UsesOldText));
            cases.Add(new SelfCheckCase("Downloads.MissingFile.KeepsName", KeepsName));
            cases.Add(new SelfCheckCase("Downloads.Region.ModRowEmptyStaysEmpty", ModRowEmptyStaysEmpty));
            cases.Add(new SelfCheckCase("Downloads.Region.PackageRowEmptyIsNA", PackageRowEmptyIsNA));
            cases.Add(new SelfCheckCase("Downloads.Region.StoredRegionKept", StoredRegionKept));
        }

        // Old MainWindow.cs LoadDownloads: a mod row shows the stored region (empty stays empty); a package row shows "n/a".
        private static void ModRowEmptyStaysEmpty()
        {
            SelfCheckAssert.Equal(string.Empty, DownloadsDataSource.RegionText(false, string.Empty), "a mod row with no region shows nothing");
            SelfCheckAssert.Equal(string.Empty, DownloadsDataSource.RegionText(false, null), "a null region on a mod row shows nothing");
        }

        private static void PackageRowEmptyIsNA()
        {
            SelfCheckAssert.Equal("n/a", DownloadsDataSource.RegionText(true, string.Empty), "a package row with no region shows n/a");
        }

        private static void StoredRegionKept()
        {
            SelfCheckAssert.Equal("PAL", DownloadsDataSource.RegionText(false, "PAL"), "a stored region is shown as it is (mod row)");
            SelfCheckAssert.Equal("NTSC", DownloadsDataSource.RegionText(true, "NTSC"), "a stored region is shown as it is (package row)");
        }

        // The old grid wrote "{name} ({FILE_MISSING})" and en_US FILE_MISSING is "File Missing" (MainWindow.cs:2262-2272).
        private static void UsesOldText()
        {
            SelfCheckAssert.Equal("sample.zip (File Missing)", DownloadsDataSource.MarkMissing("sample.zip"), "the missing mark must be the old en_US text");
        }

        private static void KeepsName()
        {
            SelfCheckAssert.Equal("a b.rar (File Missing)", DownloadsDataSource.MarkMissing("a b.rar"), "the name must be kept in front of the mark");
        }
    }
}
#endif
