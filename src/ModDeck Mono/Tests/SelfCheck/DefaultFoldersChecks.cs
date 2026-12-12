#if SELFCHECK
using System;
using System.Collections.Generic;
using System.IO;
using ArisenStudio.Io;

namespace ArisenStudio.Tests.SelfCheck
{
    /// <summary>
    /// Default local folder checks: the pure choice (DefaultLocalFolder.Resolve) on real temporary folders, and the
    /// environment read (DefaultLocalFolder.Current). Each case makes its own temporary folder under the system temp
    /// folder and deletes it afterwards. The resolver itself creates nothing; the check counts entries to prove that.
    /// Registration: add <c>DefaultFolderChecks.AddTo(cases);</c> to SelfCheckRunner.Run after
    /// FakeServerPs3ControlChecks.AddTo, and add <c>Io\DefaultLocalFolder.cs</c> and <c>Tests\SelfCheck\DefaultFoldersChecks.cs</c>
    /// to the csproj.
    /// </summary>
    internal static class DefaultFolderChecks
    {
        public static void AddTo(List<SelfCheckCase> cases)
        {
            cases.Add(new SelfCheckCase("DefaultFolder.Resolve.DesktopWhenExists", DesktopWhenExists));
            cases.Add(new SelfCheckCase("DefaultFolder.Resolve.HomeWhenDesktopMissing", HomeWhenDesktopMissing));
            cases.Add(new SelfCheckCase("DefaultFolder.Resolve.CurrentWhenNeitherExists", CurrentWhenNeitherExists));
            cases.Add(new SelfCheckCase("DefaultFolder.Resolve.FileIsNotAFolder", FileIsNotAFolder));
            cases.Add(new SelfCheckCase("DefaultFolder.Resolve.RelativeAndEmptyIgnored", RelativeAndEmptyIgnored));
            cases.Add(new SelfCheckCase("DefaultFolder.Resolve.CreatesNothing", CreatesNothing));
            cases.Add(new SelfCheckCase("DefaultFolder.Resolve.NullTestThrows", NullTestThrows));
            cases.Add(new SelfCheckCase("DefaultFolder.Current.RootedOrEmptyAndExisting", CurrentRootedOrEmptyAndExisting));
        }

        private static void DesktopWhenExists()
        {
            WithTempRoot(root =>
            {
                string desktop = MakeFolder(root, "desk");
                string home = MakeFolder(root, "home");

                string chosen = DefaultLocalFolder.Resolve(desktop, home, root, Directory.Exists);
                SelfCheckAssert.Equal(desktop, chosen, "Desktop exists, so it should be chosen");
            });
        }

        private static void HomeWhenDesktopMissing()
        {
            WithTempRoot(root =>
            {
                string desktop = Path.Combine(root, "desk-missing");
                string home = MakeFolder(root, "home");

                string chosen = DefaultLocalFolder.Resolve(desktop, home, root, Directory.Exists);
                SelfCheckAssert.Equal(home, chosen, "Desktop is missing, so the home folder should be chosen");
            });
        }

        private static void CurrentWhenNeitherExists()
        {
            WithTempRoot(root =>
            {
                string desktop = Path.Combine(root, "desk-missing");
                string home = Path.Combine(root, "home-missing");

                string chosen = DefaultLocalFolder.Resolve(desktop, home, root, Directory.Exists);
                SelfCheckAssert.Equal(root, chosen, "neither exists, so the current folder should be chosen");
            });
        }

        private static void FileIsNotAFolder()
        {
            WithTempRoot(root =>
            {
                string desktopFile = Path.Combine(root, "desk-file");
                File.WriteAllText(desktopFile, "not a folder");
                string home = MakeFolder(root, "home");

                string chosen = DefaultLocalFolder.Resolve(desktopFile, home, root, Directory.Exists);
                SelfCheckAssert.Equal(home, chosen, "a file named like the Desktop is not a folder, so home should be chosen");
            });
        }

        private static void RelativeAndEmptyIgnored()
        {
            string chosen = DefaultLocalFolder.Resolve("Desktop", string.Empty, "relative-current", Directory.Exists);
            SelfCheckAssert.Equal(string.Empty, chosen, "relative and empty values must not become the default");

            string none = DefaultLocalFolder.Resolve(null, null, null, Directory.Exists);
            SelfCheckAssert.Equal(string.Empty, none, "no usable value should give an empty result");
        }

        private static void CreatesNothing()
        {
            WithTempRoot(root =>
            {
                string desktop = Path.Combine(root, "desk-missing");
                string home = Path.Combine(root, "home-missing");
                int before = Directory.GetFileSystemEntries(root).Length;

                _ = DefaultLocalFolder.Resolve(desktop, home, root, Directory.Exists);

                SelfCheckAssert.True(!Directory.Exists(desktop), "Resolve must not create the Desktop folder");
                SelfCheckAssert.True(!Directory.Exists(home), "Resolve must not create the home folder");
                SelfCheckAssert.Equal(before, Directory.GetFileSystemEntries(root).Length, "Resolve must not create any entry");
            });
        }

        private static void NullTestThrows()
        {
            bool threw = false;
            try
            {
                _ = DefaultLocalFolder.Resolve("a", "b", "c", null);
            }
            catch (ArgumentNullException)
            {
                threw = true;
            }

            SelfCheckAssert.True(threw, "a null existence test is a programming error and must throw");
        }

        private static void CurrentRootedOrEmptyAndExisting()
        {
            // Reads the environment only; nothing is created. An empty result is acceptable on a machine with no usable folder.
            string current = DefaultLocalFolder.Current();
            if (current.Length == 0)
            {
                return;
            }

            SelfCheckAssert.True(Path.IsPathRooted(current), "Current must be rooted, got: " + current);
            SelfCheckAssert.True(Directory.Exists(current), "Current must be an existing folder, got: " + current);
        }

        private static void WithTempRoot(Action<string> body)
        {
            string root = Path.Combine(Path.GetTempPath(), "arisen-defaultfolder-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(root);

            try
            {
                body(root);
            }
            finally
            {
                // Only the folder this check made is removed.
                if (Directory.Exists(root))
                {
                    Directory.Delete(root, true);
                }
            }
        }

        private static string MakeFolder(string root, string name)
        {
            string path = Path.Combine(root, name);
            Directory.CreateDirectory(path);
            return path;
        }
    }
}
#endif
