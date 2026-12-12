#if SELFCHECK
using System;
using System.Collections.Generic;
using ArisenStudio.Forms.Pages.Library;

namespace ArisenStudio.Tests.SelfCheck
{
    /// <summary>
    /// Offline checks for LibraryTransferStatus (Forms/Pages/Library/LibrarySupport.cs): the texts a library row shows during and
    /// after a download, install or uninstall (old UpdateModsRowStatus*, MainWindow.cs:10155-10196). Pure: no controls, no network.
    /// Registration: <c>LibraryTransferStatusChecks.AddTo(cases);</c> in SelfCheckRunner.Run, and the Compile line in the csproj.
    /// </summary>
    internal static class LibraryTransferStatusChecks
    {
        public static void AddTo(List<SelfCheckCase> cases)
        {
            cases.Add(new SelfCheckCase("LibraryTransferStatus.Progress.Download", ProgressDownload));
            cases.Add(new SelfCheckCase("LibraryTransferStatus.Progress.Install", ProgressInstall));
            cases.Add(new SelfCheckCase("LibraryTransferStatus.Progress.Uninstall", ProgressUninstall));
            cases.Add(new SelfCheckCase("LibraryTransferStatus.Done.Download", DoneDownload));
            cases.Add(new SelfCheckCase("LibraryTransferStatus.Done.Install", DoneInstall));
            cases.Add(new SelfCheckCase("LibraryTransferStatus.Done.Uninstall", DoneUninstall));
        }

        private static void ProgressDownload()
        {
            // Old DOWNLOADING: "Downloading..." in the port's status texts.
            SelfCheckAssert.Equal("Downloading...", LibraryTransferStatus.Progress(null), "download shows Downloading...");
        }

        private static void ProgressInstall()
        {
            // Old INSTALLING: "Installing...".
            SelfCheckAssert.Equal("Installing...", LibraryTransferStatus.Progress(true), "install shows Installing...");
        }

        private static void ProgressUninstall()
        {
            // Old UNINSTALLING: "Uninstalling...".
            SelfCheckAssert.Equal("Uninstalling...", LibraryTransferStatus.Progress(false), "uninstall shows Uninstalling...");
        }

        private static void DoneDownload()
        {
            // Old LABEL_DOWNLOADED: "Downloaded".
            SelfCheckAssert.Equal("Downloaded", LibraryTransferStatus.Done(null), "a finished download shows Downloaded");
        }

        private static void DoneInstall()
        {
            // Old LABEL_INSTALLED: "Installed".
            SelfCheckAssert.Equal("Installed", LibraryTransferStatus.Done(true), "a finished install shows Installed");
        }

        private static void DoneUninstall()
        {
            // The stored value is "Not installed" (LibraryStatus.NotInstalled); the grid shows "Not Installed" (LABEL_NOT_INSTALLED, LibraryStatusText).
            SelfCheckAssert.Equal("Not installed", LibraryTransferStatus.Done(false), "a finished uninstall shows Not installed");
        }
    }
}
#endif
