using ArisenStudio.Extensions;
using System;
using System.Collections.Generic;
using System.Text;

namespace ArisenStudio.Services.Extra
{
    /// <summary>
    /// One mounted removable or user-mounted volume, read from a Linux mount table.
    /// Label is the last path component of the mount point (octal escapes decoded). MountPath is the decoded mount point,
    /// without a trailing separator. Device is the decoded source, for example "/dev/sdb1". FileSystem is the decoded type.
    /// </summary>
    public sealed class RemovableMountEntry
    {
        public RemovableMountEntry(string label, string mountPath, string device, string fileSystem)
        {
            Label = label ?? string.Empty;
            MountPath = mountPath ?? string.Empty;
            Device = device ?? string.Empty;
            FileSystem = fileSystem ?? string.Empty;
        }

        public string Label { get; private set; }

        public string MountPath { get; private set; }

        public string Device { get; private set; }

        public string FileSystem { get; private set; }
    }

    /// <summary>
    /// Pure parser for Linux mount tables: the text of /proc/mounts or /proc/self/mountinfo (both formats are accepted,
    /// line by line). It does no file, device or process access. The caller passes the text, and for removable detection a
    /// delegate that answers for a disk name such as "sdb" (the caller reads /sys/block/sdb/removable).
    /// Selection: the source must be a /dev/ block device. The mount point must be /media/&lt;label&gt;, /media/&lt;user&gt;/&lt;label&gt;,
    /// /run/media/&lt;user&gt;/&lt;label&gt; or /mnt/&lt;label&gt;. The disk must report removable: a removable disk is listed
    /// wherever it is mounted; a disk that reports not removable is never listed; a disk whose flag is unknown (null delegate,
    /// or the delegate returns null) is listed only under /media and /run/media (desktop automount roots).
    /// Old rule: UsbExtensions.GetLocalUsbDevices (Extensions/UsbExtensions.cs:12-22) listed drives with DriveType.Removable
    /// that were ready. A mount that is not in the table (unmounted) is never listed.
    /// </summary>
    public static class RemovableMountParser
    {
        private static readonly char[] Separators = { ' ', '\t' };

        /// <summary>
        /// Lists the removable or user-mounted volumes in the mount table text, in table order, without duplicate mount points.
        /// Returns an empty list for null or empty text. Never throws for malformed lines; they are skipped.
        /// </summary>
        /// <param name="mountTable">Text of /proc/mounts or /proc/self/mountinfo.</param>
        /// <param name="isRemovableDisk">Given a disk name such as "sdb", returns true (removable), false, or null (unknown). May be null.</param>
        public static IList<RemovableMountEntry> Parse(string mountTable, Func<string, bool?> isRemovableDisk)
        {
            List<RemovableMountEntry> entries = new List<RemovableMountEntry>();

            if (string.IsNullOrEmpty(mountTable))
            {
                return entries;
            }

            HashSet<string> seenMountPaths = new HashSet<string>(StringComparer.Ordinal);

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

                device = DecodeOctalEscapes(device);
                mountPoint = DecodeOctalEscapes(mountPoint);
                fileSystem = DecodeOctalEscapes(fileSystem);

                if (!device.StartsWith("/dev/", StringComparison.Ordinal))
                {
                    continue;
                }

                string label;
                bool automount;

                if (!CandidateLabel(mountPoint, out label, out automount))
                {
                    continue;
                }

                bool? removable = RemovableOf(device, isRemovableDisk);

                if (removable == false || (removable == null && !automount))
                {
                    continue;
                }

                if (!seenMountPaths.Add(mountPoint))
                {
                    continue;
                }

                entries.Add(new RemovableMountEntry(label, mountPoint, device, fileSystem));
            }

            return entries;
        }

        /// <summary>
        /// Shapes the entries the way the Resigner's device list is shaped (GameSaveResigner.cs GetUsbDevices, the old
        /// DefaultUsbDevices): Name is shown in the menu as "label (root)", Value is the drive root with a trailing separator.
        /// </summary>
        public static IList<ListItem> ToListItems(IEnumerable<RemovableMountEntry> entries)
        {
            List<ListItem> items = new List<ListItem>();

            if (entries == null)
            {
                return items;
            }

            foreach (RemovableMountEntry entry in entries)
            {
                if (entry == null || entry.MountPath.Length == 0)
                {
                    continue;
                }

                string root = entry.MountPath.EndsWith("/", StringComparison.Ordinal) ? entry.MountPath : entry.MountPath + "/";

                items.Add(new ListItem
                {
                    Name = entry.Label + " (" + root + ")",
                    Value = root
                });
            }

            return items;
        }

        /// <summary>
        /// Decodes the octal escapes that /proc/mounts and /proc/self/mountinfo use for space (\040), tab (\011),
        /// newline (\012) and backslash (\134). A run of escaped bytes is decoded as UTF-8, so \303\251 gives the character e
        /// with an acute accent. A backslash that is not followed by three octal digits is kept as it is.
        /// </summary>
        public static string DecodeOctalEscapes(string text)
        {
            if (string.IsNullOrEmpty(text))
            {
                return text ?? string.Empty;
            }

            if (text.IndexOf('\\') < 0)
            {
                return text;
            }

            StringBuilder result = new StringBuilder(text.Length);
            List<byte> pendingBytes = new List<byte>();
            int i = 0;

            while (i < text.Length)
            {
                char c = text[i];

                if (c == '\\' && i + 3 < text.Length && IsOctalDigit(text[i + 1]) && IsOctalDigit(text[i + 2]) && IsOctalDigit(text[i + 3]))
                {
                    int value = (text[i + 1] - '0') * 64 + (text[i + 2] - '0') * 8 + (text[i + 3] - '0');

                    if (value <= 255)
                    {
                        pendingBytes.Add((byte)value);
                        i += 4;
                        continue;
                    }
                }

                FlushBytes(result, pendingBytes);
                result.Append(c);
                i++;
            }

            FlushBytes(result, pendingBytes);
            return result.ToString();
        }

        /// <summary>
        /// The whole disk a partition belongs to, from a device path or a bare name: /dev/sdb1 gives sdb, /dev/mmcblk0p1 gives
        /// mmcblk0, /dev/nvme0n1p2 gives nvme0n1. A name with no partition suffix is returned as it is. Empty in, empty out.
        /// </summary>
        public static string BaseDiskName(string device)
        {
            if (string.IsNullOrEmpty(device))
            {
                return string.Empty;
            }

            string name = device.StartsWith("/dev/", StringComparison.Ordinal) ? device.Substring(5) : device;
            int end = name.Length;

            while (end > 0 && char.IsDigit(name[end - 1]))
            {
                end--;
            }

            if (end == name.Length || end == 0)
            {
                return name;
            }

            if (name.StartsWith("sd", StringComparison.Ordinal) || name.StartsWith("hd", StringComparison.Ordinal) || name.StartsWith("vd", StringComparison.Ordinal))
            {
                return name.Substring(0, end);
            }

            bool partitionSuffix = name[end - 1] == 'p' && (name.StartsWith("mmcblk", StringComparison.Ordinal) || name.StartsWith("nvme", StringComparison.Ordinal) || name.StartsWith("loop", StringComparison.Ordinal));

            return partitionSuffix ? name.Substring(0, end - 1) : name;
        }

        // Accepts one line of either format. A mountinfo line has " - " after its optional fields: the mount point is field 5
        // (index 4) before the separator, the type and the source are the first two fields after it. A mounts line is
        // "source mountpoint type options dump pass".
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

        // The label of a mount point under one of the removable roots, or false. automount is true for /media and
        // /run/media (desktop automount roots) and false for /mnt.
        private static bool CandidateLabel(string mountPoint, out string label, out bool automount)
        {
            label = null;
            automount = false;

            string[] parts = PartsUnder(mountPoint, "/run/media/", 1, 2) ?? PartsUnder(mountPoint, "/media/", 1, 2);

            if (parts != null)
            {
                automount = true;
            }
            else
            {
                parts = PartsUnder(mountPoint, "/mnt/", 1, 1);

                if (parts == null)
                {
                    return false;
                }
            }

            label = parts[parts.Length - 1];
            return true;
        }

        // The non-empty path parts below root, when there are between minParts and maxParts of them; otherwise null.
        private static string[] PartsUnder(string mountPoint, string root, int minParts, int maxParts)
        {
            if (!mountPoint.StartsWith(root, StringComparison.Ordinal))
            {
                return null;
            }

            string[] parts = mountPoint.Substring(root.Length).Split(new[] { '/' }, StringSplitOptions.RemoveEmptyEntries);
            return parts.Length >= minParts && parts.Length <= maxParts ? parts : null;
        }

        // Asks the delegate about the whole disk. A name with anything but letters and digits is never passed on.
        private static bool? RemovableOf(string device, Func<string, bool?> isRemovableDisk)
        {
            if (isRemovableDisk == null)
            {
                return null;
            }

            string disk = BaseDiskName(device);

            if (disk.Length == 0)
            {
                return null;
            }

            foreach (char c in disk)
            {
                if (!char.IsLetterOrDigit(c))
                {
                    return null;
                }
            }

            return isRemovableDisk(disk);
        }

        private static bool IsOctalDigit(char c)
        {
            return c >= '0' && c <= '7';
        }

        private static void FlushBytes(StringBuilder result, List<byte> pendingBytes)
        {
            if (pendingBytes.Count == 0)
            {
                return;
            }

            result.Append(Encoding.UTF8.GetString(pendingBytes.ToArray()));
            pendingBytes.Clear();
        }
    }
}
