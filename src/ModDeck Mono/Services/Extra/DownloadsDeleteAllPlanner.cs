using System;
using System.Collections.Generic;
using System.IO;
using ArisenStudio.Io;

namespace ArisenStudio.Services.Extra
{
    /// <summary>
    /// What the Downloads page's Delete All command would remove. Filled by <see cref="DownloadsDeleteAllPlanner.Plan" />.
    /// </summary>
    public sealed class DownloadsDeleteAllPlan
    {
        private readonly List<string> toDelete = new List<string>();
        private readonly List<string> refused = new List<string>();

        /// <summary>Full paths of the .zip files to delete, in the order they were given.</summary>
        public IList<string> ToDelete
        {
            get { return toDelete.AsReadOnly(); }
        }

        /// <summary>Candidate .zip paths that were refused because they do not lie strictly inside the downloads root.</summary>
        public IList<string> Refused
        {
            get { return refused.AsReadOnly(); }
        }

        internal void AddDelete(string fullPath)
        {
            toDelete.Add(fullPath);
        }

        internal void AddRefused(string candidate)
        {
            refused.Add(candidate);
        }
    }

    /// <summary>
    /// The outcome of running Delete All for real. <see cref="ListError" /> is set when the folder could not be listed;
    /// nothing was deleted in that case and the caller must not clear its records.
    /// </summary>
    public sealed class DownloadsDeleteAllResult
    {
        private readonly List<string> deleted = new List<string>();
        private readonly List<string> failed = new List<string>();
        private readonly List<string> refused = new List<string>();

        /// <summary>Files that were deleted.</summary>
        public IList<string> Deleted
        {
            get { return deleted.AsReadOnly(); }
        }

        /// <summary>
        /// Planned files that could not be deleted. The shell keeps every record when this is not empty (open decision
        /// D2 in REPORT.md), so the user can retry; the old code also stopped before clearing on the first failure.
        /// </summary>
        public IList<string> Failed
        {
            get { return failed.AsReadOnly(); }
        }

        /// <summary>Candidates refused by the root check. Never expected in practice; reported for the record.</summary>
        public IList<string> Refused
        {
            get { return refused.AsReadOnly(); }
        }

        /// <summary>The message from listing the folder, or null when the listing worked (or the folder does not exist).</summary>
        public string ListError { get; internal set; }

        internal List<string> MutableDeleted
        {
            get { return deleted; }
        }

        internal List<string> MutableFailed
        {
            get { return failed; }
        }

        internal List<string> MutableRefused
        {
            get { return refused; }
        }
    }

    /// <summary>
    /// Plans and runs the Downloads page's Delete All command. The old code (MainWindow.cs:2074-2086) deleted every
    /// *.zip under Settings.PathDownloads, searching subfolders, and then cleared Settings.DownloadedMods. The file
    /// names are matched without regard to letter case, because Windows matched "*.zip" that way.
    /// <see cref="Plan" /> is pure: it reads and deletes nothing. <see cref="Execute" /> does the file work and is the
    /// only method here that touches the disk.
    /// </summary>
    public static class DownloadsDeleteAllPlanner
    {
        /// <summary>
        /// Keep the candidates that are .zip files and that lie strictly inside the root. The check is
        /// <see cref="SafePath.EnsureUnderRoot" />, so the root itself is never a delete target, and a sibling folder
        /// whose name starts with the root's name is refused.
        /// </summary>
        /// <param name="root">The resolved downloads folder.</param>
        /// <param name="candidateFiles">Every file found under the root, in any order. May be null, which gives an empty plan.</param>
        /// <returns>The plan. Never throws for bad input: a bad root refuses every .zip candidate.</returns>
        public static DownloadsDeleteAllPlan Plan(string root, IEnumerable<string> candidateFiles)
        {
            DownloadsDeleteAllPlan plan = new DownloadsDeleteAllPlan();
            if (candidateFiles == null)
            {
                return plan;
            }

            foreach (string candidate in candidateFiles)
            {
                if (!IsZipName(candidate))
                {
                    continue;
                }

                try
                {
                    plan.AddDelete(SafePath.EnsureUnderRoot(root, candidate));
                }
                catch (ArgumentException)
                {
                    // UnsafePathException derives from ArgumentException, and so do the null and empty checks on root and path.
                    plan.AddRefused(candidate);
                }
            }

            return plan;
        }

        /// <summary>
        /// Whether a path's extension is .zip, in any letter case. Never throws; a null or empty name gives false.
        /// </summary>
        /// <param name="path">A file path or file name.</param>
        public static bool IsZipName(string path)
        {
            if (string.IsNullOrEmpty(path))
            {
                return false;
            }

            try
            {
                return string.Equals(Path.GetExtension(path), ".zip", StringComparison.OrdinalIgnoreCase);
            }
            catch (ArgumentException)
            {
                // A name the file system cannot hold cannot be a downloaded zip either.
                return false;
            }
        }

        /// <summary>
        /// Run Delete All on a folder: list every file under it, plan, and delete the planned files. Each file is tried on
        /// its own, so one locked file does not stop the rest. A folder that does not exist has nothing to delete and is
        /// not an error. The folder itself is never deleted.
        /// </summary>
        /// <param name="root">The resolved downloads folder.</param>
        public static DownloadsDeleteAllResult Execute(string root)
        {
            DownloadsDeleteAllResult result = new DownloadsDeleteAllResult();
            if (string.IsNullOrEmpty(root) || !Directory.Exists(root))
            {
                return result;
            }

            string[] files;
            try
            {
                files = Directory.GetFiles(root, "*", SearchOption.AllDirectories);
            }
            catch (IOException ex)
            {
                result.ListError = ex.Message;
                return result;
            }
            catch (UnauthorizedAccessException ex)
            {
                result.ListError = ex.Message;
                return result;
            }

            DownloadsDeleteAllPlan plan = Plan(root, files);
            foreach (string file in plan.ToDelete)
            {
                try
                {
                    File.Delete(file);
                    result.MutableDeleted.Add(file);
                }
                catch (IOException)
                {
                    result.MutableFailed.Add(file);
                }
                catch (UnauthorizedAccessException)
                {
                    result.MutableFailed.Add(file);
                }
            }

            result.MutableRefused.AddRange(plan.Refused);
            return result;
        }
    }
}
