#if SELFCHECK
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using ArisenStudio.Runtime;

namespace ArisenStudio.Tests.SelfCheck
{
    /// <summary>
    /// Self-checks for the start-up log archives: the pure planner (LogRetentionPlanner) and FileErrorLog's archive and prune
    /// steps. The file checks use only a fresh folder under Path.GetTempPath() that the check creates and removes itself.
    /// They never touch UserFolders.Logs, and never call AppBootstrapper.Initialize.
    /// Registration: add <c>LogRetentionChecks.AddTo(cases);</c> to SelfCheckRunner.Run after FakeServerPs3ControlChecks.AddTo,
    /// and add <c>Tests\SelfCheck\LogRetentionChecks.cs</c> to the csproj. Not compiled or run when written.
    /// </summary>
    internal static class LogRetentionChecks
    {
        public static void AddTo(List<SelfCheckCase> cases)
        {
            cases.Add(new SelfCheckCase("LogRetention.Planner.NameRoundTrip", PlannerNameRoundTrip));
            cases.Add(new SelfCheckCase("LogRetention.Planner.KeepsNewestSeven", PlannerKeepsNewestSeven));
            cases.Add(new SelfCheckCase("LogRetention.Planner.NeverPrunesLatestLog", PlannerNeverPrunesLatestLog));
            cases.Add(new SelfCheckCase("LogRetention.Planner.IgnoresForeignNames", PlannerIgnoresForeignNames));
            cases.Add(new SelfCheckCase("LogRetention.Planner.NextFreeNameBumpsSecond", PlannerNextFreeName));
            cases.Add(new SelfCheckCase("LogRetention.FileErrorLog.OversizedMovedToArchive", FileOversizedMoved));
            cases.Add(new SelfCheckCase("LogRetention.FileErrorLog.PrunesToSeven", FilePrunesToSeven));
        }

        private static void PlannerNameRoundTrip()
        {
            string name = LogRetentionPlanner.ArchiveNameFor(new DateTime(2026, 11, 22, 17, 30, 5));
            SelfCheckAssert.Equal("arisen-studio-20261122-173005.log", name, "ArchiveNameFor");

            DateTime stamp;
            SelfCheckAssert.True(LogRetentionPlanner.TryParseArchiveName(name, out stamp), "TryParseArchiveName should accept " + name);
            SelfCheckAssert.Equal(new DateTime(2026, 11, 22, 17, 30, 5), stamp, "parsed stamp");
        }

        private static void PlannerKeepsNewestSeven()
        {
            // Nine archives, one per day, in a shuffled order. The two oldest (days 1 and 2) must be the ones pruned.
            List<string> names = new List<string>();
            for (int day = 9; day >= 1; day--)
            {
                names.Add(LogRetentionPlanner.ArchiveNameFor(new DateTime(2026, 11, day, 12, 0, 0)));
            }

            List<string> prune = LogRetentionPlanner.ArchivesToPrune(names, 7);

            SelfCheckAssert.Equal(2, prune.Count, "prune count");
            SelfCheckAssert.Equal(LogRetentionPlanner.ArchiveNameFor(new DateTime(2026, 11, 1, 12, 0, 0)), prune[0], "oldest pruned first");
            SelfCheckAssert.Equal(LogRetentionPlanner.ArchiveNameFor(new DateTime(2026, 11, 2, 12, 0, 0)), prune[1], "second oldest pruned");
            SelfCheckAssert.Equal(0, LogRetentionPlanner.ArchivesToPrune(names, 9).Count, "nothing pruned when keep equals count");
            SelfCheckAssert.Equal(9, LogRetentionPlanner.ArchivesToPrune(names, 0).Count, "keep 0 prunes all archives");
        }

        private static void PlannerNeverPrunesLatestLog()
        {
            List<string> names = new List<string> { "latest.log" };
            for (int day = 1; day <= 8; day++)
            {
                names.Add(LogRetentionPlanner.ArchiveNameFor(new DateTime(2026, 11, day, 12, 0, 0)));
            }

            List<string> prune = LogRetentionPlanner.ArchivesToPrune(names, 7);

            SelfCheckAssert.Equal(1, prune.Count, "prune count");
            SelfCheckAssert.True(!prune.Contains("latest.log"), "latest.log must never be pruned");
            SelfCheckAssert.True(!LogRetentionPlanner.ArchivesToPrune(new List<string> { "latest.log" }, 0).Any(), "latest.log alone with keep 0 is not pruned");
        }

        private static void PlannerIgnoresForeignNames()
        {
            // Old NLog daily name, old zip, rolled file, notes, an impossible date (month 13), and a bad length.
            List<string> names = new List<string>
            {
                "arisen-studio-2026-11-22.log",
                "arisen-studio-00000001.zip",
                "arisen-studio.log",
                "notes.txt",
                "arisen-studio-20261322-000000.log",
                "arisen-studio-20261122-1730050.log",
                "Arisen-Studio-20261122-173005.log",
                null
            };

            SelfCheckAssert.Equal(0, LogRetentionPlanner.ArchivesToPrune(names, 0).Count, "no foreign name may be pruned");
        }

        private static void PlannerNextFreeName()
        {
            string first = LogRetentionPlanner.ArchiveNameFor(new DateTime(2026, 11, 22, 17, 30, 5));
            string second = LogRetentionPlanner.ArchiveNameFor(new DateTime(2026, 11, 22, 17, 30, 6));
            HashSet<string> taken = new HashSet<string> { first, second };

            string free = LogRetentionPlanner.NextFreeArchiveName(new DateTime(2026, 11, 22, 17, 30, 5), n => taken.Contains(n));

            SelfCheckAssert.Equal("arisen-studio-20261122-173007.log", free, "two seconds forward when the first two names are taken");
        }

        private static void FileOversizedMoved()
        {
            string folder = NewTempFolder();
            try
            {
                string path = Path.Combine(folder, "latest.log");
                long oversized = FileErrorLog.MaxBytesBeforeRestart + 1;
                File.WriteAllBytes(path, new byte[oversized]);

                FileErrorLog log = new FileErrorLog(path);
                log.Write(null, "after start-up");

                List<string> archives = ArchiveNamesIn(folder);
                SelfCheckAssert.Equal(1, archives.Count, "archive count after one oversized start-up");
                SelfCheckAssert.Equal(oversized, new FileInfo(Path.Combine(folder, archives[0])).Length, "archive keeps the old bytes");
                SelfCheckAssert.True(new FileInfo(path).Length < 1024, "latest.log restarts small: " + new FileInfo(path).Length);
                SelfCheckAssert.True(File.ReadAllText(path).Contains("session start"), "latest.log has the new session start line");
            }
            finally
            {
                DeleteTempFolder(folder);
            }
        }

        private static void FilePrunesToSeven()
        {
            string folder = NewTempFolder();
            try
            {
                // Nine existing archives (days 1 to 9) and a small latest.log: no move, but the prune runs at start-up.
                for (int day = 1; day <= 9; day++)
                {
                    File.WriteAllText(Path.Combine(folder, LogRetentionPlanner.ArchiveNameFor(new DateTime(2026, 11, day, 12, 0, 0))), "old");
                }
                File.WriteAllText(Path.Combine(folder, "latest.log"), "small");
                File.WriteAllText(Path.Combine(folder, "notes.txt"), "keep me");

                FileErrorLog log = new FileErrorLog(Path.Combine(folder, "latest.log"));

                List<string> archives = ArchiveNamesIn(folder);
                SelfCheckAssert.Equal(7, archives.Count, "archives kept");
                SelfCheckAssert.True(!File.Exists(Path.Combine(folder, LogRetentionPlanner.ArchiveNameFor(new DateTime(2026, 11, 1, 12, 0, 0)))), "day 1 archive pruned");
                SelfCheckAssert.True(File.Exists(Path.Combine(folder, LogRetentionPlanner.ArchiveNameFor(new DateTime(2026, 11, 9, 12, 0, 0)))), "day 9 archive kept");
                SelfCheckAssert.True(File.Exists(Path.Combine(folder, "latest.log")), "latest.log kept");
                SelfCheckAssert.True(File.Exists(Path.Combine(folder, "notes.txt")), "foreign file kept");
                SelfCheckAssert.NotNull(log.FilePath, "FilePath");
            }
            finally
            {
                DeleteTempFolder(folder);
            }
        }

        // ====================================================================================================

        private static string NewTempFolder()
        {
            string folder = Path.Combine(Path.GetTempPath(), "arisen-log-retention-check-" + Guid.NewGuid().ToString("N"));
            _ = Directory.CreateDirectory(folder);
            return folder;
        }

        // Removes only the temp folder this check created.
        private static void DeleteTempFolder(string folder)
        {
            try
            {
                if (Directory.Exists(folder))
                {
                    Directory.Delete(folder, true);
                }
            }
            catch (Exception)
            {
            }
        }

        private static List<string> ArchiveNamesIn(string folder)
        {
            List<string> found = new List<string>();
            foreach (string file in Directory.GetFiles(folder))
            {
                DateTime stamp;
                if (LogRetentionPlanner.TryParseArchiveName(Path.GetFileName(file), out stamp))
                {
                    found.Add(Path.GetFileName(file));
                }
            }
            return found;
        }
    }
}
#endif
