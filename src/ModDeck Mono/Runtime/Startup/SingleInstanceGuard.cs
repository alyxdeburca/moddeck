using System;
using System.IO;
using System.Threading;
using ArisenStudio.Io;

namespace ArisenStudio.Runtime.Startup
{
    /// <summary>
    /// Single-instance guard. Primary: the lock in <see cref="InstanceLockFile" />, on <see cref="LockFileName" /> in the user
    /// data folder. On Linux and Mono that is an flock(2) lock; on Windows it is a FileShare.None lock on the same file.
    /// Fallback, only when that lock cannot be taken for a reason other than a held lock: the named Mutex, the same name the
    /// old app uses (the old app used only the mutex).
    /// Ported from Program (old source: Program.cs:16 "public static Mutex Mutex = new(true, "Arisen Studio")",
    /// 25 "if (Mutex.WaitOne(TimeSpan.Zero, true))", 42-43 "Mutex.ReleaseMutex(); Mutex.Dispose();").
    /// Constructing it creates no OS object: the lock is taken in <see cref="TryAcquire" />.
    /// Thread rule: the mutex fallback is owned by the thread that acquired it, so call <see cref="TryAcquire" /> and
    /// <see cref="Dispose" /> on the same thread (the Main thread, as the old Program did). The lock has no thread owner.
    /// There is no finalizer: the OS frees the lock and the mutex when the process ends, and <see cref="Dispose" /> releases them earlier.
    /// </summary>
    public sealed class SingleInstanceGuard : IDisposable
    {
        /// <summary>
        /// The mutex name used by the old app. No "Global\" prefix, as in the old code.
        /// </summary>
        public const string DefaultName = "ModDeck";

        /// <summary>
        /// The lock file name inside <see cref="UserFolders.AppData" />.
        /// </summary>
        public const string LockFileName = "single-instance.lock";

        private readonly object _gate = new object();
        private readonly string _lockPath;
        private IDisposable _lockHandle;
        private Mutex _mutex;
        private bool _mutexAcquired;
        private int _ownerThreadId;
        private bool _acquired;
        private bool _disposed;

        /// <summary>
        /// Creates a guard. Opens nothing.
        /// </summary>
        /// <param name="name">Mutex name, used only by the fallback. Null or empty uses <see cref="DefaultName" />. Only tests should pass another name.</param>
        public SingleInstanceGuard(string name = null)
            : this(name, null)
        {
        }

        /// <summary>
        /// Creates a guard with an explicit lock file path. Tests only: the app uses the default path in the user data folder.
        /// </summary>
        /// <param name="name">Mutex name for the fallback. Null or empty uses <see cref="DefaultName" />.</param>
        /// <param name="lockPath">Full lock file path, or null for the default (<see cref="UserFolders.AppData" /> plus <see cref="LockFileName" />).</param>
        internal SingleInstanceGuard(string name, string lockPath)
        {
            Name = string.IsNullOrEmpty(name) ? DefaultName : name;
            _lockPath = lockPath;
        }

        /// <summary>
        /// The mutex name (used only by the fallback).
        /// </summary>
        public string Name { get; private set; }

        /// <summary>
        /// The lock file path. Computed without I/O: no file is created by reading this property.
        /// </summary>
        internal string LockPath
        {
            get { return _lockPath ?? Path.Combine(UserFolders.AppData, LockFileName); }
        }

        /// <summary>
        /// True when this instance owns the lock (or the fallback mutex), so it is the only running copy.
        /// </summary>
        public bool IsAcquired
        {
            get
            {
                lock (_gate)
                {
                    return _acquired;
                }
            }
        }

        /// <summary>
        /// Tries to become the single instance. Returns false when another open handle holds the lock file (another process,
        /// or another guard in this process). Returns true again on a repeat call once acquired. After a false result nothing
        /// is held and the next call tries again. The lock file is used first; the named mutex decides only when the lock
        /// cannot be taken for a reason other than a held lock. An abandoned mutex (the previous instance crashed) counts as acquired.
        /// </summary>
        public bool TryAcquire()
        {
            lock (_gate)
            {
                if (_disposed)
                {
                    throw new ObjectDisposedException("SingleInstanceGuard");
                }

                if (_acquired)
                {
                    return true;
                }

                IDisposable lockHandle;
                InstanceLockOutcome outcome = InstanceLockFile.TryHold(LockPath, out lockHandle);

                if (outcome == InstanceLockOutcome.Acquired)
                {
                    _lockHandle = lockHandle;
                    _acquired = true;
                    return true;
                }

                if (outcome == InstanceLockOutcome.Held)
                {
                    return false;
                }

                // Unavailable: the lock could not be used, so the named mutex decides (the old behaviour).
                return TryAcquireMutex();
            }
        }

        /// <summary>
        /// Releases the lock and the fallback mutex (when owned) and closes their handles. Safe to call more than once and
        /// when never acquired. The lock file itself is left on disk. When the fallback mutex was acquired on another thread,
        /// its release is skipped (a Mutex can only be released by its owner) and the handle is closed; the OS then frees it.
        /// </summary>
        public void Dispose()
        {
            lock (_gate)
            {
                if (_disposed)
                {
                    return;
                }

                _disposed = true;

                ReleaseLock();

                if (_mutex != null)
                {
                    if (_mutexAcquired && _ownerThreadId == Thread.CurrentThread.ManagedThreadId)
                    {
                        try
                        {
                            _mutex.ReleaseMutex();
                        }
                        catch (ApplicationException)
                        {
                            // Not owned any more. Nothing to release.
                        }
                        catch (SynchronizationLockException)
                        {
                            // Not owned any more. Nothing to release.
                        }
                    }

                    _mutex.Dispose();
                    _mutex = null;
                }

                _mutexAcquired = false;
                _acquired = false;
            }
        }

        // Closes the lock handle. Closing it drops the lock; the file stays on disk. Called under _gate.
        private void ReleaseLock()
        {
            IDisposable handle = _lockHandle;
            _lockHandle = null;
            if (handle == null)
            {
                return;
            }

            try
            {
                handle.Dispose();
            }
            catch (Exception)
            {
                // Nothing more to do: the handle is gone and the OS drops the lock with it.
            }
        }

        // The fallback: the named mutex, exactly as in the old app. Called under _gate.
        private bool TryAcquireMutex()
        {
            // initiallyOwned: false, then a zero-wait acquire. The old code created it owned and then called WaitOne(0),
            // which for the first instance acquired it twice on the same thread; the result (first instance wins) is the same.
            Mutex mutex = new Mutex(false, Name);
            bool acquired;

            try
            {
                acquired = mutex.WaitOne(TimeSpan.Zero, false);
            }
            catch (AbandonedMutexException)
            {
                // The previous owner ended without releasing. This thread now owns the mutex.
                acquired = true;
            }

            if (!acquired)
            {
                mutex.Dispose();
                return false;
            }

            _mutex = mutex;
            _mutexAcquired = true;
            _ownerThreadId = Thread.CurrentThread.ManagedThreadId;
            _acquired = true;
            return true;
        }
    }
}
