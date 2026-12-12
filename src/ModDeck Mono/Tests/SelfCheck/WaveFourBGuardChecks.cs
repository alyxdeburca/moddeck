#if SELFCHECK
using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Threading.Tasks;
using ArisenStudio.Forms.Pages;
using ArisenStudio.Io;
using ArisenStudio.Services;
using ArisenStudio.Services.Extra;

namespace ArisenStudio.Tests.SelfCheck
{
    /// <summary>
    /// Self-checks for the wave 4b guards: the console root check (D-109, D-102), the zip caps and zip-slip (D-104), the
    /// remote entry guard that is now wired on (D-168), the shell path check (D-207) and the connect address check (D-113,
    /// D-161). Offline: no socket is opened. Temporary files live in one unique folder under Path.GetTempPath(), deleted in
    /// finally. Each case refuses and accepts. Not compiled or run when written (no Mono on the drafting host).
    /// Registration: add <c>WaveFourBGuardChecks.AddTo(cases);</c> to SelfCheckRunner.Run after SafePathChecks.AddTo, and add
    /// <c>Tests\SelfCheck\WaveFourBGuardChecks.cs</c> to the csproj.
    /// </summary>
    internal static class WaveFourBGuardChecks
    {
        public static void AddTo(List<SelfCheckCase> cases)
        {
            cases.Add(new SelfCheckCase("Guards4b.ConsoleRoot.AcceptsAllowedRoots", RootAccepts));
            cases.Add(new SelfCheckCase("Guards4b.ConsoleRoot.RefusesOtherRoots", RootRefuses));
            cases.Add(new SelfCheckCase("Guards4b.ArchiveLimits.CountAndSize", ArchiveLimits));
            cases.Add(new SelfCheckCase("Guards4b.ArchiveSlip.RefusesAndWritesNothing", ArchiveSlipRefused));
            cases.Add(new SelfCheckCase("Guards4b.ArchiveSlip.AcceptsPlainEntries", ArchivePlainAccepted));
            cases.Add(new SelfCheckCase("Guards4b.RemoteEntryGuard.RefusesShallowDelete", GuardRefusesShallow));
            cases.Add(new SelfCheckCase("Guards4b.RemoteEntryGuard.AcceptsGameFolderDelete", GuardAcceptsGameFolder));
            cases.Add(new SelfCheckCase("Guards4b.ShellPath.RefusesUnsafeShellPaths", ShellPathRefuses));
            cases.Add(new SelfCheckCase("Guards4b.ConnectAddress.RefusesCredentialsAndIPv6", ConnectRefuses));
            cases.Add(new SelfCheckCase("Guards4b.ConnectAddress.AcceptsHostAndPort", ConnectAccepts));
        }

        private static void RootAccepts()
        {
            SelfCheckAssert.True(ConsolePathGuard.RootProblemWith("/dev_hdd0/game/BLUS30001/USRDIR/EBOOT.BIN") == null, "internal drive");
            SelfCheckAssert.True(ConsolePathGuard.RootProblemWith("/dev_usb000/PS3ISO/a.iso") == null, "USB port 000");
            SelfCheckAssert.True(ConsolePathGuard.RootProblemWith("/{USBDEV}/PS3ISO/a.iso") == null, "placeholder root, checked after the fill");
        }

        private static void RootRefuses()
        {
            SelfCheckAssert.True(ConsolePathGuard.RootProblemWith("/dev_flash/vsh/module/x.sprx") != null, "/dev_flash");
            SelfCheckAssert.True(ConsolePathGuard.RootProblemWith("/dev_hdd1/game/BLUS30001/x") != null, "/dev_hdd1");
            SelfCheckAssert.True(ConsolePathGuard.RootProblemWith("/dev_bdvd/PS3_GAME/x") != null, "/dev_bdvd");
            SelfCheckAssert.True(ConsolePathGuard.RootProblemWith("dev_hdd0/game/x") != null, "not absolute");
            SelfCheckAssert.True(ConsolePathGuard.RootProblemWith(string.Empty) != null, "empty");
        }

        private static void ArchiveLimits()
        {
            long cap = 32L * 1024 * 1024 * 1024;
            SelfCheckAssert.True(SafePath.ArchiveLimitProblem(100000, 1024) == null, "100,000 entries is allowed");
            SelfCheckAssert.True(SafePath.ArchiveLimitProblem(100001, 1024) != null, "100,001 entries is refused");
            SelfCheckAssert.True(SafePath.ArchiveLimitProblem(1, cap) == null, "exactly 32 GiB is allowed");
            SelfCheckAssert.True(SafePath.ArchiveLimitProblem(1, cap + 1) != null, "one byte over 32 GiB is refused");
        }

        private static void ArchiveSlipRefused()
        {
            string root = NewTempFolder();
            try
            {
                string zip = Path.Combine(root, "slip.zip");
                string target = Path.Combine(root, "out");

                using (ZipArchive archive = ZipFile.Open(zip, ZipArchiveMode.Create))
                {
                    WriteEntry(archive, "ok.txt", "x");
                    WriteEntry(archive, "../escape.txt", "x");
                }

                bool threw = false;
                try
                {
                    SafePath.ExtractArchive(zip, target);
                }
                catch (ArgumentException)
                {
                    threw = true;
                }

                SelfCheckAssert.True(threw, "a '..' entry is refused");
                SelfCheckAssert.True(!File.Exists(Path.Combine(target, "ok.txt")), "nothing is written before the refusal");
                SelfCheckAssert.True(!File.Exists(Path.Combine(root, "escape.txt")), "nothing escapes the target folder");
            }
            finally
            {
                DeleteTempFolder(root);
            }
        }

        private static void ArchivePlainAccepted()
        {
            string root = NewTempFolder();
            try
            {
                string zip = Path.Combine(root, "plain.zip");
                string target = Path.Combine(root, "out");

                using (ZipArchive archive = ZipFile.Open(zip, ZipArchiveMode.Create))
                {
                    WriteEntry(archive, "folder/b.txt", "hello");
                }

                SafePath.ExtractArchive(zip, target);
                SelfCheckAssert.True(File.Exists(Path.Combine(target, "folder", "b.txt")), "a plain nested entry is extracted");
            }
            finally
            {
                DeleteTempFolder(root);
            }
        }

        private static void GuardRefusesShallow()
        {
            FakeFileService fake = new FakeFileService();
            RemoteEntryGuard guard = new RemoteEntryGuard(fake, true);

            bool threw = false;
            try
            {
                guard.DeleteAsync("/dev_hdd0/game", true);
            }
            catch (ArgumentException)
            {
                threw = true;
            }

            SelfCheckAssert.True(threw, "a shallow folder delete is refused");
            SelfCheckAssert.True(fake.Deletes == 0, "the inner service is not called for a refused delete");
        }

        private static void GuardAcceptsGameFolder()
        {
            FakeFileService fake = new FakeFileService();
            RemoteEntryGuard guard = new RemoteEntryGuard(fake, true);
            guard.DeleteAsync("/dev_hdd0/game/BLUS30001", true).Wait();
            SelfCheckAssert.True(fake.Deletes == 1, "a game folder delete reaches the inner service");

            RemoteEntryGuard off = new RemoteEntryGuard(fake, false);
            off.DeleteAsync("/dev_hdd0/game", true).Wait();
            SelfCheckAssert.True(fake.Deletes == 2, "with the guard off the inner service is called as before");
        }

        private static void ShellPathRefuses()
        {
            SelfCheckAssert.True(!SafePath.IsSafeShellPath(string.Empty), "empty");
            SelfCheckAssert.True(!SafePath.IsSafeShellPath("relative/x.pkg"), "relative path");
            SelfCheckAssert.True(!SafePath.IsSafeShellPath("/tmp/a\"b"), "double quote");
            SelfCheckAssert.True(!SafePath.IsSafeShellPath("/tmp/a\nb"), "control character");
            SelfCheckAssert.True(SafePath.IsSafeShellPath("/home/user/Downloads/x.pkg"), "absolute plain path");
        }

        private static void ConnectRefuses()
        {
            string[] refused = { "user:pass@192.168.1.50", "192.168.1.50:99999", "::1", "[::1]", "fe80::1", "host:", "a b", "http://host" };
            foreach (string address in refused)
            {
                string reason;
                SelfCheckAssert.True(!WebManMountUrls.TryBuildHost(address, out reason), "a refused connect address was accepted");
            }
        }

        private static void ConnectAccepts()
        {
            string reason;
            SelfCheckAssert.True(WebManMountUrls.TryBuildHost("192.168.1.50", out reason), "IPv4 address");
            SelfCheckAssert.True(WebManMountUrls.TryBuildHost("ps3.local", out reason), "host name");
            SelfCheckAssert.True(WebManMountUrls.TryBuildHost("ps3.local:2121", out reason), "host with a port");
        }

        private static void WriteEntry(ZipArchive archive, string name, string text)
        {
            ZipArchiveEntry entry = archive.CreateEntry(name);
            using (StreamWriter writer = new StreamWriter(entry.Open()))
            {
                writer.Write(text);
            }
        }

        private static string NewTempFolder()
        {
            string folder = Path.Combine(Path.GetTempPath(), "arisen-w4b-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(folder);
            return folder;
        }

        private static void DeleteTempFolder(string folder)
        {
            if (Directory.Exists(folder))
            {
                Directory.Delete(folder, true);
            }
        }

        // A console file service that only counts deletes. Nothing is sent anywhere.
        private sealed class FakeFileService : IConsoleFileService
        {
            public int Deletes;

            public bool IsConnected { get { return true; } }

            public string PathSeparator { get { return "/"; } }

            public IList<string> GetDrives()
            {
                return new List<string>();
            }

            public string InitialPath { get { return "/"; } }

            public bool SupportsAddToModules { get { return false; } }

            public bool SupportsFolderTransfer { get { return true; } }

            public Task<IList<FileManagerEntry>> ListAsync(string path)
            {
                return Task.FromResult<IList<FileManagerEntry>>(new List<FileManagerEntry>());
            }

            public Task<bool> ExistsAsync(string consolePath, bool isDirectory)
            {
                return Task.FromResult(false);
            }

            public Task DownloadAsync(string consolePath, bool isDirectory, string localFolder)
            {
                return Task.FromResult(true);
            }

            public Task UploadAsync(string localPath, bool isDirectory, string consoleFolder)
            {
                return Task.FromResult(true);
            }

            public Task DeleteAsync(string consolePath, bool isDirectory)
            {
                Deletes++;
                return Task.FromResult(true);
            }

            public Task RenameAsync(string consolePath, string newName, bool isDirectory)
            {
                return Task.FromResult(true);
            }

            public Task CreateFolderAsync(string consolePath)
            {
                return Task.FromResult(true);
            }
        }
    }
}
#endif
