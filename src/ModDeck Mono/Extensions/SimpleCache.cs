using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using ArisenStudio.Io;
using Newtonsoft.Json;

namespace ArisenStudio.Extensions
{
    /// <summary>
    /// A small JSON file cache for the database client (safe-cache 4.6). The cache folder is UserFolders.AppData\Cache (D-26).
    /// A corrupt or truncated file is renamed aside and the cache starts empty (the old LoadCache let the JsonException escape,
    /// old SimpleCache.cs:60-66). A save writes a temporary file and then replaces the cache file; File.Replace is tried first
    /// and a move-based fallback is used when it is not usable (D-154). The old SaveCache wrote the file in place (old
    /// SimpleCache.cs:74-78). The public API is the same as the old Extensions/SimpleCache.cs (read only).
    /// </summary>
    public class SimpleCache<T>
    {
        private const string TempSuffix = ".tmp";
        private const string CorruptSuffix = ".corrupt-";
        private const string BackupSuffix = ".bak";

        private readonly string _cacheFilePath;
        private CacheContainer<T> _cacheContainer;

        /// <summary>
        /// Open (or create) the named cache file in the Arisen Studio cache folder under the user's application data.
        /// Old: SimpleCache.cs:14-30, which created the folder and loaded the file.
        /// </summary>
        /// <param name="cacheFileName">The file name inside the cache folder, for example "categories.json".</param>
        public SimpleCache(string cacheFileName)
            : this(GetDefaultCacheDirectory(), cacheFileName)
        {
        }

        /// <summary>
        /// Open (or create) a cache file in an explicit folder. Used by the self-checks, which pass a temporary folder.
        /// </summary>
        /// <param name="cacheDirectory">The folder that holds the cache file. It is created if missing.</param>
        /// <param name="cacheFileName">The file name inside <paramref name="cacheDirectory" />.</param>
        internal SimpleCache(string cacheDirectory, string cacheFileName)
        {
            _ = Directory.CreateDirectory(cacheDirectory);

            _cacheFilePath = Path.Combine(cacheDirectory, cacheFileName);
            LoadCache();
        }

        /// <summary>
        /// Get every key currently in the cache. Old: SimpleCache.cs:32-35.
        /// </summary>
        public List<string> GetAllKeys()
        {
            return _cacheContainer.Cache.Keys.ToList();
        }

        /// <summary>
        /// Try to get the cached value and its metadata. Old: SimpleCache.cs:38-50. A null entry is treated as absent.
        /// </summary>
        public bool TryGetValue(string key, out T value, out CacheMetadata metadata)
        {
            if (_cacheContainer.Cache.TryGetValue(key, out var cacheEntry) && cacheEntry != null)
            {
                value = cacheEntry.Data;
                metadata = cacheEntry.Metadata;
                return true;
            }

            value = default;
            metadata = null;
            return false;
        }

        /// <summary>
        /// Add or replace an entry and save the whole cache to disk at once. Old: SimpleCache.cs:53-57.
        /// A failed save throws, as the old code did.
        /// </summary>
        public void Add(string key, T data, CacheMetadata metadata)
        {
            _cacheContainer.Cache[key] = new CacheEntry<T> { Data = data, Metadata = metadata };
            SaveCache();
        }

        /// <summary>
        /// The default folder: UserFolders.AppData (the per-user Arisen Studio data root, D-26), then "Cache".
        /// Old: SimpleCache.cs:16-26 used ApplicationData\Arisen Studio\Cache.
        /// The parent folder is also made to exist, as the old code did.
        /// </summary>
        private static string GetDefaultCacheDirectory()
        {
            string directoryPath = Path.Combine(UserFolders.AppData, "Cache");

            _ = Directory.CreateDirectory(directoryPath);

            // Ensure the directory exists
            var directory = Path.GetDirectoryName(directoryPath);
            if (!Directory.Exists(directory))
            {
                _ = Directory.CreateDirectory(directory);
            }

            return directoryPath;
        }

        /// <summary>
        /// Load the cache from disk. A missing file gives an empty cache (old: SimpleCache.cs:67-70). A file that
        /// cannot be parsed, or that has no Cache dictionary, or that cannot be read, is renamed aside and the cache
        /// starts empty. The file is never deleted.
        /// </summary>
        private void LoadCache()
        {
            if (!File.Exists(_cacheFilePath))
            {
                _cacheContainer = new CacheContainer<T>();
                return;
            }

            try
            {
                var json = File.ReadAllText(_cacheFilePath);
                var container = JsonConvert.DeserializeObject<CacheContainer<T>>(json) ?? new CacheContainer<T>();
                if (container.Cache != null)
                {
                    _cacheContainer = container;
                    return;
                }
            }
            catch (JsonException)
            {
                // Corrupt or truncated JSON. Handled below.
            }
            catch (IOException)
            {
                // Unreadable file. Handled below.
            }
            catch (UnauthorizedAccessException)
            {
                // Unreadable file (access denied). Handled below.
            }

            MoveCorruptFileAside();
            _cacheContainer = new CacheContainer<T>();
        }

        /// <summary>
        /// Rename the unusable cache file to "&lt;name&gt;.corrupt-&lt;UTC timestamp&gt;" so it can be inspected.
        /// If the rename fails, the file is left where it is; the next save replaces it.
        /// </summary>
        private void MoveCorruptFileAside()
        {
            string stamp = DateTime.UtcNow.ToString("yyyyMMddHHmmssfff", CultureInfo.InvariantCulture);
            string target = _cacheFilePath + CorruptSuffix + stamp;

            try
            {
                File.Move(_cacheFilePath, target);
            }
            catch (IOException)
            {
                // Could not rename; the cache still starts empty.
            }
            catch (UnauthorizedAccessException)
            {
                // Could not rename; the cache still starts empty.
            }
        }

        /// <summary>
        /// Save the whole cache. The JSON is written to "&lt;name&gt;.tmp" and flushed to disk, then it replaces the cache
        /// file. If the target does not exist yet, the temporary file is moved into place. The temporary file is
        /// removed if anything fails, and the exception is rethrown.
        /// The replace uses File.Replace first and a move-based fallback when that is not usable (see ReplaceCacheFile).
        /// </summary>
        private void SaveCache()
        {
            var json = JsonConvert.SerializeObject(_cacheContainer, Formatting.Indented);
            string tempPath = _cacheFilePath + TempSuffix;

            try
            {
                using (var stream = new FileStream(tempPath, FileMode.Create, FileAccess.Write, FileShare.None))
                using (var writer = new StreamWriter(stream, new UTF8Encoding(false)))
                {
                    writer.Write(json);
                    writer.Flush();
                    stream.Flush();
                }

                if (File.Exists(_cacheFilePath))
                {
                    ReplaceCacheFile(tempPath, _cacheFilePath);
                }
                else
                {
                    File.Move(tempPath, _cacheFilePath);
                }
            }
            catch
            {
                DeleteTempFile(tempPath);
                throw;
            }
        }

        /// <summary>
        /// Put the temporary file in place of the cache file (D-154). File.Replace is tried first. When it is not supported
        /// or fails (Mono on Linux, or a file system that refuses the swap), the cache file is moved to "&lt;name&gt;.bak", the
        /// temporary file is moved to the cache name, and the backup is removed. If the second move fails, the backup is
        /// moved back, so the previous cache file is kept.
        /// </summary>
        private static void ReplaceCacheFile(string tempPath, string cacheFilePath)
        {
            try
            {
                File.Replace(tempPath, cacheFilePath, null);
                return;
            }
            catch (Exception)
            {
                // Not usable here: the move-based fallback below replaces the file.
            }

            string backupPath = cacheFilePath + BackupSuffix;
            if (File.Exists(backupPath))
            {
                File.Delete(backupPath);
            }

            File.Move(cacheFilePath, backupPath);
            try
            {
                File.Move(tempPath, cacheFilePath);
            }
            catch
            {
                File.Move(backupPath, cacheFilePath);
                throw;
            }

            try
            {
                File.Delete(backupPath);
            }
            catch (IOException)
            {
                // The new file is in place; a leftover backup is harmless.
            }
            catch (UnauthorizedAccessException)
            {
                // The new file is in place; a leftover backup is harmless.
            }
        }

        /// <summary>
        /// Remove the temporary file left by a failed save. Only the temporary file written by this class is removed.
        /// </summary>
        private static void DeleteTempFile(string tempPath)
        {
            try
            {
                if (File.Exists(tempPath))
                {
                    File.Delete(tempPath);
                }
            }
            catch (IOException)
            {
                // Best effort; the original exception is rethrown by the caller.
            }
            catch (UnauthorizedAccessException)
            {
                // Best effort; the original exception is rethrown by the caller.
            }
        }

        // A container for the cache data and metadata. Old: SimpleCache.cs:80-84.
        private class CacheContainer<U>
        {
            public Dictionary<string, CacheEntry<U>> Cache { get; set; } = new Dictionary<string, CacheEntry<U>>();
        }

        // A class representing a single cache entry with data and metadata. Old: SimpleCache.cs:86-92.
        private class CacheEntry<U>
        {
            public U Data { get; set; }

            public CacheMetadata Metadata { get; set; }
        }
    }

    /// <summary>
    /// Metadata class to store ETag and Last-Modified headers. Old: SimpleCache.cs:95-101, unchanged.
    /// </summary>
    public class CacheMetadata
    {
        public string ETag { get; set; }

        public DateTimeOffset? LastModified { get; set; }
    }
}
