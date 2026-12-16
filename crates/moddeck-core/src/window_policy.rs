//! Window policy, shell page keys, navigation visibility rules, and
//! single-instance process guard (port of `Forms/Shell/WindowSizeDefaults.cs`,
//! `WindowStatePolicy.cs`, `ShellPageKeys.cs`, `Wiring/CustomModsNavRule.cs`,
//! `Forms/Ribbon/RibbonConsoleState.cs`, and `Runtime/Startup/SingleInstanceGuard.cs`).

use std::fs::{self, File, OpenOptions};
use std::io::Write;
use std::path::{Path, PathBuf};

use crate::enums::Platform;

/// Canonical page keys registered in `PageHost` (verbatim port of `ShellPageKeys.cs`).
pub mod page_keys {
    pub const DASHBOARD: &str = "dashboard";
    pub const DOWNLOADS: &str = "downloads";
    pub const INSTALLED_FILES: &str = "installed-files";
    pub const FILE_MANAGER: &str = "file-manager";
    pub const SETTINGS: &str = "settings";
    pub const CUSTOM_MODS: &str = "custom-mods";
    pub const GAME_MODS: &str = "game-mods";
    pub const HOMEBREW: &str = "homebrew";
    pub const TRAINERS: &str = "trainers";
    pub const RESOURCES: &str = "resources";
    pub const PKG_STORE: &str = "pkg-store";
    pub const GAMES: &str = "games";
    pub const GAME_SAVES: &str = "game-saves";
    pub const GAME_CHEATS: &str = "game-cheats";
    pub const ABOUT: &str = "about";

    pub const ALL: &[&str] = &[
        DASHBOARD,
        DOWNLOADS,
        INSTALLED_FILES,
        FILE_MANAGER,
        SETTINGS,
        CUSTOM_MODS,
        GAME_MODS,
        HOMEBREW,
        TRAINERS,
        RESOURCES,
        PKG_STORE,
        GAMES,
        GAME_SAVES,
        GAME_CHEATS,
        ABOUT,
    ];
}

/// Pure rectangle in screen pixels.
#[derive(Debug, Clone, Copy, PartialEq, Eq)]
pub struct ScreenRect {
    pub x: i32,
    pub y: i32,
    pub width: i32,
    pub height: i32,
}

impl ScreenRect {
    pub const fn new(x: i32, y: i32, width: i32, height: i32) -> Self {
        Self {
            x,
            y,
            width,
            height,
        }
    }

    pub fn intersect(self, other: Self) -> Self {
        let left = self.x.max(other.x);
        let top = self.y.max(other.y);
        let right = (self.x + self.width).min(other.x + other.width);
        let bottom = (self.y + self.height).min(other.y + other.height);
        if right > left && bottom > top {
            Self::new(left, top, right - left, bottom - top)
        } else {
            Self::new(0, 0, 0, 0)
        }
    }
}

/// Pure size in pixels.
#[derive(Debug, Clone, Copy, PartialEq, Eq)]
pub struct PixelSize {
    pub width: i32,
    pub height: i32,
}

impl PixelSize {
    pub const fn new(width: i32, height: i32) -> Self {
        Self { width, height }
    }
}

/// Port of `WindowSizeDefaults`.
pub const OLD_CLIENT_SIZE: PixelSize = PixelSize::new(1654, 876);
pub const OLD_MINIMUM_SIZE: PixelSize = PixelSize::new(1300, 700);

pub fn fit_client_size(
    desired_client: PixelSize,
    work_area: ScreenRect,
    chrome: PixelSize,
) -> PixelSize {
    if work_area.width <= 0 || work_area.height <= 0 {
        return desired_client;
    }
    let width = desired_client
        .width
        .min(work_area.width - chrome.width)
        .max(1);
    let height = desired_client
        .height
        .min(work_area.height - chrome.height)
        .max(1);
    PixelSize::new(width, height)
}

pub fn fit_minimum_size(minimum_window: PixelSize, work_area: ScreenRect) -> PixelSize {
    if work_area.width <= 0 || work_area.height <= 0 {
        return minimum_window;
    }
    PixelSize::new(
        minimum_window.width.min(work_area.width).max(1),
        minimum_window.height.min(work_area.height).max(1),
    )
}

/// Legacy `FormWindowState` integer representation (0=Normal, 1=Minimized, 2=Maximized).
#[derive(Debug, Clone, Copy, PartialEq, Eq)]
#[repr(i32)]
pub enum SavedWindowState {
    Normal = 0,
    Minimized = 1,
    Maximized = 2,
}

impl SavedWindowState {
    pub fn from_i32(v: i32) -> Option<Self> {
        match v {
            0 => Some(Self::Normal),
            1 => Some(Self::Minimized),
            2 => Some(Self::Maximized),
            _ => None,
        }
    }
}

pub const MIN_VISIBLE_WIDTH: i32 = 100;
pub const MIN_VISIBLE_HEIGHT: i32 = 50;
pub const MIN_BOUNDS_WIDTH: i32 = 200;
pub const MIN_BOUNDS_HEIGHT: i32 = 150;

/// Port of `WindowStatePolicy.StateToSave`.
pub fn window_state_to_save(current: SavedWindowState) -> SavedWindowState {
    if current == SavedWindowState::Maximized {
        SavedWindowState::Maximized
    } else {
        SavedWindowState::Normal
    }
}

/// Port of `WindowStatePolicy.IsUsable`.
pub fn bounds_are_usable(bounds: ScreenRect, working_areas: &[ScreenRect]) -> bool {
    if bounds.width < MIN_BOUNDS_WIDTH || bounds.height < MIN_BOUNDS_HEIGHT {
        return false;
    }
    working_areas.iter().any(|&area| {
        let overlap = bounds.intersect(area);
        overlap.width >= MIN_VISIBLE_WIDTH && overlap.height >= MIN_VISIBLE_HEIGHT
    })
}

/// Port of `WindowRestoreDecision`.
#[derive(Debug, Clone, PartialEq, Eq)]
pub struct WindowRestoreDecision {
    pub state: SavedWindowState,
    pub bounds: Option<ScreenRect>,
    pub reason: String,
}

/// Port of `WindowStatePolicy.Decide`.
pub fn decide_window_restore(
    saved_state: Option<i32>,
    saved_bounds: Option<ScreenRect>,
    working_areas: &[ScreenRect],
) -> WindowRestoreDecision {
    let (state, mut reason) = match saved_state.and_then(SavedWindowState::from_i32) {
        None if saved_state.is_none() => (
            SavedWindowState::Normal,
            "no saved state, normal window".to_string(),
        ),
        Some(SavedWindowState::Maximized) => (
            SavedWindowState::Maximized,
            "saved state is maximized".to_string(),
        ),
        Some(SavedWindowState::Normal) => (
            SavedWindowState::Normal,
            "saved state is normal".to_string(),
        ),
        Some(other) => (
            SavedWindowState::Normal,
            format!("saved state {other:?} is not restored, normal window"),
        ),
        None => (
            SavedWindowState::Normal,
            format!(
                "saved state {} is not restored, normal window",
                saved_state.unwrap_or(-1)
            ),
        ),
    };

    let bounds = match saved_bounds {
        Some(b) if bounds_are_usable(b, working_areas) => Some(b),
        Some(_) => {
            reason.push_str("; saved bounds are off-screen or too small, default size used");
            None
        }
        None => None,
    };

    WindowRestoreDecision {
        state,
        bounds,
        reason,
    }
}

/// Port of `CustomModsNavRule.IsVisible`.
pub fn custom_mods_nav_visible(debug_build: bool, owner_show_in_release: bool) -> bool {
    debug_build || owner_show_in_release
}

/// Returns which library leaves are visible for the active platform.
pub fn visible_library_pages(platform: Platform, include_custom_mods: bool) -> Vec<&'static str> {
    let mut leaves = Vec::new();
    match platform {
        Platform::Ps3 => {
            leaves.extend_from_slice(&[
                page_keys::GAMES,
                page_keys::GAME_MODS,
                page_keys::GAME_CHEATS,
                page_keys::GAME_SAVES,
                page_keys::PKG_STORE,
                page_keys::HOMEBREW,
                page_keys::RESOURCES,
            ]);
        }
        Platform::Xbox360 => {
            leaves.extend_from_slice(&[
                page_keys::GAMES,
                page_keys::GAME_MODS,
                page_keys::TRAINERS,
                page_keys::GAME_SAVES,
                page_keys::HOMEBREW,
            ]);
        }
        Platform::Ps4 => {
            leaves.extend_from_slice(&[page_keys::HOMEBREW]);
        }
    }
    if include_custom_mods {
        leaves.push(page_keys::CUSTOM_MODS);
    }
    leaves
}

/// Single-instance PID/lock-file guard (`SingleInstanceGuard` parity).
///
/// Uses an exclusive lock file under `lock_dir/moddeck.instance.lock`.
/// Dropping the guard removes the lock file.
pub struct SingleInstanceGuard {
    path: PathBuf,
    _file: File,
}

impl SingleInstanceGuard {
    /// Attempts to acquire the instance lock. Returns `Ok(None)` when another
    /// live ModDeck process holds the lock.
    pub fn try_acquire(lock_dir: &Path) -> std::io::Result<Option<Self>> {
        fs::create_dir_all(lock_dir)?;
        let path = lock_dir.join("moddeck.instance.lock");

        // Clean up a stale lock: a recorded dead PID is stale, and so is
        // garbage — a crash between creating the file and writing the PID
        // leaves an empty (or truncated) file that must not wedge startup
        // forever.
        if path.exists()
            && let Ok(content) = fs::read_to_string(&path)
            && match content.trim().parse::<u32>() {
                Ok(pid) => !is_pid_alive(pid),
                Err(_) => true,
            }
        {
            let _ = fs::remove_file(&path);
        }

        match OpenOptions::new().write(true).create_new(true).open(&path) {
            Ok(mut file) => {
                let _ = writeln!(file, "{}", std::process::id());
                let _ = file.flush();
                Ok(Some(Self { path, _file: file }))
            }
            Err(e) if e.kind() == std::io::ErrorKind::AlreadyExists => Ok(None),
            Err(e) => Err(e),
        }
    }

    pub fn lock_path(&self) -> &Path {
        &self.path
    }
}

impl Drop for SingleInstanceGuard {
    fn drop(&mut self) {
        let _ = fs::remove_file(&self.path);
    }
}

fn is_pid_alive(pid: u32) -> bool {
    if pid == 0 {
        return false;
    }
    #[cfg(target_os = "linux")]
    {
        Path::new(&format!("/proc/{pid}")).exists()
    }
    #[cfg(all(unix, not(target_os = "linux")))]
    {
        if pid == std::process::id() {
            return true;
        }
        std::process::Command::new("kill")
            .args(["-0", &pid.to_string()])
            .stdout(std::process::Stdio::null())
            .stderr(std::process::Stdio::null())
            .status()
            .is_ok_and(|s| s.success())
    }
    #[cfg(target_os = "windows")]
    {
        if pid == std::process::id() {
            return true;
        }
        std::process::Command::new("tasklist")
            .args(["/FI", &format!("PID eq {pid}"), "/NH"])
            .output()
            .is_ok_and(|out| {
                let text = String::from_utf8_lossy(&out.stdout);
                text.contains(&pid.to_string())
            })
    }
}

#[cfg(test)]
mod tests {
    use super::*;

    #[test]
    fn window_size_defaults_clamp_to_small_display() {
        let small = ScreenRect::new(0, 0, 1280, 720);
        let client = fit_client_size(OLD_CLIENT_SIZE, small, PixelSize::new(16, 39));
        assert_eq!(client, PixelSize::new(1264, 681));
        let min = fit_minimum_size(OLD_MINIMUM_SIZE, small);
        assert_eq!(min, PixelSize::new(1280, 700));
    }

    #[test]
    fn window_state_policy_never_restores_minimized() {
        let areas = [ScreenRect::new(0, 0, 1920, 1080)];
        assert_eq!(
            window_state_to_save(SavedWindowState::Minimized),
            SavedWindowState::Normal
        );
        assert_eq!(
            window_state_to_save(SavedWindowState::Maximized),
            SavedWindowState::Maximized
        );
        let d = decide_window_restore(Some(1), None, &areas);
        assert_eq!(d.state, SavedWindowState::Normal);
        let d_max = decide_window_restore(Some(2), None, &areas);
        assert_eq!(d_max.state, SavedWindowState::Maximized);
        // Off-screen bounds are dropped.
        let off = decide_window_restore(Some(0), Some(ScreenRect::new(4000, 0, 800, 600)), &areas);
        assert!(off.bounds.is_none());
    }

    #[test]
    fn single_instance_guard_blocks_second_holder_and_releases_on_drop() {
        let dir = std::env::temp_dir().join(format!(
            "moddeck-lock-test-{}",
            jiff::Timestamp::now().as_nanosecond()
        ));
        {
            let g1 = SingleInstanceGuard::try_acquire(&dir).unwrap();
            assert!(g1.is_some());
            let g2 = SingleInstanceGuard::try_acquire(&dir).unwrap();
            assert!(g2.is_none());
        }
        let g3 = SingleInstanceGuard::try_acquire(&dir).unwrap();
        assert!(g3.is_some());
        drop(g3);
        let _ = fs::remove_dir_all(dir);
    }

    #[test]
    fn platform_visible_leaves_match_rules() {
        let ps3 = visible_library_pages(Platform::Ps3, false);
        assert!(ps3.contains(&page_keys::PKG_STORE));
        assert!(!ps3.contains(&page_keys::TRAINERS));

        let x360 = visible_library_pages(Platform::Xbox360, false);
        assert!(x360.contains(&page_keys::TRAINERS));
        assert!(!x360.contains(&page_keys::PKG_STORE));

        let ps4 = visible_library_pages(Platform::Ps4, true);
        assert_eq!(ps4, vec![page_keys::HOMEBREW, page_keys::CUSTOM_MODS]);
    }

    // Audit R8: a garbage, empty or "stale" lock file is reclaimed, exactly
    // like one whose recorded PID is dead.
    #[test]
    fn garbage_lock_files_are_treated_as_stale() {
        let dir = std::env::temp_dir().join(format!(
            "moddeck-lock-garbage-{}-{}",
            std::process::id(),
            jiff::Timestamp::now().as_nanosecond()
        ));
        fs::create_dir_all(&dir).unwrap();
        let path = dir.join("moddeck.instance.lock");

        for garbage in ["stale", "", "   ", "not-a-pid", "-1"] {
            fs::write(&path, garbage).unwrap();
            let guard = SingleInstanceGuard::try_acquire(&dir).unwrap();
            assert!(
                guard.is_some(),
                "a {garbage:?} lock file does not wedge startup"
            );
            drop(guard);
        }

        // A dead PID stays reclaimable, and a live one (this process) still
        // blocks a second instance.
        fs::write(&path, format!("{}", u32::MAX - 1)).unwrap();
        assert!(SingleInstanceGuard::try_acquire(&dir).unwrap().is_some());
        fs::write(&path, format!("{}", std::process::id())).unwrap();
        assert!(SingleInstanceGuard::try_acquire(&dir).unwrap().is_none());

        let _ = fs::remove_dir_all(dir);
    }
}
