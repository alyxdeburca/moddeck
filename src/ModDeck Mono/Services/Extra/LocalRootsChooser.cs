using System;
using System.Collections.Generic;

namespace ArisenStudio.Services.Extra
{
    /// <summary>
    /// A Windows drive as the Io layer reads it from DriveInfo: its root such as "C:\" and whether it is ready.
    /// </summary>
    public sealed class LocalDriveSnapshot
    {
        public LocalDriveSnapshot(string rootPath, bool isReady)
        {
            RootPath = rootPath ?? string.Empty;
            IsReady = isReady;
        }

        public string RootPath { get; private set; }

        public bool IsReady { get; private set; }
    }

    /// <summary>
    /// Pure choice of the starting folders ("local roots") for the local half of the File Manager. Nothing is read here:
    /// the caller passes the drive list (Windows) or the mount table text and a removable-disk delegate (Linux).
    /// Every result has a trailing separator, so a folder "/home/alyx" never matches "/home/alyx2" when the page picks the
    /// drive that holds the shown folder.
    /// Windows: every ready drive, in the order given. The old USB helper (UsbExtensions.cs:14) asks for Removable and
    /// ready; the old File Manager list (MainWindow.cs:3122-3124) took every drive with no ready filter. The ready filter
    /// is an open decision (D2 in the worker report).
    /// Linux: the user's home folder, then "/", then the mounts. Default mode lists the removable mounts that
    /// RemovableMountParser lists (the usb-devices draft). Show-all mode lists every mount whose source is a /dev/ block
    /// device, except loop devices (snap images). System pseudo-mounts (proc, sysfs, tmpfs, cgroup2, ...) have no /dev/
    /// source, so they are never listed in either mode. Duplicates are dropped; the first occurrence keeps its place.
    /// </summary>
    public static class LocalRootsChooser
    {
        /// <summary>The Linux root folder, listed after the home folder.</summary>
        public const string LinuxRoot = "/";

        private static readonly char[] Separators = { ' ', '\t' };

        /// <summary>
        /// The ready Windows drives, as roots with a trailing backslash, in the order given. Null gives an empty list.
        /// </summary>
        public static IList<string> ChooseWindows(IEnumerable<LocalDriveSnapshot> drives)
        {
            List<string> roots = new List<string>();

            if (drives == null)
            {
                return roots;
            }

            foreach (LocalDriveSnapshot drive in drives)
            {
                if (drive == null || !drive.IsReady || drive.RootPath.Length == 0)
                {
                    continue;
                }

                AddUnique(roots, WithSeparator(drive.RootPath, '\\'));
            }

            return roots;
        }

        /// <summary>
        /// The Linux local roots: home folder (skipped when null, empty or not rooted), "/", then the mounts. The mount table
        /// is the text of /proc/self/mountinfo or /proc/mounts; null or empty gives only the home folder and "/".
        /// </summary>
        /// <param name="homeFolder">The user's home folder, for example "/home/alyx". May be null.</param>
        /// <param name="mountTable">Text of the mount table. May be null.</param>
        /// <param name="showAllMounts">False (default): removable mounts only. True: every /dev/ block mount (owner option).</param>
        /// <param name="isRemovableDisk">Answers for a disk name such as "sdb": true, false, or null (unknown). May be null.</param>
        public static IList<string> ChooseLinux(string homeFolder, string mountTable, bool showAllMounts, Func<string, bool?> isRemovableDisk)
        {
            List<string> roots = new List<string>();

            if (IsRootedLinux(homeFolder))
            {
                AddUnique(roots, WithSeparator(homeFolder, '/'));
            }

            AddUnique(roots, WithSeparator(LinuxRoot, '/'));

            if (string.IsNullOrEmpty(mountTable))
            {
                return roots;
            }

            IList<string> mountPoints = showAllMounts
                ? DeviceMountPoints(mountTable)
                : RemovableMountPoints(mountTable, isRemovableDisk);

            foreach (string mountPoint in mountPoints)
            {
                AddUnique(roots, WithSeparator(mountPoint, '/'));
            }

            return roots;
        }

        // The mount points of the removable mounts, as RemovableMountParser decides (it skips the pseudo mounts).
        private static IList<string> RemovableMountPoints(string mountTable, Func<string, bool?> isRemovableDisk)
        {
            List<string> mountPoints = new List<string>();

            foreach (RemovableMountEntry entry in RemovableMountParser.Parse(mountTable, isRemovableDisk))
            {
                if (entry != null && entry.MountPath.Length > 0)
                {
                    mountPoints.Add(entry.MountPath);
                }
            }

            return mountPoints;
        }

        // Every mount whose source is a /dev/ block device, in table order. Loop devices (snap images) are skipped.
        private static IList<string> DeviceMountPoints(string mountTable)
        {
            List<string> mountPoints = new List<string>();

            foreach (string rawLine in mountTable.Split('\n'))
            {
                string line = rawLine.Trim();
                string device;
                string mountPoint;
                string fileSystem;

                if (line.Length == 0 || !SplitLine(line, out device, out mountPoint, out fileSystem))
                {
                    continue;
                }

                device = RemovableMountParser.DecodeOctalEscapes(device);
                mountPoint = RemovableMountParser.DecodeOctalEscapes(mountPoint);

                if (!device.StartsWith("/dev/", StringComparison.Ordinal) || device.StartsWith("/dev/loop", StringComparison.Ordinal))
                {
                    continue;
                }

                if (!mountPoint.StartsWith("/", StringComparison.Ordinal))
                {
                    continue;
                }

                mountPoints.Add(mountPoint);
            }

            return mountPoints;
        }

        // Accepts one line of either format (same rule as RemovableMountParser.SplitLine): a mountinfo line has " - " after
        // its optional fields; the mount point is field 5 before the separator, then the type and the source.
        private static bool SplitLine(string line, out string device, out string mountPoint, out string fileSystem)
        {
            device = null;
            mountPoint = null;
            fileSystem = null;

            int separator = line.IndexOf(" - ", StringComparison.Ordinal);

            if (separator >= 0)
            {
                string[] before = line.Substring(0, separator).Split(Separators, StringSplitOptions.RemoveEmptyEntries);
                string[] after = line.Substring(separator + 3).Split(Separators, StringSplitOptions.RemoveEmptyEntries);

                if (before.Length < 6 || after.Length < 2)
                {
                    return false;
                }

                mountPoint = before[4];
                fileSystem = after[0];
                device = after[1];
                return true;
            }

            string[] fields = line.Split(Separators, StringSplitOptions.RemoveEmptyEntries);

            if (fields.Length < 3)
            {
                return false;
            }

            device = fields[0];
            mountPoint = fields[1];
            fileSystem = fields[2];
            return true;
        }

        private static bool IsRootedLinux(string path)
        {
            return !string.IsNullOrEmpty(path) && path.StartsWith("/", StringComparison.Ordinal);
        }

        private static string WithSeparator(string path, char separator)
        {
            return path.EndsWith(separator.ToString(), StringComparison.Ordinal) ? path : path + separator;
        }

        private static void AddUnique(List<string> roots, string root)
        {
            if (!roots.Contains(root))
            {
                roots.Add(root);
            }
        }
    }
}
