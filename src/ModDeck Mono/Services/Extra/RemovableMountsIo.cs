using ArisenStudio.Extensions;
using System;
using System.Collections.Generic;
using System.IO;

namespace ArisenStudio.Services.Extra
{
    /// <summary>
    /// The file reads behind the removable-media list. On Linux it reads /proc/self/mountinfo (or /proc/mounts when that is
    /// missing) and /sys/block/&lt;disk&gt;/removable, then hands the text to RemovableMountParser. It starts no process,
    /// calls no udev and makes no network call. On Windows it lists the ready removable drives, as the old default did
    /// (GameSaveResigner.cs DefaultUsbDevices in the port). If the mount table cannot be read, the list is empty.
    /// </summary>
    public static class RemovableMountsIo
    {
        public const string MountInfoFile = "/proc/self/mountinfo";

        public const string MountsFile = "/proc/mounts";

        public const string SysBlockFolder = "/sys/block";

        /// <summary>
        /// The USB or removable devices to offer in "Save to Device". Name is shown, Value is the root folder.
        /// </summary>
        public static IList<ListItem> GetUsbDevices()
        {
            if (Path.DirectorySeparatorChar == '\\')
            {
                return WindowsRemovableDrives();
            }

            return RemovableMountParser.ToListItems(RemovableMountParser.Parse(ReadMountTable(), IsRemovableDisk));
        }

        /// <summary>
        /// The text of the mount table, or null when neither file can be read.
        /// </summary>
        public static string ReadMountTable()
        {
            return ReadTextOrNull(MountInfoFile) ?? ReadTextOrNull(MountsFile);
        }

        /// <summary>
        /// Reads /sys/block/&lt;disk&gt;/removable: "1" gives true, "0" gives false, anything else or a missing file gives null.
        /// </summary>
        public static bool? IsRemovableDisk(string diskName)
        {
            if (string.IsNullOrEmpty(diskName))
            {
                return null;
            }

            string text = ReadTextOrNull(Path.Combine(SysBlockFolder, diskName, "removable"));

            if (text == null)
            {
                return null;
            }

            string value = text.Trim();

            if (value == "1")
            {
                return true;
            }

            if (value == "0")
            {
                return false;
            }

            return null;
        }

        private static string ReadTextOrNull(string path)
        {
            try
            {
                return File.Exists(path) ? File.ReadAllText(path) : null;
            }
            catch (IOException)
            {
                return null;
            }
            catch (UnauthorizedAccessException)
            {
                return null;
            }
        }

        // Windows: the same rule as the port's GameSaveResigner.DefaultUsbDevices (removable and ready).
        private static IList<ListItem> WindowsRemovableDrives()
        {
            List<ListItem> devices = new List<ListItem>();

            foreach (DriveInfo drive in DriveInfo.GetDrives())
            {
                try
                {
                    if (drive.DriveType == DriveType.Removable && drive.IsReady)
                    {
                        string label = drive.VolumeLabel;
                        devices.Add(new ListItem
                        {
                            Name = string.IsNullOrEmpty(label) ? drive.Name : label + " (" + drive.Name + ")",
                            Value = drive.RootDirectory.FullName
                        });
                    }
                }
                catch (IOException)
                {
                }
                catch (UnauthorizedAccessException)
                {
                }
            }

            return devices;
        }
    }
}
