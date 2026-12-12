#if SELFCHECK
using System;
using System.Collections.Generic;
using ArisenStudio.Extensions;
using ArisenStudio.Services.Extra;

namespace ArisenStudio.Tests.SelfCheck
{
    /// <summary>
    /// Offline checks for RemovableMountParser. They use canned /proc/mounts and mountinfo text and a fake removable table
    /// in place of /sys/block. No file, device or process is touched.
    /// Registration: add <c>RemovableMountsChecks.AddTo(cases);</c> to SelfCheckRunner.Run after IntegrationChecks.AddTo, and
    /// add <c>Tests\SelfCheck\RemovableMountsChecks.cs</c> to the csproj.
    /// </summary>
    internal static class RemovableMountsChecks
    {
        public static void AddTo(List<SelfCheckCase> cases)
        {
            cases.Add(new SelfCheckCase("RemovableMounts.Octal.SpaceBackslashAndUtf8", OctalDecoding));
            cases.Add(new SelfCheckCase("RemovableMounts.BaseDiskName", BaseDiskNames));
            cases.Add(new SelfCheckCase("RemovableMounts.Parse.ProcMountsSelection", ProcMountsSelection));
            cases.Add(new SelfCheckCase("RemovableMounts.Parse.UnmountedDeviceAbsent", UnmountedDeviceAbsent));
            cases.Add(new SelfCheckCase("RemovableMounts.Parse.MountinfoFormat", MountinfoFormat));
            cases.Add(new SelfCheckCase("RemovableMounts.Parse.DuplicatesAndMalformed", DuplicatesAndMalformed));
            cases.Add(new SelfCheckCase("RemovableMounts.Parse.UnknownRemovableFlag", UnknownRemovableFlag));
            cases.Add(new SelfCheckCase("RemovableMounts.Parse.EmptyAndNull", EmptyAndNull));
            cases.Add(new SelfCheckCase("RemovableMounts.ListItems.Shape", ListItemsShape));
        }

        private static string Table(params string[] lines)
        {
            return string.Join("\n", lines);
        }

        // A canned /proc/mounts. The root and boot partitions, a fixed disk under /mnt, a fixed disk under /media, a tmpfs
        // under /media and the proc and tmpfs mounts are all present; only three volumes are expected to be listed.
        private static string ProcMounts()
        {
            return Table(
                "/dev/mmcblk0p2 / ext4 rw,relatime 0 0",
                "/dev/mmcblk0p1 /boot/firmware vfat rw,relatime 0 0",
                "proc /proc proc rw,nosuid 0 0",
                "tmpfs /run tmpfs rw,nosuid 0 0",
                "tmpfs /media/ram tmpfs rw 0 0",
                "/dev/sda2 /mnt/data ext4 rw,relatime 0 0",
                "/dev/sda1 /media/alyx/Internal ext4 rw 0 0",
                "/dev/sdb1 /media/alyx/My\\040USB vfat rw,nosuid,nodev 0 0",
                "/dev/sdc1 /run/media/alyx/XBOX vfat rw,nosuid,nodev 0 0",
                "/dev/sdd1 /mnt/stick exfat rw 0 0");
        }

        // Fake /sys/block answers. A disk that is not in the dictionary is unknown (null).
        private static Func<string, bool?> Disks(Dictionary<string, bool?> flags)
        {
            return delegate (string disk)
            {
                bool? value;
                return flags.TryGetValue(disk, out value) ? value : null;
            };
        }

        private static Func<string, bool?> StandardDisks()
        {
            return Disks(new Dictionary<string, bool?>
            {
                { "mmcblk0", false },
                { "sda", false },
                { "sdb", true },
                { "sdc", true },
                { "sdd", true }
            });
        }

        private static void OctalDecoding()
        {
            SelfCheckAssert.Equal("a b\\c\\zzz", RemovableMountParser.DecodeOctalEscapes("a\\040b\\134c\\zzz"), "space and backslash, invalid escape kept");
            SelfCheckAssert.Equal("Mé", RemovableMountParser.DecodeOctalEscapes("M\\303\\251"), "UTF-8 bytes decoded as one character");
            SelfCheckAssert.Equal("trail\\04", RemovableMountParser.DecodeOctalEscapes("trail\\04"), "short escape at the end is kept");
            SelfCheckAssert.Equal("plain", RemovableMountParser.DecodeOctalEscapes("plain"), "text with no escape");
            SelfCheckAssert.Equal(string.Empty, RemovableMountParser.DecodeOctalEscapes(null), "null gives empty text");
        }

        private static void BaseDiskNames()
        {
            SelfCheckAssert.Equal("sdb", RemovableMountParser.BaseDiskName("/dev/sdb1"), "sdb1");
            SelfCheckAssert.Equal("sdb", RemovableMountParser.BaseDiskName("/dev/sdb"), "sdb");
            SelfCheckAssert.Equal("sdc", RemovableMountParser.BaseDiskName("sdc3"), "bare sdc3");
            SelfCheckAssert.Equal("mmcblk0", RemovableMountParser.BaseDiskName("/dev/mmcblk0p1"), "mmcblk0p1");
            SelfCheckAssert.Equal("mmcblk0", RemovableMountParser.BaseDiskName("/dev/mmcblk0"), "mmcblk0");
            SelfCheckAssert.Equal("nvme0n1", RemovableMountParser.BaseDiskName("/dev/nvme0n1p2"), "nvme0n1p2");
            SelfCheckAssert.Equal("nvme0n1", RemovableMountParser.BaseDiskName("/dev/nvme0n1"), "nvme0n1");
            SelfCheckAssert.Equal(string.Empty, RemovableMountParser.BaseDiskName(string.Empty), "empty");
        }

        // Expected: the USB stick under /media, the XBOX volume under /run/media, and the stick under /mnt (removable, so
        // it counts wherever it is). Excluded: the root and boot partitions, the fixed disks, the tmpfs and proc mounts.
        private static void ProcMountsSelection()
        {
            IList<RemovableMountEntry> entries = RemovableMountParser.Parse(ProcMounts(), StandardDisks());

            SelfCheckAssert.Equal(3, entries.Count, "entries listed");
            SelfCheckAssert.Equal("/media/alyx/My USB", entries[0].MountPath, "first mount path, decoded");
            SelfCheckAssert.Equal("My USB", entries[0].Label, "first label, decoded");
            SelfCheckAssert.Equal("/dev/sdb1", entries[0].Device, "first device");
            SelfCheckAssert.Equal("vfat", entries[0].FileSystem, "first file system");
            SelfCheckAssert.Equal("/run/media/alyx/XBOX", entries[1].MountPath, "second mount path");
            SelfCheckAssert.Equal("XBOX", entries[1].Label, "second label");
            SelfCheckAssert.Equal("/mnt/stick", entries[2].MountPath, "third mount path (removable under /mnt)");

            foreach (RemovableMountEntry entry in entries)
            {
                SelfCheckAssert.True(entry.MountPath != "/" && entry.MountPath != "/boot/firmware" && entry.MountPath != "/mnt/data" && entry.MountPath != "/media/alyx/Internal", "excluded mount listed: " + entry.MountPath);
            }
        }

        // Only sdb1 is mounted. sde is known to be removable in the fake /sys, but it is not in the mount table, so it is not listed.
        private static void UnmountedDeviceAbsent()
        {
            string table = Table("/dev/sdb1 /media/alyx/USB vfat rw,nosuid 0 0");
            Func<string, bool?> disks = Disks(new Dictionary<string, bool?> { { "sdb", true }, { "sde", true } });

            IList<RemovableMountEntry> entries = RemovableMountParser.Parse(table, disks);

            SelfCheckAssert.Equal(1, entries.Count, "only the mounted device is listed");
            SelfCheckAssert.Equal("/dev/sdb1", entries[0].Device, "the mounted device");
        }

        // A mountinfo line has optional fields and a " - " separator. The root line is excluded by path, not by format.
        private static void MountinfoFormat()
        {
            string table = Table(
                "25 1 8:2 / / rw,relatime shared:1 - ext4 /dev/mmcblk0p2 rw",
                "36 25 8:17 / /media/alyx/USB rw,nosuid,nodev shared:5 - vfat /dev/sdb1 rw,uid=1000",
                "37 25 8:33 / /media/alyx/My\\040Disk rw,nosuid - exfat /dev/sdc1 rw",
                "38 25 0:31 / /run/user/1000/doc rw - fuse.portal portal rw");

            IList<RemovableMountEntry> entries = RemovableMountParser.Parse(table, StandardDisks());

            SelfCheckAssert.Equal(2, entries.Count, "mountinfo entries listed");
            SelfCheckAssert.Equal("USB", entries[0].Label, "mountinfo first label");
            SelfCheckAssert.Equal("/dev/sdb1", entries[0].Device, "mountinfo first source (after the separator)");
            SelfCheckAssert.Equal("vfat", entries[0].FileSystem, "mountinfo first type");
            SelfCheckAssert.Equal("My Disk", entries[1].Label, "mountinfo escaped label");
        }

        // A CR at the end of a line is trimmed. A repeated mount point (a bind mount) is listed once. Short or empty lines are skipped.
        private static void DuplicatesAndMalformed()
        {
            string table = Table(
                "/dev/sdb1 /media/alyx/USB vfat rw 0 0\r",
                "/dev/sdb1 /media/alyx/USB vfat rw 0 0",
                "",
                "garbage",
                "/dev/sdb1",
                "   ",
                "/dev/sdb1 /media/alyx/USB vfat rw 0 0");

            IList<RemovableMountEntry> entries = RemovableMountParser.Parse(table, StandardDisks());

            SelfCheckAssert.Equal(1, entries.Count, "one entry for one mount point");
            SelfCheckAssert.Equal("/media/alyx/USB", entries[0].MountPath, "the mount path");
        }

        // With no flag (null delegate, or a delegate that knows nothing), only the desktop automount roots are listed.
        // The fixed disk under /media is listed here because its flag is unknown; the removable stick under /mnt is not.
        private static void UnknownRemovableFlag()
        {
            IList<RemovableMountEntry> withNull = RemovableMountParser.Parse(ProcMounts(), null);
            SelfCheckAssert.Equal(3, withNull.Count, "entries with no removable delegate");
            SelfCheckAssert.Equal("/media/alyx/Internal", withNull[0].MountPath, "no delegate: unknown flag under /media (table order)");
            SelfCheckAssert.Equal("/media/alyx/My USB", withNull[1].MountPath, "no delegate: second");
            SelfCheckAssert.Equal("/run/media/alyx/XBOX", withNull[2].MountPath, "no delegate: third");

            IList<RemovableMountEntry> unknownDisks = RemovableMountParser.Parse(ProcMounts(), Disks(new Dictionary<string, bool?>()));
            SelfCheckAssert.Equal(3, unknownDisks.Count, "entries when every flag is unknown");
            foreach (RemovableMountEntry entry in unknownDisks)
            {
                SelfCheckAssert.True(entry.MountPath != "/mnt/stick", "/mnt with an unknown flag must not be listed");
            }
        }

        private static void EmptyAndNull()
        {
            SelfCheckAssert.Equal(0, RemovableMountParser.Parse(null, StandardDisks()).Count, "null table");
            SelfCheckAssert.Equal(0, RemovableMountParser.Parse(string.Empty, StandardDisks()).Count, "empty table");
            SelfCheckAssert.Equal(0, RemovableMountParser.ToListItems(null).Count, "null entries give no items");
        }

        // The menu shape the Resigner uses: Name "label (root/)" and Value "root/".
        private static void ListItemsShape()
        {
            IList<ListItem> items = RemovableMountParser.ToListItems(RemovableMountParser.Parse(ProcMounts(), StandardDisks()));

            SelfCheckAssert.Equal(3, items.Count, "items");
            SelfCheckAssert.Equal("My USB (/media/alyx/My USB/)", items[0].Name, "first item name");
            SelfCheckAssert.Equal("/media/alyx/My USB/", items[0].Value, "first item value (root with trailing separator)");
            SelfCheckAssert.Equal("/mnt/stick/", items[2].Value, "third item value");
        }
    }
}
#endif
