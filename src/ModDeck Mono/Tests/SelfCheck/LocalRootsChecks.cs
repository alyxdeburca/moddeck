#if SELFCHECK
using System;
using System.Collections.Generic;
using ArisenStudio.Services.Extra;

namespace ArisenStudio.Tests.SelfCheck
{
    /// <summary>
    /// Offline checks for LocalRootsChooser. They use canned /proc/mounts and mountinfo text, a fake removable table in
    /// place of /sys/block, and canned Windows drive snapshots. No file, drive or process is touched.
    /// Each expected value is a list joined with " | ". Every root ends with a separator.
    /// Registration: add <c>LocalRootsChecks.AddTo(cases);</c> to SelfCheckRunner.Run after IntegrationChecks.AddTo, and
    /// add <c>Tests\SelfCheck\LocalRootsChecks.cs</c> to the csproj. Needs the usb-devices draft (RemovableMountParser).
    /// </summary>
    internal static class LocalRootsChecks
    {
        private const string Home = "/home/alyx";

        // /proc/mounts format. The root and boot partitions, a fixed disk under /mnt, a removable USB stick with an escaped
        // space, a card of unknown removable state under /media, a snap loop image, and the pseudo mounts.
        private const string ProcMounts =
            "/dev/sda2 / ext4 rw,relatime 0 0\n" +
            "proc /proc proc rw,nosuid,nodev,noexec 0 0\n" +
            "sysfs /sys sysfs rw,nosuid 0 0\n" +
            "tmpfs /run tmpfs rw,nosuid 0 0\n" +
            "/dev/sda1 /boot/firmware vfat rw 0 0\n" +
            "/dev/sdb1 /media/alyx/My\\040USB vfat rw,nosuid 0 0\n" +
            "/dev/sdc1 /mnt/fixed ext4 rw 0 0\n" +
            "/dev/sdd1 /media/alyx/Cam vfat rw 0 0\n" +
            "/dev/loop3 /snap/core/16928 squashfs ro 0 0\n" +
            "cgroup2 /sys/fs/cgroup cgroup2 rw 0 0\n" +
            "tmpfs /run/user/1000 tmpfs rw 0 0\n";

        // Only pseudo mounts and the root: nothing but home and "/" may come out of this.
        private const string PseudoOnly =
            "proc /proc proc rw 0 0\n" +
            "sysfs /sys sysfs rw 0 0\n" +
            "none /sys/kernel/debug debugfs rw 0 0\n" +
            "tmpfs /run tmpfs rw 0 0\n" +
            "cgroup2 /sys/fs/cgroup cgroup2 rw 0 0\n" +
            "/dev/sda2 / ext4 rw 0 0\n";

        // /proc/self/mountinfo format: fields before " - ", then type and source after it.
        private const string MountInfo =
            "22 1 8:1 / / rw,relatime shared:1 - ext4 /dev/root rw\n" +
            "36 22 8:65 / /mnt/usb rw,nosuid shared:5 - vfat /dev/sde1 rw\n" +
            "37 22 0:31 / /proc rw shared:12 - proc proc rw\n";

        public static void AddTo(List<SelfCheckCase> cases)
        {
            cases.Add(new SelfCheckCase("LocalRoots.Linux.Default.RemovableOnly", DefaultRemovableOnly));
            cases.Add(new SelfCheckCase("LocalRoots.Linux.AllMounts.EveryDeviceMountButLoop", AllMountsEveryDeviceButLoop));
            cases.Add(new SelfCheckCase("LocalRoots.Linux.PseudoMountsNeverListed", PseudoMountsNeverListed));
            cases.Add(new SelfCheckCase("LocalRoots.Linux.MountInfoFormat", MountInfoFormat));
            cases.Add(new SelfCheckCase("LocalRoots.Linux.DuplicatesAndMalformedLines", DuplicatesAndMalformedLines));
            cases.Add(new SelfCheckCase("LocalRoots.Linux.HomeNullOrRelativeSkipped", HomeNullOrRelativeSkipped));
            cases.Add(new SelfCheckCase("LocalRoots.Linux.HomeIsRootOrTrailingSlash", HomeIsRootOrTrailingSlash));
            cases.Add(new SelfCheckCase("LocalRoots.Linux.EmptyTable", EmptyTable));
            cases.Add(new SelfCheckCase("LocalRoots.Windows.ReadyDrivesOnly", WindowsReadyDrivesOnly));
            cases.Add(new SelfCheckCase("LocalRoots.Windows.NullAndRootSeparator", WindowsNullAndRootSeparator));
        }

        // Fake /sys/block/<disk>/removable: sdb removable, sdc fixed, sdd unknown, sde removable, sda absent (unknown).
        private static bool? FakeRemovable(string disk)
        {
            switch (disk)
            {
                case "sdb":
                    return true;
                case "sdc":
                    return false;
                case "sde":
                    return true;
                default:
                    return null;
            }
        }

        private static string Join(IList<string> items)
        {
            return string.Join(" | ", items);
        }

        // Default: home, "/", then the removable mounts. sdc is fixed (excluded); sdd is unknown but under /media (listed);
        // sda is unknown and not under an automount root (excluded); the loop and pseudo mounts never count.
        private static void DefaultRemovableOnly()
        {
            IList<string> roots = LocalRootsChooser.ChooseLinux(Home, ProcMounts, false, FakeRemovable);

            SelfCheckAssert.Equal("/home/alyx/ | / | /media/alyx/My USB/ | /media/alyx/Cam/", Join(roots), "default local roots");
        }

        // Every /dev/ block mount in table order (root de-duplicated, loop image skipped, pseudo mounts skipped).
        private static void AllMountsEveryDeviceButLoop()
        {
            IList<string> roots = LocalRootsChooser.ChooseLinux(Home, ProcMounts, true, FakeRemovable);

            SelfCheckAssert.Equal(
                "/home/alyx/ | / | /boot/firmware/ | /media/alyx/My USB/ | /mnt/fixed/ | /media/alyx/Cam/",
                Join(roots),
                "show-all local roots");
        }

        // With only pseudo mounts in the table, both modes give home and "/" and nothing else.
        private static void PseudoMountsNeverListed()
        {
            SelfCheckAssert.Equal("/home/alyx/ | /", Join(LocalRootsChooser.ChooseLinux(Home, PseudoOnly, false, FakeRemovable)), "removable mode, pseudo only");
            SelfCheckAssert.Equal("/home/alyx/ | /", Join(LocalRootsChooser.ChooseLinux(Home, PseudoOnly, true, FakeRemovable)), "show-all mode, pseudo only");
        }

        // mountinfo lines: /dev/root gives "/" (dropped as a duplicate of the root), sde1 is removable under /mnt, and
        // the proc line is a pseudo mount.
        private static void MountInfoFormat()
        {
            IList<string> roots = LocalRootsChooser.ChooseLinux(Home, MountInfo, false, FakeRemovable);

            SelfCheckAssert.Equal("/home/alyx/ | / | /mnt/usb/", Join(roots), "mountinfo local roots");
        }

        // The same mount twice is listed once, a line with one field is skipped, and an escaped space is decoded.
        private static void DuplicatesAndMalformedLines()
        {
            string table =
                "garbage\n" +
                "/dev/sdb1\n" +
                "/dev/sdb1 /media/alyx/My\\040USB vfat rw 0 0\n" +
                "/dev/sdb1 /media/alyx/My\\040USB vfat rw 0 0\n";

            IList<string> roots = LocalRootsChooser.ChooseLinux(Home, table, false, FakeRemovable);

            SelfCheckAssert.Equal("/home/alyx/ | / | /media/alyx/My USB/", Join(roots), "duplicates and malformed lines");
        }

        // A null home folder, and a relative one, are skipped. Removable mounts still appear.
        private static void HomeNullOrRelativeSkipped()
        {
            string table = "/dev/sdd1 /media/alyx/Cam vfat rw 0 0\n/dev/sdc1 /mnt/fixed ext4 rw 0 0\n";

            SelfCheckAssert.Equal("/ | /media/alyx/Cam/", Join(LocalRootsChooser.ChooseLinux(null, table, false, FakeRemovable)), "null home");
            SelfCheckAssert.Equal("/", Join(LocalRootsChooser.ChooseLinux("alyx", null, false, FakeRemovable)), "relative home");
        }

        // A home folder of "/" is listed once. A home folder given with a trailing slash is not doubled.
        private static void HomeIsRootOrTrailingSlash()
        {
            SelfCheckAssert.Equal("/", Join(LocalRootsChooser.ChooseLinux("/", null, false, null)), "home is root");
            SelfCheckAssert.Equal("/home/alyx/ | /", Join(LocalRootsChooser.ChooseLinux("/home/alyx/", null, false, null)), "home with trailing slash");
        }

        // No mount table (null or empty): home and "/" only, in both modes.
        private static void EmptyTable()
        {
            SelfCheckAssert.Equal("/home/alyx/ | /", Join(LocalRootsChooser.ChooseLinux(Home, null, false, null)), "null table");
            SelfCheckAssert.Equal("/home/alyx/ | /", Join(LocalRootsChooser.ChooseLinux(Home, string.Empty, true, null)), "empty table, show-all");
        }

        // Windows: every ready drive in order; the not-ready drive (empty card reader, say) is skipped.
        private static void WindowsReadyDrivesOnly()
        {
            List<LocalDriveSnapshot> drives = new List<LocalDriveSnapshot>
            {
                new LocalDriveSnapshot(@"C:\", true),
                new LocalDriveSnapshot(@"D:\", false),
                new LocalDriveSnapshot(@"E:\", true),
            };

            SelfCheckAssert.Equal(@"C:\ | E:\", Join(LocalRootsChooser.ChooseWindows(drives)), "ready drives");
        }

        // Windows: a root given without its backslash gets one. A null list gives an empty list.
        private static void WindowsNullAndRootSeparator()
        {
            List<LocalDriveSnapshot> drives = new List<LocalDriveSnapshot> { new LocalDriveSnapshot("F:", true) };

            SelfCheckAssert.Equal(@"F:\", Join(LocalRootsChooser.ChooseWindows(drives)), "root separator added");
            SelfCheckAssert.Equal(string.Empty, Join(LocalRootsChooser.ChooseWindows(null)), "null drive list");
        }
    }
}
#endif
