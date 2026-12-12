using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using ArisenStudio.Forms.Pages;

namespace ArisenStudio.Services.Extra
{
    /// <summary>
    /// Opt-in wrapper that runs <see cref="ConsolePathGuard.ProblemWith" /> on the console path of a Delete, Rename or
    /// Download before it reaches the inner service. It guards only paths built from a listed console entry (remote data),
    /// never the path the user typed into the console path box. The guard is a constructor argument: the default is off, and
    /// WebManConsoleConnection (Services/Adapters/WebManConsoleConnection.cs:87) turns it ON, per the settled rulings
    /// D-102/D-103/D-107. Round 7 (Balthus) corrected this header, which still said the guard was not constructed.
    /// Turning it on is a deviation from the old app (old MainWindow.cs:4374-4434 and :4436-4494 deleted or renamed any
    /// listed console item with no depth check); ConsolePathGuard refuses shallow paths such as "/dev_hdd0/game".
    /// Recorded as a deviation with the settled rulings as its reason.
    /// A refused call throws <see cref="ArgumentException" /> before the inner service is called. No network call is made
    /// by this class. Not compiled or run when written (no Mono on the drafting host).
    /// </summary>
    public sealed class RemoteEntryGuard : IConsoleFileService
    {
        private readonly IConsoleFileService _inner;

        /// <param name="inner">The service that does the work.</param>
        /// <param name="enabled">Whether the guard refuses problem paths. Default callers pass false.</param>
        public RemoteEntryGuard(IConsoleFileService inner, bool enabled)
        {
            if (inner == null)
            {
                throw new ArgumentNullException("inner");
            }

            _inner = inner;
            Enabled = enabled;
        }

        /// <summary>When true, Delete, Rename and Download refuse any path that ConsolePathGuard rejects.</summary>
        public bool Enabled { get; set; }

        public bool IsConnected
        {
            get { return _inner.IsConnected; }
        }

        public string PathSeparator
        {
            get { return _inner.PathSeparator; }
        }

        public IList<string> GetDrives()
        {
            return _inner.GetDrives();
        }

        public string InitialPath
        {
            get { return _inner.InitialPath; }
        }

        public bool SupportsAddToModules
        {
            get { return _inner.SupportsAddToModules; }
        }

        public bool SupportsFolderTransfer
        {
            get { return _inner.SupportsFolderTransfer; }
        }

        public Task<IList<FileManagerEntry>> ListAsync(string path)
        {
            return _inner.ListAsync(path);
        }

        public Task<bool> ExistsAsync(string consolePath, bool isDirectory)
        {
            return _inner.ExistsAsync(consolePath, isDirectory);
        }

        public Task DownloadAsync(string consolePath, bool isDirectory, string localFolder)
        {
            Check(consolePath, isDirectory);
            return _inner.DownloadAsync(consolePath, isDirectory, localFolder);
        }

        public Task UploadAsync(string localPath, bool isDirectory, string consoleFolder)
        {
            return _inner.UploadAsync(localPath, isDirectory, consoleFolder);
        }

        public Task DeleteAsync(string consolePath, bool isDirectory)
        {
            Check(consolePath, isDirectory);
            return _inner.DeleteAsync(consolePath, isDirectory);
        }

        public Task RenameAsync(string consolePath, string newName, bool isDirectory)
        {
            Check(consolePath, isDirectory);
            return _inner.RenameAsync(consolePath, newName, isDirectory);
        }

        public Task CreateFolderAsync(string consolePath)
        {
            return _inner.CreateFolderAsync(consolePath);
        }

        private void Check(string consolePath, bool isDirectory)
        {
            if (!Enabled)
            {
                return;
            }

            string problem = ConsolePathGuard.ProblemWith(consolePath, isDirectory);
            if (problem != null)
            {
                throw new ArgumentException("The console path was refused: " + problem + ".", "consolePath");
            }
        }
    }
}
