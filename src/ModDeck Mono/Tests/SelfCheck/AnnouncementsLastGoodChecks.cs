#if SELFCHECK
using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using ArisenStudio.Io;
using ArisenStudio.Services.Adapters;

namespace ArisenStudio.Tests.SelfCheck
{
    /// <summary>
    /// Self-checks for AnnouncementsLastGood. Every folder is a new folder under Path.GetTempPath().
    /// No check touches UserFolders.AppData, the network or a window.
    /// The expected text is written with \u escapes, so this file stays ASCII.
    /// </summary>
    internal static class AnnouncementsLastGoodChecks
    {
        public static void AddTo(List<SelfCheckCase> cases)
        {
            cases.Add(new SelfCheckCase("AnnouncementsLastGood.DefaultOff", CheckDefaultOff));
            cases.Add(new SelfCheckCase("AnnouncementsLastGood.RoundTrip", CheckRoundTrip));
            cases.Add(new SelfCheckCase("AnnouncementsLastGood.Overwrite", CheckOverwrite));
            cases.Add(new SelfCheckCase("AnnouncementsLastGood.Missing", CheckMissing));
            cases.Add(new SelfCheckCase("AnnouncementsLastGood.BadArguments", CheckBadArguments));
            cases.Add(new SelfCheckCase("AnnouncementsLastGood.TempOnly", CheckTempOnly));
        }

        private static string NewTempFolder()
        {
            return Path.Combine(Path.GetTempPath(), "arisen-selfcheck-" + Guid.NewGuid().ToString("N"));
        }

        private static void DeleteFolder(string folder)
        {
            try
            {
                if (Directory.Exists(folder))
                {
                    Directory.Delete(folder, true);
                }
            }
            catch (IOException)
            {
                // A leftover temp folder in the system temp path is harmless.
            }
            catch (UnauthorizedAccessException)
            {
                // Same as above.
            }
        }

        // Disabled (the port default): Save writes nothing and Load returns null, even when a copy is on disk.
        private static void CheckDefaultOff()
        {
            string folder = NewTempFolder();
            try
            {
                AnnouncementsLastGood off = new AnnouncementsLastGood(false);
                SelfCheckAssert.True(!off.Enabled, "Enabled is false by default in the port");
                SelfCheckAssert.True(!off.Save(folder, "[]"), "Save returns false when disabled");
                SelfCheckAssert.True(!Directory.Exists(folder), "Save creates nothing when disabled");

                Directory.CreateDirectory(folder);
                File.WriteAllText(Path.Combine(folder, AnnouncementsLastGood.FileName), "[]", new UTF8Encoding(false));
                SelfCheckAssert.True(off.Load(folder) == null, "Load returns null when disabled, even with a file present");
            }
            finally
            {
                DeleteFolder(folder);
            }
        }

        // Enabled: the text comes back unchanged, including a non-ASCII character (U+2019 is E2 80 99 in UTF-8).
        private static void CheckRoundTrip()
        {
            string folder = NewTempFolder();
            try
            {
                AnnouncementsLastGood on = new AnnouncementsLastGood(true);
                string json = "[{\"Id\":1,\"Title\":\"A\u2019B\"}]";
                SelfCheckAssert.True(on.Save(folder, json), "Save returns true when enabled");
                SelfCheckAssert.True(File.Exists(Path.Combine(folder, AnnouncementsLastGood.FileName)), "the copy file exists");
                SelfCheckAssert.Equal(json, on.Load(folder), "Load returns what Save wrote");
            }
            finally
            {
                DeleteFolder(folder);
            }
        }

        // A second Save replaces the first, and no temp file is left behind.
        private static void CheckOverwrite()
        {
            string folder = NewTempFolder();
            try
            {
                AnnouncementsLastGood on = new AnnouncementsLastGood(true);
                SelfCheckAssert.True(on.Save(folder, "[1]"), "first Save");
                SelfCheckAssert.True(on.Save(folder, "[2]"), "second Save");
                SelfCheckAssert.Equal("[2]", on.Load(folder), "Load returns the newer copy");
                SelfCheckAssert.Equal(0, Directory.GetFiles(folder, "*.tmp-*").Length, "no temp file left after Save");
            }
            finally
            {
                DeleteFolder(folder);
            }
        }

        // No copy yet, or the folder does not exist: Load returns null and does not throw.
        private static void CheckMissing()
        {
            string folder = NewTempFolder();
            AnnouncementsLastGood on = new AnnouncementsLastGood(true);
            SelfCheckAssert.True(on.Load(folder) == null, "Load on a folder that does not exist");
            SelfCheckAssert.True(!Directory.Exists(folder), "Load does not create the folder");
        }

        // Empty or null arguments return false or null and never throw.
        private static void CheckBadArguments()
        {
            string folder = NewTempFolder();
            try
            {
                AnnouncementsLastGood on = new AnnouncementsLastGood(true);
                SelfCheckAssert.True(!on.Save(null, "[]"), "Save with a null folder");
                SelfCheckAssert.True(!on.Save("", "[]"), "Save with an empty folder");
                SelfCheckAssert.True(!on.Save(folder, null), "Save with null text");
                SelfCheckAssert.True(!on.Save(folder, ""), "Save with empty text");
                SelfCheckAssert.True(on.Load(null) == null, "Load with a null folder");
                SelfCheckAssert.True(on.Load("") == null, "Load with an empty folder");
            }
            finally
            {
                DeleteFolder(folder);
            }
        }

        // The check folders are under the system temp path and never under the user data folder.
        private static void CheckTempOnly()
        {
            string folder = NewTempFolder();
            SelfCheckAssert.True(folder.StartsWith(Path.GetTempPath(), StringComparison.Ordinal), "check folder is under the temp path");
            SelfCheckAssert.True(!folder.StartsWith(UserFolders.AppData, StringComparison.OrdinalIgnoreCase), "check folder is not the user data folder");
        }
    }
}
#endif
