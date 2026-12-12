using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using ArisenStudio.Io;
using ArisenStudio.Models.Database;
using ArisenStudio.Services.Transfers;

namespace ArisenStudio.Services.Adapters
{
    /// <summary>
    /// One planned file of the PS4 application copy to a local USB device: the local file and the new file it would become.
    /// <see cref="Exists"/> is true when the destination already has a file with that name.
    /// </summary>
    public sealed class Ps4UsbCopyItem
    {
        public string Source { get; set; }

        public string Destination { get; set; }

        public bool Exists { get; set; }
    }

    /// <summary>
    /// The copy failed on one file. <see cref="FileName"/> is the file that was being copied.
    /// </summary>
    public sealed class Ps4UsbCopyException : Exception
    {
        public Ps4UsbCopyException(string fileName, Exception inner)
            : base("The file could not be copied: " + fileName + (inner == null ? string.Empty : " (" + inner.Message + ")"), inner)
        {
            FileName = fileName;
        }

        public string FileName { get; private set; }
    }

    public sealed class Ps4UsbCopyResult
    {
        public int Copied { get; set; }

        public int Skipped { get; set; }
    }

    /// <summary>
    /// Rules of the PS4 application copy to a local USB device (old TransferDialog.cs:1869: the folder
    /// <c>{device}PS4\Homebrew\{category}\{application}\</c>, the files copied flat into it). Pure: no file is read or
    /// written here, so the rules can be checked without a device (Tests/SelfCheck/Ps4UsbCopyChecks.cs).
    /// The rules, in short: the destination must be inside the device the user picked; every file name must be one plain
    /// name; an existing file is never replaced without the user's yes; nothing is deleted or moved.
    /// </summary>
    public static class Ps4UsbCopyRules
    {
        /// <summary>The kind folder of the PS4 homebrew on a USB device (old code: "PS4\Homebrew").</summary>
        public const string KindFolder = "PS4\\Homebrew";

        /// <summary>
        /// True when the application is a PS4 item, by its own Platform text ("PS4"). AppItemData.GetPlatform() is not used:
        /// it returns PS4 for every item, PS3 applications included.
        /// </summary>
        public static bool IsPs4Application(AppItemData app)
        {
            return app != null && string.Equals((app.Platform ?? string.Empty).Trim(), "PS4", StringComparison.OrdinalIgnoreCase);
        }

        /// <summary>
        /// The destination folder for one application: root, PS4, Homebrew, category, application, with the old name cleaning.
        /// </summary>
        public static string DestinationFolder(string root, string categoryTitle, string appName)
        {
            return TransferLocalPaths.UsbInstallFolder(
                root,
                KindFolder,
                ArisenStudio.Forms.Tools.ToolFormSupport.RemoveInvalidFileNameChars(categoryTitle ?? string.Empty),
                ArisenStudio.Forms.Tools.ToolFormSupport.RemoveInvalidFileNameChars(appName ?? string.Empty));
        }

        /// <summary>
        /// True when the name is one plain file name: no separator, no drive colon, not "." or "..", and it passes
        /// <see cref="SafePath.IsSafeChildName"/>.
        /// </summary>
        public static bool IsSafeFileName(string name)
        {
            if (string.IsNullOrEmpty(name) || name == "." || name == "..")
            {
                return false;
            }

            if (name.IndexOf('/') >= 0 || name.IndexOf('\\') >= 0 || name.IndexOf(':') >= 0)
            {
                return false;
            }

            return SafePath.IsSafeChildName(name);
        }

        /// <summary>
        /// True when the destination is inside the root: no ".." segment in the text, and the full path starts with the full
        /// root and a separator. A sibling folder with the root as a prefix (for example /media/usb2 next to /media/usb) is refused.
        /// </summary>
        public static bool IsInsideRoot(string root, string destination)
        {
            if (string.IsNullOrEmpty(root) || string.IsNullOrEmpty(destination))
            {
                return false;
            }

            string[] segments = destination.Split('/', '\\');
            for (int i = 0; i < segments.Length; i++)
            {
                if (segments[i] == "..")
                {
                    return false;
                }
            }

            string fullRoot;
            string fullDestination;

            try
            {
                fullRoot = Path.GetFullPath(root).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
                fullDestination = Path.GetFullPath(destination).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            }
            catch (ArgumentException)
            {
                return false;
            }
            catch (NotSupportedException)
            {
                return false;
            }

            return fullDestination.StartsWith(fullRoot + Path.DirectorySeparatorChar, StringComparison.Ordinal);
        }

        /// <summary>
        /// Plans the copy of the local files into the destination. <paramref name="destinationExists"/> tells whether a
        /// destination file already exists. On a refusal the plan is empty and <paramref name="problem"/> says why, in
        /// plain English, safe to show. On success <paramref name="problem"/> is null.
        /// </summary>
        public static IList<Ps4UsbCopyItem> BuildPlan(string root, string destination, IEnumerable<string> localFiles, Func<string, bool> destinationExists, out string problem)
        {
            List<Ps4UsbCopyItem> plan = new List<Ps4UsbCopyItem>();
            problem = null;

            if (!IsInsideRoot(root, destination))
            {
                problem = "The destination is not inside the chosen USB device, so nothing was copied.";
                return plan;
            }

            if (localFiles != null)
            {
                foreach (string localFile in localFiles)
                {
                    string name = Path.GetFileName(localFile ?? string.Empty);

                    if (!IsSafeFileName(name))
                    {
                        problem = "The file name is not safe, so nothing was copied: " + name;
                        return new List<Ps4UsbCopyItem>();
                    }

                    string target = Path.Combine(destination, name);

                    if (!IsInsideRoot(root, target))
                    {
                        problem = "The destination is not inside the chosen USB device, so nothing was copied.";
                        return new List<Ps4UsbCopyItem>();
                    }

                    plan.Add(new Ps4UsbCopyItem
                    {
                        Source = localFile,
                        Destination = target,
                        Exists = destinationExists != null && destinationExists(target)
                    });
                }
            }

            if (plan.Count == 0)
            {
                problem = "There are no files to copy.";
            }

            return plan;
        }

        /// <summary>True when any planned destination already has a file, so the user must be asked.</summary>
        public static bool AnyExisting(IEnumerable<Ps4UsbCopyItem> plan)
        {
            if (plan == null)
            {
                return false;
            }

            foreach (Ps4UsbCopyItem item in plan)
            {
                if (item.Exists)
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>
        /// Whether one file is copied. A new file is always copied. An existing file is copied only when the user said yes
        /// to overwriting; otherwise it is kept as it is.
        /// </summary>
        public static bool ShouldCopy(bool exists, bool overwriteAllowed)
        {
            return !exists || overwriteAllowed;
        }

        /// <summary>
        /// True when the download folder of this install may be deleted after the copy: it must be inside the downloads
        /// folder, not the downloads folder itself, not a parent of it, and pass <see cref="SafePath.IsSafeToDeleteDirectory"/>.
        /// Any other path is refused, and nothing is deleted. Never throws.
        /// </summary>
        public static bool CanDeleteDownloadFolder(string downloadsRoot, string folder)
        {
            if (string.IsNullOrEmpty(downloadsRoot) || string.IsNullOrEmpty(folder))
            {
                return false;
            }

            if (!IsInsideRoot(downloadsRoot, folder))
            {
                return false;
            }

            try
            {
                string fullRoot = Path.GetFullPath(downloadsRoot).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
                string fullFolder = Path.GetFullPath(folder).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);

                if (string.Equals(fullRoot, fullFolder, StringComparison.Ordinal))
                {
                    return false;
                }
            }
            catch (ArgumentException)
            {
                return false;
            }
            catch (NotSupportedException)
            {
                return false;
            }

            return SafePath.IsSafeToDeleteDirectory(downloadsRoot, folder);
        }

        /// <summary>
        /// True only when the archive to delete is the exact file this install downloaded. <paramref name="recordedArchiveFile"/>
        /// is the path the install recorded before the download; <paramref name="archiveFile"/> must be that same file, compared
        /// as full paths. The file must also be inside the downloads folder (no ".." segment) and have a plain file name.
        /// Any other file is refused, including another file in a subfolder of the downloads folder. Never throws.
        /// </summary>
        public static bool CanDeleteArchiveFile(string downloadsRoot, string archiveFile, string recordedArchiveFile)
        {
            if (string.IsNullOrEmpty(downloadsRoot) || string.IsNullOrEmpty(archiveFile) || string.IsNullOrEmpty(recordedArchiveFile))
            {
                return false;
            }

            if (!IsSameFilePath(archiveFile, recordedArchiveFile))
            {
                return false;
            }

            string name = Path.GetFileName(archiveFile);
            if (!IsSafeFileName(name))
            {
                return false;
            }

            return IsInsideRoot(downloadsRoot, archiveFile);
        }

        /// <summary>True when both paths give the same full path. Never throws (a path that cannot be read is not the same).</summary>
        private static bool IsSameFilePath(string first, string second)
        {
            try
            {
                string fullFirst = Path.GetFullPath(first);
                string fullSecond = Path.GetFullPath(second);
                return string.Equals(fullFirst, fullSecond, StringComparison.Ordinal);
            }
            catch (ArgumentException)
            {
                return false;
            }
            catch (NotSupportedException)
            {
                return false;
            }
        }
    }

    /// <summary>
    /// Copies a plan made by <see cref="Ps4UsbCopyRules.BuildPlan"/>. Only File.Copy is used: a new file is copied with
    /// overwrite off, so an existing file is never replaced by accident; an existing file is replaced only when the caller
    /// allowed it. Nothing is deleted or moved. Stops at the first failure, with the file name in the exception.
    /// </summary>
    public static class Ps4UsbCopier
    {
        /// <summary>
        /// True when every planned file is in its destination with the same size as its source. This is the check before the
        /// downloaded files are cleaned up (a size check, not a hash). An empty plan is not verified. Never throws.
        /// </summary>
        public static bool VerifyCopies(IList<Ps4UsbCopyItem> plan)
        {
            if (plan == null || plan.Count == 0)
            {
                return false;
            }

            try
            {
                for (int i = 0; i < plan.Count; i++)
                {
                    Ps4UsbCopyItem item = plan[i];

                    if (!File.Exists(item.Source) || !File.Exists(item.Destination))
                    {
                        return false;
                    }

                    if (new FileInfo(item.Source).Length != new FileInfo(item.Destination).Length)
                    {
                        return false;
                    }
                }
            }
            catch (IOException)
            {
                return false;
            }
            catch (UnauthorizedAccessException)
            {
                return false;
            }

            return true;
        }

        /// <param name="plan">The planned files.</param>
        /// <param name="destinationFolder">The folder the files go into. Created when missing.</param>
        /// <param name="overwriteAllowed">True when the user said yes to replacing the files that exist.</param>
        /// <param name="onFile">Called before each file with its number (1-based), the total and the file name. May be null.</param>
        /// <param name="token">Cancel. Checked before each file.</param>
        public static Ps4UsbCopyResult Copy(IList<Ps4UsbCopyItem> plan, string destinationFolder, bool overwriteAllowed, Action<int, int, string> onFile, CancellationToken token)
        {
            Ps4UsbCopyResult result = new Ps4UsbCopyResult();

            if (plan == null || plan.Count == 0)
            {
                return result;
            }

            if (!Directory.Exists(destinationFolder))
            {
                _ = Directory.CreateDirectory(destinationFolder);
            }

            for (int i = 0; i < plan.Count; i++)
            {
                token.ThrowIfCancellationRequested();

                Ps4UsbCopyItem item = plan[i];
                string name = Path.GetFileName(item.Destination);

                if (onFile != null)
                {
                    onFile(i + 1, plan.Count, name);
                }

                if (!Ps4UsbCopyRules.ShouldCopy(item.Exists, overwriteAllowed))
                {
                    result.Skipped++;
                    continue;
                }

                try
                {
                    // Overwrite only a file that existed and was allowed to be replaced; a new file is copied without overwrite.
                    File.Copy(item.Source, item.Destination, item.Exists);
                }
                catch (IOException ex)
                {
                    throw new Ps4UsbCopyException(name, ex);
                }
                catch (UnauthorizedAccessException ex)
                {
                    throw new Ps4UsbCopyException(name, ex);
                }

                result.Copied++;
            }

            return result;
        }
    }
}
