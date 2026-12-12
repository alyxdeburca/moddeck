#if SELFCHECK
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using ArisenStudio.Extensions;

namespace ArisenStudio.Tests.SelfCheck
{
    /// <summary>
    /// Offline checks for the port's SimpleCache. Each check uses its own temporary folder and removes it afterwards.
    /// Nothing here touches the user's application data folder, the network, or a process.
    /// </summary>
    internal static class SafeCacheChecks
    {
        public static void AddTo(List<SelfCheckCase> cases)
        {
            cases.Add(new SelfCheckCase("Extensions.SimpleCache.MissingFile", MissingFile));
            cases.Add(new SelfCheckCase("Extensions.SimpleCache.CorruptFile", CorruptFile));
            cases.Add(new SelfCheckCase("Extensions.SimpleCache.TruncatedFile", TruncatedFile));
            cases.Add(new SelfCheckCase("Extensions.SimpleCache.RoundTrip", RoundTrip));
            cases.Add(new SelfCheckCase("Extensions.SimpleCache.AtomicSave", AtomicSave));
        }

        private static string NewFolder()
        {
            return Path.Combine(Path.GetTempPath(), "arisen-selfcheck-" + Guid.NewGuid().ToString("N"));
        }

        private static void RemoveFolder(string folder)
        {
            if (Directory.Exists(folder))
            {
                Directory.Delete(folder, true);
            }
        }

        private static void MissingFile()
        {
            string folder = NewFolder();
            try
            {
                var cache = new SimpleCache<string>(folder, "missing.json");
                SelfCheckAssert.Equal(0, cache.GetAllKeys().Count, "a missing file gives an empty cache");
                SelfCheckAssert.True(!File.Exists(Path.Combine(folder, "missing.json")), "opening does not create the file");
            }
            finally
            {
                RemoveFolder(folder);
            }
        }

        private static void CorruptFile()
        {
            AssertBadFileIsRenamedAside("{ this is not json", "corrupt");
        }

        private static void TruncatedFile()
        {
            AssertBadFileIsRenamedAside("{\"Cache\":{\"k\":{\"Data\":\"va", "truncated");
        }

        private static void AssertBadFileIsRenamedAside(string content, string label)
        {
            string folder = NewFolder();
            try
            {
                Directory.CreateDirectory(folder);
                string path = Path.Combine(folder, "bad.json");
                File.WriteAllText(path, content);

                var cache = new SimpleCache<string>(folder, "bad.json");
                SelfCheckAssert.Equal(0, cache.GetAllKeys().Count, label + " file gives an empty cache");
                SelfCheckAssert.True(!File.Exists(path), label + " file is no longer at the cache path");

                string[] moved = Directory.GetFiles(folder, "bad.json.corrupt-*");
                SelfCheckAssert.Equal(1, moved.Length, label + " file is kept under a .corrupt-<timestamp> name");
                SelfCheckAssert.Equal(content, File.ReadAllText(moved[0]), label + " file content is preserved");

                // The cache must still work after falling back.
                cache.Add("k", "fresh", new CacheMetadata { ETag = "e1" });
                SelfCheckAssert.True(File.Exists(path), "a save after fallback writes the cache file");
            }
            finally
            {
                RemoveFolder(folder);
            }
        }

        private static void RoundTrip()
        {
            string folder = NewFolder();
            try
            {
                var when = new DateTimeOffset(2026, 11, 1, 12, 30, 0, TimeSpan.Zero);
                var writer = new SimpleCache<string>(folder, "round.json");
                writer.Add("alpha", "value-1", new CacheMetadata { ETag = "etag-1", LastModified = when });

                var reader = new SimpleCache<string>(folder, "round.json");
                SelfCheckAssert.True(reader.GetAllKeys().Contains("alpha"), "the saved key is read back");

                string value;
                CacheMetadata metadata;
                SelfCheckAssert.True(reader.TryGetValue("alpha", out value, out metadata), "TryGetValue finds the saved key");
                SelfCheckAssert.Equal("value-1", value, "saved data round trips");
                SelfCheckAssert.NotNull(metadata, "saved metadata is present");
                SelfCheckAssert.Equal("etag-1", metadata.ETag, "saved ETag round trips");
                SelfCheckAssert.Equal(when, metadata.LastModified.Value, "saved LastModified round trips");

                SelfCheckAssert.True(!reader.TryGetValue("absent", out value, out metadata), "an absent key is not found");
                SelfCheckAssert.True(metadata == null && value == null, "an absent key gives null outputs");
            }
            finally
            {
                RemoveFolder(folder);
            }
        }

        private static void AtomicSave()
        {
            string folder = NewFolder();
            try
            {
                var cache = new SimpleCache<string>(folder, "atomic.json");
                cache.Add("one", "1", null);
                cache.Add("two", "2", new CacheMetadata { ETag = "e2" });

                SelfCheckAssert.True(!File.Exists(Path.Combine(folder, "atomic.json.tmp")), "no temporary file is left after a save");
                SelfCheckAssert.Equal(0, Directory.GetFiles(folder, "*.corrupt-*").Length, "a clean save creates no corrupt copy");

                var reopened = new SimpleCache<string>(folder, "atomic.json");
                SelfCheckAssert.Equal(2, reopened.GetAllKeys().Count, "both saved entries are in the file after two saves");
            }
            finally
            {
                RemoveFolder(folder);
            }
        }
    }
}
#endif
