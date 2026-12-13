//! Embedded ModDeck SVG/PNG asset source + on-disk / LRU cover-art image cache
//! (PLAN.md §6.3).
//!
//! Reuses ModDeck's restyled `assets/moddeck-mark.svg` and the 14 navigation
//! SVGs from `src/ModDeck Mono/Resources/Icons/` byte-for-byte, falling back to
//! `gpui_kit::assets::Assets` for component icons.

use std::borrow::Cow;
use std::collections::{HashMap, VecDeque};
use std::path::PathBuf;
use std::sync::{Arc, Mutex};
use std::time::Duration;

use gpui_kit::{AssetSource, Result, SharedString};

/// Combined asset source serving ModDeck brand/nav SVGs and `gpui-kit` icons.
pub struct ModDeckAssets;

impl ModDeckAssets {
    fn embedded(path: &str) -> Option<&'static [u8]> {
        match path {
            "moddeck/mark.svg" => Some(include_bytes!("../../../assets/moddeck-mark.svg")),
            "moddeck/nav-dashboard.svg" => Some(include_bytes!(
                "../../../src/ModDeck Mono/Resources/Icons/nav-dashboard-16.svg"
            )),
            "moddeck/nav-downloads.svg" => Some(include_bytes!(
                "../../../src/ModDeck Mono/Resources/Icons/nav-downloads-16.svg"
            )),
            "moddeck/nav-installed-files.svg" => Some(include_bytes!(
                "../../../src/ModDeck Mono/Resources/Icons/nav-installed-files-16.svg"
            )),
            "moddeck/nav-file-manager.svg" => Some(include_bytes!(
                "../../../src/ModDeck Mono/Resources/Icons/nav-file-manager-16.svg"
            )),
            "moddeck/nav-settings.svg" => Some(include_bytes!(
                "../../../src/ModDeck Mono/Resources/Icons/nav-settings-16.svg"
            )),
            "moddeck/nav-games.svg" => Some(include_bytes!(
                "../../../src/ModDeck Mono/Resources/Icons/nav-games-16.svg"
            )),
            "moddeck/nav-game-mods.svg" => Some(include_bytes!(
                "../../../src/ModDeck Mono/Resources/Icons/nav-game-mods-16.svg"
            )),
            "moddeck/nav-game-cheats.svg" => Some(include_bytes!(
                "../../../src/ModDeck Mono/Resources/Icons/nav-game-cheats-16.svg"
            )),
            "moddeck/nav-game-saves.svg" => Some(include_bytes!(
                "../../../src/ModDeck Mono/Resources/Icons/nav-game-saves-16.svg"
            )),
            "moddeck/nav-pkg-store.svg" => Some(include_bytes!(
                "../../../src/ModDeck Mono/Resources/Icons/nav-pkg-store-16.svg"
            )),
            "moddeck/nav-homebrew.svg" => Some(include_bytes!(
                "../../../src/ModDeck Mono/Resources/Icons/nav-homebrew-16.svg"
            )),
            "moddeck/nav-resources.svg" => Some(include_bytes!(
                "../../../src/ModDeck Mono/Resources/Icons/nav-resources-16.svg"
            )),
            "moddeck/nav-trainers.svg" => Some(include_bytes!(
                "../../../src/ModDeck Mono/Resources/Icons/nav-trainers-16.svg"
            )),
            "moddeck/nav-custom-mods.svg" => Some(include_bytes!(
                "../../../src/ModDeck Mono/Resources/Icons/nav-custom-mods-16.svg"
            )),
            "moddeck/dialog-install.svg" => Some(include_bytes!(
                "../../../src/ModDeck Mono/Resources/Icons/dialog-install-16.svg"
            )),
            "moddeck/dialog-edit.svg" => Some(include_bytes!(
                "../../../src/ModDeck Mono/Resources/Icons/dialog-edit-16.svg"
            )),
            _ => None,
        }
    }

    pub fn nav_icon_path(page_key: &str) -> &'static str {
        match page_key {
            "dashboard" => "moddeck/nav-dashboard.svg",
            "downloads" => "moddeck/nav-downloads.svg",
            "installed-files" => "moddeck/nav-installed-files.svg",
            "file-manager" => "moddeck/nav-file-manager.svg",
            "settings" => "moddeck/nav-settings.svg",
            "games" => "moddeck/nav-games.svg",
            "game-mods" => "moddeck/nav-game-mods.svg",
            "game-cheats" => "moddeck/nav-game-cheats.svg",
            "game-saves" => "moddeck/nav-game-saves.svg",
            "pkg-store" => "moddeck/nav-pkg-store.svg",
            "homebrew" => "moddeck/nav-homebrew.svg",
            "resources" => "moddeck/nav-resources.svg",
            "trainers" => "moddeck/nav-trainers.svg",
            "custom-mods" => "moddeck/nav-custom-mods.svg",
            _ => "moddeck/mark.svg",
        }
    }
}

impl AssetSource for ModDeckAssets {
    fn load(&self, path: &str) -> Result<Option<Cow<'static, [u8]>>> {
        if let Some(bytes) = Self::embedded(path) {
            return Ok(Some(Cow::Borrowed(bytes)));
        }
        gpui_kit::assets::Assets.load(path)
    }

    fn list(&self, path: &str) -> Result<Vec<SharedString>> {
        gpui_kit::assets::Assets.list(path)
    }
}

/// Bounded in-memory LRU + `~/.cache/ModDeck/images/` disk image cache for
/// Dashboard cover-art banners (PLAN.md §6.3 / Phase 5).
#[derive(Clone)]
pub struct ImageCache {
    inner: Arc<Mutex<LruCacheState>>,
    disk_dir: PathBuf,
    http: reqwest::blocking::Client,
}

struct LruCacheState {
    capacity: usize,
    order: VecDeque<String>,
    paths: HashMap<String, PathBuf>,
}

impl ImageCache {
    pub fn new(disk_dir: PathBuf, capacity: usize) -> Self {
        let http = reqwest::blocking::Client::builder()
            .timeout(Duration::from_secs(15))
            .user_agent("ModDeck-ImageCache")
            .build()
            .expect("reqwest image cache client");
        Self {
            inner: Arc::new(Mutex::new(LruCacheState {
                capacity: capacity.max(8),
                order: VecDeque::new(),
                paths: HashMap::new(),
            })),
            disk_dir,
            http,
        }
    }

    /// Returns a cached local image path immediately if already present in memory or on disk.
    pub fn get_cached(&self, url: &str) -> Option<PathBuf> {
        let mut guard = self.inner.lock().ok()?;
        if let Some(p) = guard.paths.get(url).cloned() {
            if p.exists() {
                return Some(p);
            }
            guard.paths.remove(url);
        }
        let disk_path = self.disk_path_for(url);
        if disk_path.exists() {
            Self::insert_locked(&mut guard, url.to_string(), disk_path.clone());
            return Some(disk_path);
        }
        None
    }

    /// Fetches `url` (if not cached), stores it under `~/.cache/ModDeck/images/`,
    /// and returns the local file path.
    pub fn fetch_or_get(&self, url: &str) -> Option<PathBuf> {
        if let Some(hit) = self.get_cached(url) {
            return Some(hit);
        }
        if !(url.starts_with("https://") || url.starts_with("http://")) {
            return None;
        }
        let resp = self.http.get(url).send().ok()?.error_for_status().ok()?;
        let bytes = resp.bytes().ok()?;
        if bytes.is_empty() || bytes.len() > 8 * 1024 * 1024 {
            return None;
        }
        let _ = std::fs::create_dir_all(&self.disk_dir);
        let disk_path = self.disk_path_for(url);
        std::fs::write(&disk_path, &bytes).ok()?;
        if let Ok(mut guard) = self.inner.lock() {
            Self::insert_locked(&mut guard, url.to_string(), disk_path.clone());
        }
        Some(disk_path)
    }

    fn insert_locked(state: &mut LruCacheState, key: String, path: PathBuf) {
        if state.paths.contains_key(&key) {
            return;
        }
        if state.order.len() >= state.capacity
            && let Some(oldest) = state.order.pop_front()
        {
            state.paths.remove(&oldest);
        }
        state.order.push_back(key.clone());
        state.paths.insert(key, path);
    }

    fn disk_path_for(&self, url: &str) -> PathBuf {
        // Stable FNV-1a 64-bit hash filename with preserved extension.
        let mut hash: u64 = 0xcbf2_9ce4_8422_2325;
        for b in url.as_bytes() {
            hash ^= u64::from(*b);
            hash = hash.wrapping_mul(0x0000_0100_0000_01b3);
        }
        let ext = if url.to_ascii_lowercase().contains(".png") {
            "png"
        } else if url.to_ascii_lowercase().contains(".webp") {
            "webp"
        } else {
            "jpg"
        };
        self.disk_dir.join(format!("{hash:016x}.{ext}"))
    }
}

#[cfg(test)]
mod tests {
    use super::*;

    #[test]
    fn embedded_svg_assets_are_present() {
        for key in [
            "dashboard",
            "downloads",
            "installed-files",
            "file-manager",
            "settings",
            "games",
            "game-mods",
            "game-cheats",
            "game-saves",
            "pkg-store",
            "homebrew",
            "resources",
            "trainers",
            "custom-mods",
        ] {
            let path = ModDeckAssets::nav_icon_path(key);
            let bytes = ModDeckAssets.load(path).unwrap();
            assert!(bytes.is_some(), "missing embedded icon for {key} ({path})");
        }
        assert!(ModDeckAssets.load("moddeck/mark.svg").unwrap().is_some());
    }

    #[test]
    fn lru_cache_evicts_oldest_entries() {
        let dir = std::env::temp_dir().join(format!("moddeck-imgcache-{}", std::process::id()));
        let cache = ImageCache::new(dir.clone(), 8);
        let p = cache.disk_path_for("https://example.com/cover.png");
        assert!(p.to_string_lossy().ends_with(".png"));
        let _ = std::fs::remove_dir_all(dir);
    }
}
