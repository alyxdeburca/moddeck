//! A small JSON file cache (Rust port of
//! `src/ModDeck Mono/Extensions/SimpleCache.cs`, safe-cache 4.6). The cache
//! folder is `UserFolders.AppData/Cache` (D-26). A corrupt or truncated file
//! is renamed aside and the cache starts empty. A save writes a temporary
//! file and then replaces the cache file via the move-based fallback (D-154).

use anyhow::Result;
use serde::{Deserialize, Serialize, de::DeserializeOwned};
use std::collections::BTreeMap;
use std::path::{Path, PathBuf};

/// Metadata for a cache entry (ETag / Last-Modified headers).
#[derive(Debug, Clone, Default, Serialize, Deserialize, PartialEq)]
#[serde(rename_all = "PascalCase", default)]
pub struct CacheMetadata {
    #[serde(default, rename = "ETag")]
    pub etag: Option<String>,
    /// Kept as the exact ISO-8601 text the server/cache wrote (the C# stores
    /// a DateTimeOffset; the text round-trips through it).
    #[serde(default, rename = "LastModified")]
    pub last_modified: Option<String>,
}

#[derive(Debug, Clone, Default, Serialize, Deserialize, PartialEq)]
#[serde(rename_all = "PascalCase", default)]
struct CacheEntry<T> {
    #[serde(default, rename = "Data")]
    data: T,
    #[serde(default, rename = "Metadata")]
    metadata: Option<CacheMetadata>,
}

#[derive(Debug, Clone, Default, Serialize, Deserialize, PartialEq)]
#[serde(rename_all = "PascalCase", default)]
struct CacheContainer<T> {
    #[serde(default, rename = "Cache")]
    cache: BTreeMap<String, CacheEntry<T>>,
}

/// The temporary save suffix (".tmp" before the extension, as the C# wrote it).
pub const TEMP_SUFFIX: &str = ".tmp";
/// The corrupt-quarantine prefix (".corrupt-<UTC timestamp>").
pub const CORRUPT_SUFFIX: &str = ".corrupt-";
/// The replace-fallback backup suffix (".bak" before the extension).
pub const BACKUP_SUFFIX: &str = ".bak";

/// The generic cache over one JSON file in `folder`.
pub struct SimpleCache<T> {
    cache_file_path: PathBuf,
    cache_container: CacheContainer<T>,
}

impl<T: Serialize + DeserializeOwned + Default + Clone> SimpleCache<T> {
    /// Open (or create) the named cache file in the Arisen Studio cache folder
    /// under the user's application data (`AppData/Cache`).
    pub fn open_default(cache_file_name: &str) -> Result<Self> {
        let folder = format!("{}/Cache", crate::io::UserFolders::current().app_data);
        Self::open(&folder, cache_file_name)
    }

    /// Open (or create) a cache file in an explicit folder. Created if missing.
    pub fn open(cache_directory: &str, cache_file_name: &str) -> Result<Self> {
        std::fs::create_dir_all(cache_directory)?;
        let cache_file_path = Path::new(cache_directory).join(cache_file_name);
        let cache_container = load_cache(&cache_file_path);
        Ok(Self {
            cache_file_path,
            cache_container,
        })
    }

    /// Get every key currently in the cache.
    pub fn get_all_keys(&self) -> Vec<String> {
        self.cache_container.cache.keys().cloned().collect()
    }

    /// Try to get the cached value and its metadata. A `null` entry is absent.
    pub fn try_get_value(&self, key: &str) -> Option<(T, Option<CacheMetadata>)> {
        self.cache_container
            .cache
            .get(key)
            .map(|entry| (entry.data.clone(), entry.metadata.clone()))
    }

    /// Add or replace an entry and save the whole cache to disk at once. A
    /// failed save throws, as the old code did.
    pub fn add(&mut self, key: &str, data: T, metadata: Option<CacheMetadata>) -> Result<()> {
        self.cache_container
            .cache
            .insert(key.to_string(), CacheEntry { data, metadata });
        save_cache(&self.cache_file_path, &self.cache_container)
    }
}

fn load_cache<T: Serialize + DeserializeOwned + Default>(
    cache_file_path: &Path,
) -> CacheContainer<T> {
    if !cache_file_path.exists() {
        return CacheContainer::default();
    }

    let parsed = std::fs::read_to_string(cache_file_path)
        .ok()
        .and_then(|json| serde_json::from_str::<CacheContainer<T>>(&json).ok());

    match parsed {
        Some(container) => container,
        None => {
            // Corrupt or truncated JSON, or an unreadable file: rename it aside
            // and start empty. The file is never deleted.
            move_corrupt_file_aside(cache_file_path);
            CacheContainer::default()
        }
    }
}

/// Rename the unusable cache file to `<name>.corrupt-<UTC timestamp>` (with
/// milliseconds, as the C# does) so it can be inspected. If the rename fails,
/// the file is left where it is; the next save replaces it.
fn move_corrupt_file_aside(cache_file_path: &Path) {
    let now = std::time::SystemTime::now()
        .duration_since(std::time::UNIX_EPOCH)
        .unwrap_or_default();
    let millis = now.subsec_millis();
    let total = now.as_secs() as i64;
    let (y, m, d) = civil_from_days(total.div_euclid(86_400));
    let s = total.rem_euclid(86_400);
    let stamp = format!(
        "{y:04}{m:02}{d:02}{h:02}{mi:02}{s:02}{millis:03}",
        h = s / 3600,
        mi = (s % 3600) / 60,
        s = s % 60
    );
    let target = format!(
        "{}{CORRUPT_SUFFIX}{stamp}",
        cache_file_path.to_string_lossy()
    );
    std::fs::rename(cache_file_path, &target).ok();
}

fn civil_from_days(days: i64) -> (i64, u32, u32) {
    let z = days + 719_468;
    let era = z.div_euclid(146_097);
    let doe = z.rem_euclid(146_097);
    let yoe = (doe - doe / 1460 + doe / 36_524 - doe / 146_096) / 365;
    let y = yoe + era * 400;
    let doy = doe - (365 * yoe + yoe / 4 - yoe / 100);
    let mp = (5 * doy + 2) / 153;
    let d = (doy - (153 * mp + 2) / 5 + 1) as u32;
    let m = if mp < 10 { mp + 3 } else { mp - 9 } as u32;
    (if m <= 2 { y + 1 } else { y }, m, d)
}

/// `<name>.tmp` before the extension — "atomic.json" → "atomic.json.tmp".
fn temp_file_path(cache_file_path: &Path) -> PathBuf {
    with_infix_suffix(cache_file_path, TEMP_SUFFIX)
}

/// `<name>.bak` before the extension.
fn backup_file_path(cache_file_path: &Path) -> PathBuf {
    with_infix_suffix(cache_file_path, BACKUP_SUFFIX)
}

fn with_infix_suffix(cache_file_path: &Path, suffix: &str) -> PathBuf {
    let (stem, ext) = match cache_file_path.extension().and_then(|e| e.to_str()) {
        Some(ext) => (cache_file_path.with_extension(""), format!(".{ext}")),
        None => (cache_file_path.to_path_buf(), String::new()),
    };
    PathBuf::from(format!("{}{suffix}{ext}", stem.to_string_lossy()))
}

/// Save the whole cache. The JSON is written to `<name>.tmp`, then it replaces
/// the cache file via the move-based fallback (the cache file moves to
/// `<name>.bak`, the temp file moves into place, the backup is removed; if the
/// second move fails the backup is moved back). The temp file is removed if
/// anything fails, and the error is rethrown.
fn save_cache<T: Serialize>(cache_file_path: &Path, container: &CacheContainer<T>) -> Result<()> {
    let json = serde_json::to_string_pretty(container)?;
    let temp_path = temp_file_path(cache_file_path);

    let run = || -> Result<()> {
        std::fs::write(&temp_path, json.as_bytes())?;
        if cache_file_path.exists() {
            // Move-based replace (D-154): cache → .bak, temp → cache, delete .bak.
            let backup_path = backup_file_path(cache_file_path);
            std::fs::rename(cache_file_path, &backup_path)?;
            if std::fs::rename(&temp_path, cache_file_path).is_err() {
                std::fs::rename(&backup_path, cache_file_path)?;
                anyhow::bail!(
                    "the temp file could not be moved into place; the previous cache file was kept"
                );
            }
            std::fs::remove_file(&backup_path).ok();
        } else {
            std::fs::rename(&temp_path, cache_file_path)?;
        }
        Ok(())
    };

    match run() {
        Ok(()) => Ok(()),
        Err(err) => {
            std::fs::remove_file(&temp_path).ok();
            Err(err)
        }
    }
}
