using System;
using System.Collections.Generic;
using System.IO;

namespace ArisenStudio.Services.Extra
{
    /// <summary>
    /// The reads behind the local roots of the File Manager. It reads DriveInfo on Windows and, on Linux, the mount table
    /// and /sys/block through RemovableMountsIo (usb-devices draft), then hands the values to LocalRootsChooser. It starts
    /// no process, calls no udev and makes no network call. Never throws: unreadable inputs give an empty or shorter list.
    /// </summary>
    public static class LocalRootsIo
    {
        /// <summary>
        /// The local roots for this machine, in display order, each with a trailing separator.
        /// </summary>
        /// <param name="showAllMounts">Linux only. False: removable mounts only (default). True: every /dev/ block mount.</param>
        public static IList<string> Read(bool showAllMounts)
        {
            if (Path.DirectorySeparatorChar == '\\')
            {
                return LocalRootsChooser.ChooseWindows(ReadWindowsDrives());
            }

            return LocalRootsChooser.ChooseLinux(
                ReadHomeFolder(),
                RemovableMountsIo.ReadMountTable(),
                showAllMounts,
                RemovableMountsIo.IsRemovableDisk);
        }

        private static IList<LocalDriveSnapshot> ReadWindowsDrives()
        {
            List<LocalDriveSnapshot> drives = new List<LocalDriveSnapshot>();
            DriveInfo[] all;

            try
            {
                all = DriveInfo.GetDrives();
            }
            catch (IOException)
            {
                return drives;
            }
            catch (UnauthorizedAccessException)
            {
                return drives;
            }

            foreach (DriveInfo drive in all)
            {
                bool ready;

                try
                {
                    ready = drive.IsReady;
                }
                catch (IOException)
                {
                    ready = false;
                }
                catch (UnauthorizedAccessException)
                {
                    ready = false;
                }

                drives.Add(new LocalDriveSnapshot(drive.Name, ready));
            }

            return drives;
        }

        private static string ReadHomeFolder()
        {
            try
            {
                return Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            }
            catch (Exception)
            {
                return null;
            }
        }
    }
}
