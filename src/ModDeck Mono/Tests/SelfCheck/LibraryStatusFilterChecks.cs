#if SELFCHECK
using System;
using System.Collections.Generic;
using ArisenStudio.Forms.Pages.Library;

namespace ArisenStudio.Tests.SelfCheck
{
    /// <summary>
    /// Offline checks for LibraryStatusFilter.Matches (Forms/Pages/Library/LibrarySupport.cs), the Status drop-down rule of the old
    /// filters (MainWindow.cs:6170-6200): "Downloaded" selects every downloaded item, installed or not; "Not installed" selects every
    /// item that is not installed. Pure: no controls. Not compiled or run when written.
    /// Registration: <c>LibraryStatusFilterChecks.AddTo(cases);</c> in SelfCheckRunner.Run, and
    /// <c>Tests\SelfCheck\LibraryStatusFilterChecks.cs</c> as a Compile line in the csproj (see REQUESTS.md, Bonnard).
    /// </summary>
    internal static class LibraryStatusFilterChecks
    {
        public static void AddTo(List<SelfCheckCase> cases)
        {
            cases.Add(new SelfCheckCase("LibraryStatusFilter.DownloadedIncludesInstalled", DownloadedIncludesInstalled));
            cases.Add(new SelfCheckCase("LibraryStatusFilter.DownloadedOnly", DownloadedOnly));
            cases.Add(new SelfCheckCase("LibraryStatusFilter.DownloadedExcludesNotDownloaded", DownloadedExcludesNotDownloaded));
            cases.Add(new SelfCheckCase("LibraryStatusFilter.NotInstalledIncludesDownloaded", NotInstalledIncludesDownloaded));
            cases.Add(new SelfCheckCase("LibraryStatusFilter.NotInstalledExcludesInstalled", NotInstalledExcludesInstalled));
            cases.Add(new SelfCheckCase("LibraryStatusFilter.InstalledOnly", InstalledOnly));
            cases.Add(new SelfCheckCase("LibraryStatusFilter.EmptyChoiceSelectsAll", EmptyChoiceSelectsAll));
            cases.Add(new SelfCheckCase("LibraryStatusFilter.OtherChoiceIsEqualityIgnoringCase", OtherChoiceIsEqualityIgnoringCase));
        }

        private static void DownloadedIncludesInstalled()
        {
            SelfCheckAssert.Equal("True", LibraryStatusFilter.Matches(LibraryStatus.Installed, true, LibraryStatus.Downloaded).ToString(), "installed and downloaded counts as downloaded");
        }

        private static void DownloadedOnly()
        {
            SelfCheckAssert.Equal("True", LibraryStatusFilter.Matches(LibraryStatus.Downloaded, true, LibraryStatus.Downloaded).ToString(), "downloaded, not installed");
        }

        private static void DownloadedExcludesNotDownloaded()
        {
            SelfCheckAssert.Equal("False", LibraryStatusFilter.Matches(LibraryStatus.NotInstalled, false, LibraryStatus.Downloaded).ToString(), "not downloaded is left out");
        }

        private static void NotInstalledIncludesDownloaded()
        {
            SelfCheckAssert.Equal("True", LibraryStatusFilter.Matches(LibraryStatus.Downloaded, true, LibraryStatus.NotInstalled).ToString(), "downloaded but not installed is not installed");
        }

        private static void NotInstalledExcludesInstalled()
        {
            SelfCheckAssert.Equal("False", LibraryStatusFilter.Matches(LibraryStatus.Installed, true, LibraryStatus.NotInstalled).ToString(), "installed is left out");
        }

        private static void InstalledOnly()
        {
            SelfCheckAssert.Equal("True", LibraryStatusFilter.Matches(LibraryStatus.Installed, false, LibraryStatus.Installed).ToString(), "installed passes");
            SelfCheckAssert.Equal("False", LibraryStatusFilter.Matches(LibraryStatus.Downloaded, true, LibraryStatus.Installed).ToString(), "downloaded only is left out");
        }

        private static void EmptyChoiceSelectsAll()
        {
            SelfCheckAssert.Equal("True", LibraryStatusFilter.Matches(LibraryStatus.NotInstalled, false, null).ToString(), "null choice selects everything");
            SelfCheckAssert.Equal("True", LibraryStatusFilter.Matches(LibraryStatus.NotInstalled, false, string.Empty).ToString(), "empty choice selects everything");
        }

        private static void OtherChoiceIsEqualityIgnoringCase()
        {
            SelfCheckAssert.Equal("True", LibraryStatusFilter.Matches("Downloading...", false, "downloading...").ToString(), "other text compares ignoring case");
            // "Uninstalling..." is not one of the rule's own choices, so it reaches the equality branch. (A check with "Installed"
            // would pass by the Installed rule, not by equality.)
            SelfCheckAssert.Equal("False", LibraryStatusFilter.Matches("Downloading...", false, "Uninstalling...").ToString(), "different text is left out");
        }
    }
}
#endif
