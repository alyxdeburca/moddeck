#if SELFCHECK
using System;
using System.Collections.Generic;
using System.IO;
using ArisenStudio.Runtime.Startup;

namespace ArisenStudio.Tests.SelfCheck
{
    /// <summary>
    /// Checks for the lock core of <see cref="SingleInstanceGuard" /> (flock(2) on Linux and Mono, FileShare.None on Windows).
    /// Every case uses its own unique folder under the temp path, passed as an explicit lock path, so the real user folder is
    /// never touched and no named mutex is used. The folder is deleted after each case.
    /// Two guards in one process cover the "second handle refused" path. On Linux, flock is held per open file description, so
    /// the second handle is refused inside the same process too. The behaviour across two real processes is NOT covered here:
    /// it is the D-89 probe (wave3b/lock-redesign/scripts/lock-redesign-test.sh, T2), run on the builder.
    /// Registration: add <c>SingleInstanceLockChecks.AddTo(cases);</c> in SelfCheckRunner.Run after StartupGateChecks.AddTo,
    /// and add <c>Tests\SelfCheck\SingleInstanceLockChecks.cs</c> to the csproj.
    /// </summary>
    internal static class SingleInstanceLockChecks
    {
        private const string Prefix = "SingleInstanceLock.";
        private const string LockName = "test-instance.lock";

        public static void AddTo(List<SelfCheckCase> cases)
        {
            cases.Add(new SelfCheckCase(Prefix + "FirstAcquires", () => WithTempFolder(FirstAcquires)));
            cases.Add(new SelfCheckCase(Prefix + "SecondInSameProcessRefused", () => WithTempFolder(SecondInSameProcessRefused)));
            cases.Add(new SelfCheckCase(Prefix + "AcquireAgainAfterDispose", () => WithTempFolder(AcquireAgainAfterDispose)));
            cases.Add(new SelfCheckCase(Prefix + "StaleLockFileAcquired", () => WithTempFolder(StaleLockFileAcquired)));
            cases.Add(new SelfCheckCase(Prefix + "MissingFolderCreated", () => WithTempFolder(MissingFolderCreated)));
        }

        // Runs body in a new unique folder under the temp path, then deletes that folder (and only that folder).
        private static void WithTempFolder(Action<string> body)
        {
            string folder = Path.Combine(Path.GetTempPath(), "arisen-instance-lock-check-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(folder);
            try
            {
                body(folder);
            }
            finally
            {
                DeleteOwnFolder(folder);
            }
        }

        private static void DeleteOwnFolder(string folder)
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
                // Cleanup of a unique temp folder only. A leftover folder under the temp path is harmless.
            }
            catch (UnauthorizedAccessException)
            {
                // As above.
            }
        }

        private static string NewGuardName()
        {
            return "SelfCheck-" + Guid.NewGuid().ToString("N");
        }

        private static void FirstAcquires(string folder)
        {
            string lockPath = Path.Combine(folder, LockName);
            using (SingleInstanceGuard guard = new SingleInstanceGuard(NewGuardName(), lockPath))
            {
                SelfCheckAssert.True(guard.TryAcquire(), "the first guard did not acquire the lock");
                SelfCheckAssert.True(guard.IsAcquired, "IsAcquired is false after a successful TryAcquire");
                SelfCheckAssert.True(guard.TryAcquire(), "a repeat TryAcquire on the owner did not return true");
                SelfCheckAssert.True(File.Exists(lockPath), "the lock file was not created at the given path");
            }
        }

        private static void SecondInSameProcessRefused(string folder)
        {
            string lockPath = Path.Combine(folder, LockName);
            using (SingleInstanceGuard first = new SingleInstanceGuard(NewGuardName(), lockPath))
            using (SingleInstanceGuard second = new SingleInstanceGuard(NewGuardName(), lockPath))
            {
                SelfCheckAssert.True(first.TryAcquire(), "the first guard did not acquire the lock");
                SelfCheckAssert.True(!second.TryAcquire(), "a second guard in the same process acquired a lock the first still holds");
                SelfCheckAssert.True(!second.IsAcquired, "the refused guard reports IsAcquired");
                SelfCheckAssert.True(first.IsAcquired, "the first guard lost its lock when a second guard was refused");
            }
        }

        private static void AcquireAgainAfterDispose(string folder)
        {
            string lockPath = Path.Combine(folder, LockName);
            SingleInstanceGuard first = new SingleInstanceGuard(NewGuardName(), lockPath);
            SelfCheckAssert.True(first.TryAcquire(), "the first guard did not acquire the lock");
            first.Dispose();
            SelfCheckAssert.True(!first.IsAcquired, "IsAcquired is true after Dispose");

            using (SingleInstanceGuard next = new SingleInstanceGuard(NewGuardName(), lockPath))
            {
                SelfCheckAssert.True(next.TryAcquire(), "a new guard could not acquire the lock after the previous one was disposed");
            }
        }

        // A lock file left by a dead process: the file exists and no handle holds it. Locks are kernel state, not file state.
        private static void StaleLockFileAcquired(string folder)
        {
            string lockPath = Path.Combine(folder, LockName);
            File.WriteAllText(lockPath, "stale");

            using (SingleInstanceGuard guard = new SingleInstanceGuard(NewGuardName(), lockPath))
            {
                SelfCheckAssert.True(guard.TryAcquire(), "a stale, unlocked lock file was not acquired");
            }
        }

        // The parent folders of the lock path do not exist yet: they are created, and the lock is taken.
        private static void MissingFolderCreated(string folder)
        {
            string parent = Path.Combine(folder, "missing", "sub");
            string lockPath = Path.Combine(parent, LockName);
            SelfCheckAssert.True(!Directory.Exists(parent), "the test folder already exists before the guard runs");

            using (SingleInstanceGuard guard = new SingleInstanceGuard(NewGuardName(), lockPath))
            {
                SelfCheckAssert.True(guard.TryAcquire(), "the guard did not acquire a lock in a missing folder");
                SelfCheckAssert.True(Directory.Exists(parent), "the missing folder was not created");
            }
        }
    }
}
#endif
