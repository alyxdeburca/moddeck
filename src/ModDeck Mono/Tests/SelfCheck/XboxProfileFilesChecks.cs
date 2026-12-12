#if SELFCHECK
using System;
using System.Collections.Generic;
using System.IO;
using ArisenStudio.Io;
using ArisenStudio.Services.Extra;

namespace ArisenStudio.Tests.SelfCheck
{
    /// <summary>
    /// Offline checks for XboxProfileFiles, the file and folder part of the old "Add Profile Details" action.
    /// The copy check writes under a new folder in Path.GetTempPath(), named with a new GUID. The checks delete nothing and
    /// leave that folder for the OS to clear. No dialog is shown and no console or network is used.
    /// Registration: XboxProfileFilesChecks.AddTo(cases) in SelfCheckRunner.Run, and this file in the csproj.
    /// </summary>
    internal static class XboxProfileFilesChecks
    {
        private static readonly DateTime Stamp = new DateTime(2026, 11, 12, 9, 30, 5);

        public static void AddTo(List<SelfCheckCase> cases)
        {
            cases.Add(new SelfCheckCase("Xbox.ProfileFiles.FileNameOf", FileNameOfChecks));
            cases.Add(new SelfCheckCase("Xbox.ProfileFiles.SafeName", SafeNameChecks));
            cases.Add(new SelfCheckCase("Xbox.ProfileFiles.ProfileFolder.NoBackslash", ProfileFolderChecks));
            cases.Add(new SelfCheckCase("Xbox.ProfileFiles.BackupName.OldNaming", BackupNameChecks));
            cases.Add(new SelfCheckCase("Xbox.ProfileFiles.CreateBackup.NoOverwrite", CreateBackupChecks));
        }

        private static void ExpectThrow<T>(Action body, string what) where T : Exception
        {
            try
            {
                body();
            }
            catch (Exception ex)
            {
                if (ex is T)
                {
                    return;
                }

                throw new SelfCheckFailure(what + " threw " + ex.GetType().Name + " instead of " + typeof(T).Name);
            }

            throw new SelfCheckFailure(what + " did not throw " + typeof(T).Name);
        }

        private static void FileNameOfChecks()
        {
            SelfCheckAssert.Equal("FFFE07D1", XboxProfileFiles.FileNameOf("/tmp/profiles/FFFE07D1"), "FileNameOf (slash path)");
            SelfCheckAssert.Equal("Profile.bin", XboxProfileFiles.FileNameOf("C:\\Users\\me\\Profile.bin"), "FileNameOf (backslash path)");
            SelfCheckAssert.Equal("Profile.bin", XboxProfileFiles.FileNameOf("Profile.bin"), "FileNameOf (bare name)");
            SelfCheckAssert.Equal(string.Empty, XboxProfileFiles.FileNameOf("/tmp/profiles/"), "FileNameOf (trailing separator)");
            ExpectThrow<ArgumentNullException>(delegate () { XboxProfileFiles.FileNameOf(null); }, "FileNameOf(null)");
        }

        private static void SafeNameChecks()
        {
            SelfCheckAssert.True(XboxProfileFiles.IsSafeName("FFFE07D1"), "a plain profile id is safe");
            SelfCheckAssert.True(XboxProfileFiles.IsSafeName("Profile 1.bin"), "a name with a space and a dot is safe");
            SelfCheckAssert.True(!XboxProfileFiles.IsSafeName(null), "null is not safe");

            string[] unsafeNames = { string.Empty, "   ", ".", "..", "a\\b", "a/b", "a:b", "a*b", "a?b", "name.", "name " };
            foreach (string bad in unsafeNames)
            {
                SelfCheckAssert.True(!XboxProfileFiles.IsSafeName(bad), "unsafe name accepted: [" + bad + "]");
            }
        }

        private static void ProfileFolderChecks()
        {
            // A backslash is the separator on Windows, so this check has nothing to say there.
            if (Path.DirectorySeparatorChar == '\\')
            {
                return;
            }

            string folder = XboxProfileFiles.ProfileFolder(UserFolders.XboxProfiles, "FFFE07D1");
            SelfCheckAssert.True(folder.IndexOf('\\') < 0, "ProfileFolder has a backslash: " + folder);
            SelfCheckAssert.Equal(Path.Combine(UserFolders.XboxProfiles, "FFFE07D1"), folder, "ProfileFolder under UserFolders.XboxProfiles");
            SelfCheckAssert.Equal("/tmp/Xbox Profiles/NAME", XboxProfileFiles.ProfileFolder("/tmp/Xbox Profiles/", "NAME"), "ProfileFolder with a trailing separator");
            SelfCheckAssert.Equal("/tmp/Xbox Profiles/NAME", XboxProfileFiles.ProfileFolder("/tmp/Xbox Profiles", "NAME"), "ProfileFolder without a trailing separator");
            ExpectThrow<ArgumentException>(delegate () { XboxProfileFiles.ProfileFolder("/tmp", "a/b"); }, "ProfileFolder with a separator in the name");
            ExpectThrow<ArgumentException>(delegate () { XboxProfileFiles.ProfileFolder(string.Empty, "NAME"); }, "ProfileFolder with an empty folder");
        }

        private static void BackupNameChecks()
        {
            SelfCheckAssert.Equal("FFFE07D120261112093005.bak", XboxProfileFiles.BackupFileName("FFFE07D1", Stamp, 1), "first backup name (old naming)");
            SelfCheckAssert.Equal("FFFE07D120261112093005_2.bak", XboxProfileFiles.BackupFileName("FFFE07D1", Stamp, 2), "second backup name in the same second");
            ExpectThrow<ArgumentOutOfRangeException>(delegate () { XboxProfileFiles.BackupFileName("FFFE07D1", Stamp, 0); }, "copy 0");
            ExpectThrow<ArgumentException>(delegate () { XboxProfileFiles.BackupFileName("a/b", Stamp, 1); }, "backup of an unsafe name");

            if (Path.DirectorySeparatorChar == '\\')
            {
                return;
            }

            SelfCheckAssert.Equal("/tmp/Xbox Profiles/FFFE07D1/FFFE07D120261112093005.bak", XboxProfileFiles.BackupPath("/tmp/Xbox Profiles", "FFFE07D1", Stamp, 1), "BackupPath");
        }

        private static void CreateBackupChecks()
        {
            string root = Path.Combine(Path.GetTempPath(), "arisen-selfcheck-xbox-profile-" + Guid.NewGuid().ToString("N"));
            string profiles = Path.Combine(root, "Xbox Profiles");
            string source = Path.Combine(root, "incoming", "FFFE07D1");

            Directory.CreateDirectory(Path.GetDirectoryName(source));
            File.WriteAllText(source, "first copy");

            string first = XboxProfileFiles.CreateBackup(source, profiles, "FFFE07D1", Stamp);
            SelfCheckAssert.Equal(Path.Combine(profiles, "FFFE07D1", "FFFE07D120261112093005.bak"), first, "first backup path");
            SelfCheckAssert.Equal("first copy", File.ReadAllText(first), "first backup content");

            // Same second, changed source: the second copy must get a new name and the first must stay as it was.
            File.WriteAllText(source, "second copy");
            string second = XboxProfileFiles.CreateBackup(source, profiles, "FFFE07D1", Stamp);
            SelfCheckAssert.Equal(Path.Combine(profiles, "FFFE07D1", "FFFE07D120261112093005_2.bak"), second, "second backup path in the same second");
            SelfCheckAssert.Equal("first copy", File.ReadAllText(first), "first backup must not be overwritten");
            SelfCheckAssert.Equal("second copy", File.ReadAllText(second), "second backup content");

            ExpectThrow<FileNotFoundException>(delegate () { XboxProfileFiles.CreateBackup(Path.Combine(root, "missing"), profiles, "FFFE07D1", Stamp); }, "missing source");
            ExpectThrow<ArgumentException>(delegate () { XboxProfileFiles.CreateBackup(source, profiles, "a:b", Stamp); }, "backup with an unsafe name");
        }
    }
}
#endif
