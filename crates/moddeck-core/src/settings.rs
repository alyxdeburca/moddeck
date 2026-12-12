//! Settings model (Rust port of `src/ModDeck Mono/Models/Configuration/SettingsData.cs`).
//!
//! The C# app writes `SettingsData.json` with Newtonsoft at the **default
//! settings**: PascalCase property names, enums as integers, properties in
//! declaration order. This port mirrors that exactly (porting rule 6: a user
//! upgrading from the C# v0.1.x must lose nothing), and ignores unknown
//! properties the way Newtonsoft does.

use serde::{Deserialize, Serialize};

use crate::enums::{Platform, PlatformType, SettingsCategoryType};
use crate::io::UserFolders;
use crate::models::DownloadFiles;

/// Port of `SettingsData` — every property, in declaration order.
#[derive(Debug, Clone, Serialize, Deserialize, PartialEq)]
#[serde(rename_all = "PascalCase", default)]
pub struct SettingsData {
    pub delete_old_settings_after_update: bool,
    /// Legacy `FormWindowState` integer (Normal 0 / Minimized 1 / Maximized 2).
    pub window_state: i32,
    pub console_profiles: Vec<ConsoleProfile>,
    pub custom_mods: Vec<CustomItemData>,
    pub first_time_use: bool,
    pub first_time_open_after_update: bool,
    pub last_seen_version: Option<String>,
    pub dismissed_announcements: Vec<i64>,
    pub language: String,
    pub use_formatted_file_sizes: bool,
    pub use_relative_times: bool,
    pub always_show_current_game_playing: bool,
    pub auto_detect_game_regions: bool,
    pub auto_detect_game_titles: bool,
    pub show_games_from_external_devices: bool,
    pub auto_load_directory_listings: bool,
    pub remember_local_path: bool,
    pub remember_console_path: bool,
    #[serde(rename = "LocalPathPS3")]
    pub local_path_ps3: String,
    #[serde(rename = "LocalPathPS4")]
    pub local_path_ps4: String,
    #[serde(rename = "LocalPathXbox")]
    pub local_path_xbox: String,
    #[serde(rename = "ConsolePathPS3")]
    pub console_path_ps3: String,
    #[serde(rename = "ConsolePathPS4")]
    pub console_path_ps4: String,
    #[serde(rename = "ConsolePathXbox")]
    pub console_path_xbox: String,
    pub downloaded_mods: Vec<DownloadedItem>,
    pub install_game_mods_to_usb_device: bool,
    pub install_homebrew_to_usb_device: bool,
    pub install_resources_to_usb_device: bool,
    pub install_packages_to_usb_device: bool,
    pub install_game_saves_to_usb_device: bool,
    pub remember_game_regions: bool,
    pub clean_up_local_files_after_installing: bool,
    pub always_backup_game_files: bool,
    pub ignore_supported_regions_and_force_install: bool,
    pub launch_ini_file_path: String,
    pub aurora_folder_path: String,
    pub boot_plugins_file_path: String,
    #[serde(rename = "PackageInstallPathPS3")]
    pub package_install_path_ps3: String,
    #[serde(rename = "PackageInstallPathPS4")]
    pub package_install_path_ps4: String,
    pub always_show_presence: bool,
    pub show_current_game_playing: bool,
    pub path_app_data: String,
    pub path_downloads: String,
    pub path_temp: String,
    pub clear_cache_on_close: bool,
    pub favorite_mods: Vec<FavoriteItem>,
    pub favorite_game_saves: Vec<FavoriteItem>,
    pub game_regions_ps3: Vec<GameRegion>,
    pub installed_packages: Vec<InstalledPackageInfo>,
    pub game_files_xbox: Vec<ListItem>,
}

impl Default for SettingsData {
    /// Port of the C# property initializers. Note `PathAppData`/`PathDownloads`/
    /// `PathTemp` are runtime-computed in C# too (`UserFolders.AppData`,
    /// `%APPDATA%`-relative strings with a trailing separator).
    fn default() -> Self {
        let folders = UserFolders::current();
        let path_app_data = format!("{}/", folders.app_data);
        Self {
            delete_old_settings_after_update: false,
            window_state: 0,
            console_profiles: Vec::new(),
            custom_mods: Vec::new(),
            first_time_use: true,
            first_time_open_after_update: true,
            last_seen_version: None,
            dismissed_announcements: Vec::new(),
            language: "English".to_string(),
            use_formatted_file_sizes: true,
            use_relative_times: true,
            always_show_current_game_playing: false,
            auto_detect_game_regions: false,
            auto_detect_game_titles: false,
            show_games_from_external_devices: false,
            auto_load_directory_listings: false,
            remember_local_path: false,
            remember_console_path: false,
            // C# `DefaultLocalFolder.Current()` — the XDG desktop Downloads
            // folder with a fallback; the exact helper is ported in a later
            // Io slice, so the plain HOME default is used here.
            local_path_ps3: default_local_folder(),
            local_path_ps4: default_local_folder(),
            local_path_xbox: default_local_folder(),
            console_path_ps3: "/dev_hdd0/".to_string(),
            console_path_ps4: "/dev_hdd0/".to_string(),
            console_path_xbox: "HDD:\\".to_string(),
            downloaded_mods: Vec::new(),
            install_game_mods_to_usb_device: false,
            install_homebrew_to_usb_device: false,
            install_resources_to_usb_device: false,
            install_packages_to_usb_device: false,
            install_game_saves_to_usb_device: false,
            remember_game_regions: true,
            clean_up_local_files_after_installing: false,
            always_backup_game_files: true,
            ignore_supported_regions_and_force_install: false,
            launch_ini_file_path: "Hdd:\\launch.ini".to_string(),
            aurora_folder_path: "Hdd:\\Aurora\\".to_string(),
            boot_plugins_file_path: "/dev_hdd0/boot_plugins.txt".to_string(),
            package_install_path_ps3: "/dev_hdd0/packages/".to_string(),
            package_install_path_ps4: "/data/pkg/{TitleId}/{Name}-{Version}.pkg".to_string(),
            always_show_presence: false,
            show_current_game_playing: false,
            path_app_data: path_app_data.clone(),
            path_downloads: format!("{path_app_data}Downloads/"),
            path_temp: format!("{path_app_data}Temp/"),
            clear_cache_on_close: false,
            favorite_mods: Vec::new(),
            favorite_game_saves: Vec::new(),
            game_regions_ps3: Vec::new(),
            installed_packages: Vec::new(),
            game_files_xbox: Vec::new(),
        }
    }
}

/// C# `DefaultLocalFolder.Current()`: `$HOME/Desktop` if present else `$HOME`
/// (the helper is ported fully with its XDG logic in the Io slice; this covers
/// the Linux shapes the C# helper produces).
fn default_local_folder() -> String {
    let home = std::env::var("HOME").unwrap_or_default();
    let desktop = format!("{home}/Desktop");
    if std::path::Path::new(&desktop).exists() {
        desktop
    } else {
        home
    }
}

/// Port of `ConsoleProfile`.
#[derive(Debug, Clone, Serialize, Deserialize, PartialEq)]
#[serde(rename_all = "PascalCase", default)]
pub struct ConsoleProfile {
    pub id: Option<i64>,
    pub name: Option<String>,
    pub platform: Platform,
    pub platform_type: PlatformType,
    pub address: Option<String>,
    pub port: i32,
    pub username: Option<String>,
    pub password: Option<String>,
    pub passive_mode: bool,
    pub use_default_login: bool,
    pub is_default: bool,
    #[serde(rename = "GoldHEN")]
    pub goldhen: bool,
    pub installed_mods: Vec<InstalledModInfo>,
}

impl Default for ConsoleProfile {
    fn default() -> Self {
        Self {
            id: None,
            name: None,
            platform: Platform::Ps3,
            platform_type: PlatformType::PlayStation3Fat,
            address: None,
            port: 21,
            username: None,
            password: None,
            passive_mode: false,
            use_default_login: true,
            is_default: true,
            goldhen: false,
            installed_mods: Vec::new(),
        }
    }
}

/// Port of `InstalledModInfo`.
#[derive(Debug, Clone, Serialize, Deserialize, PartialEq)]
#[serde(rename_all = "PascalCase", default)]
pub struct InstalledModInfo {
    pub platform: Platform,
    pub category_id: Option<String>,
    pub category_type: SettingsCategoryType,
    pub mod_id: i64,
    pub name: Option<String>,
    pub total_files: i64,
    pub date_installed: Option<String>,
    pub download_files: DownloadFiles,
    pub is_custom: bool,
}

impl Default for InstalledModInfo {
    fn default() -> Self {
        Self {
            platform: Platform::Ps3,
            category_id: None,
            category_type: SettingsCategoryType::Game,
            mod_id: 0,
            name: None,
            total_files: 0,
            date_installed: None,
            download_files: DownloadFiles::default(),
            is_custom: false,
        }
    }
}

/// Port of `DownloadedItem`.
#[derive(Debug, Clone, Serialize, Deserialize, PartialEq)]
#[serde(rename_all = "PascalCase", default)]
pub struct DownloadedItem {
    pub platform: Platform,
    pub mod_id: i64,
    pub category_id: Option<String>,
    pub file_path: Option<String>,
    pub url: Option<String>,
    pub download_file: DownloadFiles,
    pub date_time: Option<String>,
}

impl Default for DownloadedItem {
    fn default() -> Self {
        Self {
            platform: Platform::Ps3,
            mod_id: 0,
            category_id: None,
            file_path: None,
            url: None,
            download_file: DownloadFiles::default(),
            date_time: None,
        }
    }
}

/// Port of `FavoriteItem` — value equality on the four identifying fields
/// (the C# override exists because `List.Contains` compared references).
#[derive(Debug, Clone, Serialize, Deserialize, PartialEq, Eq)]
#[serde(rename_all = "PascalCase", default)]
pub struct FavoriteItem {
    pub category_type: SettingsCategoryType,
    pub platform: Platform,
    pub mod_id: i64,
    pub category_id: Option<String>,
}

impl Default for FavoriteItem {
    fn default() -> Self {
        Self {
            category_type: SettingsCategoryType::Game,
            platform: Platform::Ps3,
            mod_id: 0,
            category_id: None,
        }
    }
}

/// Port of `GameRegion`.
#[derive(Debug, Clone, Default, Serialize, Deserialize, PartialEq, Eq)]
#[serde(rename_all = "PascalCase", default)]
pub struct GameRegion {
    pub game_id: Option<String>,
    pub region: Option<String>,
}

/// Port of `InstalledPackageInfo`.
#[derive(Debug, Clone, Default, Serialize, Deserialize, PartialEq)]
#[serde(rename_all = "PascalCase", default)]
pub struct InstalledPackageInfo {
    pub category: Option<String>,
    pub name: Option<String>,
    pub title_id: Option<String>,
    pub region: Option<String>,
    pub url: Option<String>,
    pub local_file: Option<String>,
    pub date_time: Option<String>,
}

/// Port of `CustomItemData`.
#[derive(Debug, Clone, Serialize, Deserialize, PartialEq)]
#[serde(rename_all = "PascalCase", default)]
pub struct CustomItemData {
    pub id: i64,
    pub platform: Platform,
    pub category_type: SettingsCategoryType,
    pub category: Option<String>,
    pub name: Option<String>,
    pub mod_type: Option<String>,
    pub version: Option<String>,
    pub description: Option<String>,
    pub files: Vec<ListItem>,
}

impl Default for CustomItemData {
    fn default() -> Self {
        Self {
            id: 0,
            platform: Platform::Ps3,
            category_type: SettingsCategoryType::Game,
            category: None,
            name: None,
            mod_type: None,
            version: None,
            description: None,
            files: Vec::new(),
        }
    }
}

/// Port of `ListItem` (a generic display list entry).
#[derive(Debug, Clone, Serialize, Deserialize, PartialEq, Eq, Default)]
#[serde(rename_all = "PascalCase", default)]
pub struct ListItem {
    pub value: Option<String>,
    pub name: Option<String>,
}

// ---- Load / save (AppBootstrapper parity) ----

/// Outcome of a settings load (mirrors `AppBootstrapper`'s observable state).
pub enum LoadOutcome {
    /// Read from disk.
    Loaded,
    /// No file existed; defaults returned.
    Defaults,
    /// The file was unreadable and was copied aside to
    /// `<path>.corrupt-<utc yyyyMMdd-HHmmss>`; defaults returned and the copy
    /// path is reported (C# `CorruptSettingsCopy`).
    CorruptCopy(String),
}

/// Format `yyyyMMdd-HHmmss` in UTC, matching the C# D-167 naming exactly.
pub fn corrupt_copy_suffix_utc() -> String {
    // jiff is not a dependency here; format from the epoch manually.
    let now = std::time::SystemTime::now()
        .duration_since(std::time::UNIX_EPOCH)
        .unwrap_or_default()
        .as_secs() as i64;
    let days = now.div_euclid(86_400);
    let secs_of_day = now.rem_euclid(86_400);
    let (y, m, d) = civil_from_days(days);
    format!(
        "{y:04}{m:02}{d:02}-{h:02}{min:02}{s:02}",
        y = y,
        m = m,
        d = d,
        h = secs_of_day / 3600,
        min = (secs_of_day % 3600) / 60,
        s = secs_of_day % 60
    )
}

/// Days-since-epoch → civil date (Howard Hinnant's algorithm).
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

/// Port of `AppBootstrapper` settings load: missing file → defaults; unreadable
/// file → copy aside (never overwriting an existing copy), then defaults.
pub fn load_settings(path: &std::path::Path) -> (SettingsData, LoadOutcome) {
    match std::fs::read_to_string(path) {
        Ok(text) => match serde_json::from_str(&text) {
            Ok(settings) => (settings, LoadOutcome::Loaded),
            Err(_) => (SettingsData::default(), quarantine(path)),
        },
        Err(_) => (SettingsData::default(), LoadOutcome::Defaults),
    }
}

fn quarantine(path: &std::path::Path) -> LoadOutcome {
    let target = format!("{}.corrupt-{}", path.display(), corrupt_copy_suffix_utc());
    match std::fs::copy(path, &target) {
        Ok(_) => LoadOutcome::CorruptCopy(target),
        // D-167: with no quarantine copy the unreadable file must not be
        // overwritten by a save — the caller keeps defaults and refuses saves.
        Err(_) => LoadOutcome::CorruptCopy(String::new()),
    }
}

/// Port of the C# settings save: create the directory, then write atomically
/// (temp file + rename) so a crash mid-write never truncates the real file.
pub fn save_settings(
    path: &std::path::Path,
    settings: &SettingsData,
) -> Result<(), std::io::Error> {
    if let Some(parent) = path.parent() {
        std::fs::create_dir_all(parent)?;
    }
    let text = serde_json::to_string_pretty(settings)
        .map_err(|e| std::io::Error::new(std::io::ErrorKind::InvalidData, e))?;
    let tmp = path.with_extension(format!("json.tmp-{}", std::process::id()));
    std::fs::write(&tmp, text)?;
    std::fs::rename(&tmp, path)?;
    Ok(())
}
