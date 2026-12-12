using System;
using System.IO;
using System.Runtime.InteropServices;

namespace ArisenStudio.Runtime.Startup
{
    /// <summary>
    /// Result of <see cref="InstanceLockFile.TryHold" />.
    /// </summary>
    internal enum InstanceLockOutcome
    {
        /// <summary>The lock is held by the caller. The returned handle keeps it until it is disposed.</summary>
        Acquired,

        /// <summary>Another open handle, in this process or another, holds the lock. Another instance is running.</summary>
        Held,

        /// <summary>The lock could not be taken for a reason other than a held lock. The caller should fall back.</summary>
        Unavailable
    }

    /// <summary>
    /// Lock core for <see cref="SingleInstanceGuard" />. Takes the lock path as a parameter and reads no settings.
    /// Windows: a FileStream with FileShare.None (Windows enforces the share mode between processes).
    /// Linux (Mono or .NET): flock(2), LOCK_EX|LOCK_NB, through DllImport("libc"). The kernel holds the lock per open file
    /// description, so a second process is refused, and a second descriptor in the same process is refused too. The kernel
    /// drops the lock when the process ends, even when it is killed. Mono's FileShare is NOT used on Linux: the D-89 test
    /// showed that Mono does not enforce it between processes. The descriptor is opened with O_CLOEXEC, so a child process
    /// started by the app does not inherit the lock.
    /// Other Unix (no /proc/self): Unavailable, so the caller falls back to the named mutex.
    /// Creates the parent folder when it is missing. Starts no process and makes no network call. The file is never deleted.
    /// </summary>
    internal static class InstanceLockFile
    {
        /// <summary>
        /// Tries to take the lock at <paramref name="path" />. On <see cref="InstanceLockOutcome.Acquired" /> the returned
        /// handle holds the lock until it is disposed. Otherwise <paramref name="held" /> is null.
        /// </summary>
        /// <param name="path">Full lock file path. Null or empty gives <see cref="InstanceLockOutcome.Unavailable" />.</param>
        /// <param name="held">The lock handle on success; null otherwise.</param>
        public static InstanceLockOutcome TryHold(string path, out IDisposable held)
        {
            held = null;

            if (string.IsNullOrEmpty(path))
            {
                return InstanceLockOutcome.Unavailable;
            }

            try
            {
                string folder = Path.GetDirectoryName(path);
                if (!string.IsNullOrEmpty(folder) && !Directory.Exists(folder))
                {
                    Directory.CreateDirectory(folder);
                }
            }
            catch (Exception)
            {
                // No folder, so no lock file. The caller falls back.
                return InstanceLockOutcome.Unavailable;
            }

            if (Environment.OSVersion.Platform == PlatformID.Win32NT)
            {
                return TryHoldFileShare(path, out held);
            }

            if (IsLinux())
            {
                return TryHoldFlock(path, out held);
            }

            return InstanceLockOutcome.Unavailable;
        }

        private static bool IsLinux()
        {
            try
            {
                return Environment.OSVersion.Platform == PlatformID.Unix && Directory.Exists("/proc/self");
            }
            catch (Exception)
            {
                return false;
            }
        }

        private static InstanceLockOutcome TryHoldFileShare(string path, out IDisposable held)
        {
            held = null;

            try
            {
                held = new FileStream(path, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
                return InstanceLockOutcome.Acquired;
            }
            catch (IOException)
            {
                // A sharing violation is an IOException and needs the file to exist. Any other IOException is not a duplicate.
                return File.Exists(path) ? InstanceLockOutcome.Held : InstanceLockOutcome.Unavailable;
            }
            catch (Exception)
            {
                // Access denied, a directory at the path, or another failure. Not a duplicate: the caller falls back.
                return InstanceLockOutcome.Unavailable;
            }
        }

        private static InstanceLockOutcome TryHoldFlock(string path, out IDisposable held)
        {
            held = null;
            int fd;
            int err = 0;

            try
            {
                fd = NativeFlock.Open(path, NativeFlock.O_RDWR | NativeFlock.O_CREAT | NativeFlock.O_CLOEXEC, 420);
                err = Marshal.GetLastWin32Error();
            }
            catch (Exception)
            {
                // libc cannot be loaded or the entry point is missing: the caller falls back to the mutex.
                return InstanceLockOutcome.Unavailable;
            }

            if (fd < 0)
            {
                return InstanceLockOutcome.Unavailable;
            }

            int rc;

            try
            {
                rc = NativeFlock.Flock(fd, NativeFlock.LOCK_EX | NativeFlock.LOCK_NB);
                err = Marshal.GetLastWin32Error();
            }
            catch (Exception)
            {
                NativeFlock.CloseQuietly(fd);
                return InstanceLockOutcome.Unavailable;
            }

            if (rc == 0)
            {
                held = new FlockHandle(fd);
                return InstanceLockOutcome.Acquired;
            }

            NativeFlock.CloseQuietly(fd);
            return err == NativeFlock.EWOULDBLOCK ? InstanceLockOutcome.Held : InstanceLockOutcome.Unavailable;
        }

        // The flock(2) lock. Closing the descriptor also drops the lock.
        private sealed class FlockHandle : IDisposable
        {
            private int _fd;

            internal FlockHandle(int fd)
            {
                _fd = fd;
            }

            public void Dispose()
            {
                int fd = _fd;
                _fd = -1;
                if (fd >= 0)
                {
                    NativeFlock.CloseQuietly(fd);
                }
            }
        }

        // Linux x86-64 and arm64 constants: O_RDWR 2, O_CREAT 0x40, O_CLOEXEC 0x80000, LOCK_EX 2, LOCK_NB 4, EWOULDBLOCK 11.
        private static class NativeFlock
        {
            internal const int O_RDWR = 2;
            internal const int O_CREAT = 0x40;
            internal const int O_CLOEXEC = 0x80000;
            internal const int LOCK_EX = 2;
            internal const int LOCK_NB = 4;
            internal const int EWOULDBLOCK = 11;

            [DllImport("libc", EntryPoint = "open", SetLastError = true)]
            private static extern int sys_open(string path, int flags, int mode);

            [DllImport("libc", EntryPoint = "flock", SetLastError = true)]
            private static extern int sys_flock(int fd, int operation);

            [DllImport("libc", EntryPoint = "close", SetLastError = true)]
            private static extern int sys_close(int fd);

            // The caller reads Marshal.GetLastWin32Error() right after the call, which returns errno on Mono.
            internal static int Open(string path, int flags, int mode)
            {
                return sys_open(path, flags, mode);
            }

            internal static int Flock(int fd, int operation)
            {
                return sys_flock(fd, operation);
            }

            internal static void CloseQuietly(int fd)
            {
                try
                {
                    sys_close(fd);
                }
                catch (Exception)
                {
                    // Nothing more to do: the descriptor is gone or unusable.
                }
            }
        }
    }
}
