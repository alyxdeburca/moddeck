//! Database DTOs for `db.modco.ie`.
//!
//! The `db.modco.ie` JSON feeds use PascalCase property names, so every type
//! renames its fields accordingly. Defaults mirror the standard field defaults
//! (e.g. `firmware_type = "n/a"`), and unknown properties are ignored.

use serde::{Deserialize, Deserializer, Serialize};

/// Newtonsoft parity: one explicit `"Field": null` must not abort a whole
/// feed parse. `#[serde(default)]` covers missing fields, but a present
/// `null` still fails strict deserialization, so non-`Option` fields carry
/// this helper: a `null` (or a missing field) becomes `Default::default()`.
fn null_to_default<'de, D, T>(deserializer: D) -> Result<T, D::Error>
where
    D: Deserializer<'de>,
    T: Default + Deserialize<'de>,
{
    let value: Option<T> = Deserialize::deserialize(deserializer)?;
    Ok(value.unwrap_or_default())
}

/// The same null tolerance for a region that C# default-populates to "n/a".
fn null_to_default_na<'de, D>(deserializer: D) -> Result<String, D::Error>
where
    D: Deserializer<'de>,
{
    match Option::<String>::deserialize(deserializer)? {
        Some(value) => Ok(value),
        None => Ok(default_na()),
    }
}

/// Library category type.
#[derive(Debug, Clone, Copy, PartialEq, Eq, Serialize, Deserialize)]
#[serde(rename_all = "lowercase")]
pub enum CategoryType {
    Game,
    Homebrew,
    Resource,
    Package,
}

impl CategoryType {
    /// Port of `CategoryItem.CategoryType`'s switch — unknown stays Game.
    pub fn from_type_str(type_str: &str) -> Self {
        match type_str {
            "game" => CategoryType::Game,
            "homebrew" => CategoryType::Homebrew,
            "resource" => CategoryType::Resource,
            "package" => CategoryType::Package,
            _ => CategoryType::Game,
        }
    }
}

/// Port of `CategoryItem`.
#[derive(Debug, Clone, Serialize, Deserialize)]
#[serde(rename_all = "PascalCase")]
pub struct CategoryItem {
    #[serde(default, deserialize_with = "null_to_default")]
    pub id: String,
    #[serde(default, deserialize_with = "null_to_default")]
    pub title: String,
    #[serde(rename = "Type")]
    pub kind: String,
    #[serde(default, deserialize_with = "null_to_default")]
    pub regions: Vec<String>,
}

impl CategoryItem {
    pub fn category_type(&self) -> CategoryType {
        CategoryType::from_type_str(&self.kind)
    }
}

/// Port of `DownloadFiles` (per-download entry inside mods/saves/homebrew).
#[derive(Debug, Clone, Serialize, Deserialize, PartialEq)]
#[serde(rename_all = "PascalCase")]
pub struct DownloadFiles {
    #[serde(default, deserialize_with = "null_to_default")]
    pub name: String,
    /// C# default-populates "n/a" when the JSON omits it (a null too).
    #[serde(default = "default_na", deserialize_with = "null_to_default_na")]
    pub region: String,
    #[serde(default)]
    pub version: Option<String>,
    #[serde(default)]
    pub last_updated: Option<String>,
    #[serde(default, deserialize_with = "null_to_default")]
    pub url: String,
    #[serde(default, deserialize_with = "null_to_default")]
    pub install_paths: Vec<String>,
}

fn default_na() -> String {
    "n/a".to_string()
}

impl Default for DownloadFiles {
    /// Matches the C# property initializers (`Name`/`Version`/`Url` unset →
    /// null/empty, `Region` default-populated to "n/a").
    fn default() -> Self {
        Self {
            name: String::new(),
            region: default_na(),
            version: None,
            last_updated: None,
            url: String::new(),
            install_paths: Vec::new(),
        }
    }
}

impl DownloadFiles {
    /// Any files installed to a game folder? (`{REGION}` placeholder.)
    pub fn requires_game_region(&self) -> bool {
        self.install_paths.iter().any(|p| p.contains("{REGION}"))
    }
    /// Any files installed to a profile user's folder? (`{USERID}`)
    pub fn requires_user_id(&self) -> bool {
        self.install_paths.iter().any(|p| p.contains("{USERID}"))
    }
    /// Any files installed to a USB device? (`{USBDEV}`)
    pub fn requires_usb_device(&self) -> bool {
        self.install_paths.iter().any(|p| p.contains("{USBDEV}"))
    }
    /// Any files installed in the `dev_hdd0/game/` folder?
    pub fn installs_to_game_folder(&self) -> bool {
        self.install_paths
            .iter()
            .any(|p| p.contains("dev_hdd0/game/"))
    }
    /// Any files installed at the `dev_rebug` (firmware) folder?
    pub fn installs_to_rebug_folder(&self) -> bool {
        self.install_paths
            .iter()
            .any(|p| p.starts_with("/dev_rebug/"))
    }
}

/// Port of `ModItemData` (PS3/Xbox360 game mods, homebrew, resources).
#[derive(Debug, Clone, Serialize, Deserialize)]
#[serde(rename_all = "PascalCase")]
pub struct ModItemData {
    #[serde(default)]
    pub platform: Option<String>,
    #[serde(default, deserialize_with = "null_to_default")]
    pub id: i64,
    #[serde(default, deserialize_with = "null_to_default")]
    pub category_id: String,
    #[serde(default, deserialize_with = "null_to_default")]
    pub name: String,
    #[serde(default = "default_na", deserialize_with = "null_to_default_na")]
    pub firmware_type: String,
    #[serde(default = "default_na", deserialize_with = "null_to_default_na")]
    pub region: String,
    #[serde(
        default = "default_unknown",
        deserialize_with = "null_to_default_unknown"
    )]
    pub created_by: String,
    #[serde(default)]
    pub submitted_by: Option<String>,
    #[serde(default)]
    pub version: Option<String>,
    #[serde(default)]
    pub game_mode: Option<String>,
    #[serde(default)]
    pub mod_type: Option<String>,
    #[serde(default)]
    pub description: Option<String>,
    #[serde(default, rename = "DownloadFiles")]
    pub download_files: Vec<DownloadFiles>,
}

fn default_unknown() -> String {
    "Unknown".to_string()
}

/// The same null tolerance for a created-by that C# default-populates to
/// "Unknown".
fn null_to_default_unknown<'de, D>(deserializer: D) -> Result<String, D::Error>
where
    D: Deserializer<'de>,
{
    match Option::<String>::deserialize(deserializer)? {
        Some(value) => Ok(value),
        None => Ok(default_unknown()),
    }
}

/// Port of `GameSaveItemData` (game saves for PS3 and Xbox 360).
#[derive(Debug, Clone, Serialize, Deserialize)]
#[serde(rename_all = "PascalCase")]
pub struct GameSaveItemData {
    #[serde(default)]
    pub platform: Option<String>,
    #[serde(default, deserialize_with = "null_to_default")]
    pub id: i64,
    #[serde(default, deserialize_with = "null_to_default")]
    pub category_id: String,
    #[serde(default, deserialize_with = "null_to_default")]
    pub name: String,
    #[serde(default)]
    pub region: Option<String>,
    #[serde(default)]
    pub last_updated: Option<String>,
    #[serde(default)]
    pub created_by: Option<String>,
    #[serde(default)]
    pub submitted_by: Option<String>,
    #[serde(default)]
    pub version: Option<String>,
    #[serde(default)]
    pub game_mode: Option<String>,
    #[serde(default)]
    pub description: Option<String>,
    #[serde(default, rename = "DownloadFiles")]
    pub download_files: Vec<DownloadFiles>,
}

/// Port of `AppItemFile` (PS4 package file entry).
#[derive(Debug, Clone, Default, Serialize, Deserialize)]
#[serde(rename_all = "PascalCase")]
pub struct AppItemFile {
    #[serde(default)]
    pub last_updated: Option<String>,
    #[serde(default, deserialize_with = "null_to_default")]
    pub name: String,
    #[serde(default)]
    pub version: Option<String>,
    #[serde(default)]
    pub playable_version: Option<String>,
    #[serde(default, deserialize_with = "null_to_default")]
    pub install_path: String,
}

impl AppItemFile {
    /// Port of `GetFileUrl(titleId)`.
    pub fn file_url(&self, title_id: &str) -> String {
        format!(
            "https://pkg-zone.com/download/ps4/{}/{}",
            title_id,
            self.version.as_deref().unwrap_or_default()
        )
    }
    /// Port of `GetFileName(titleId)`.
    pub fn file_name(&self, title_id: &str) -> String {
        format!(
            "{}/{}",
            title_id,
            self.version.as_deref().unwrap_or_default()
        )
    }
}

/// Port of `AppItemData` (PS4 homebrew apps).
#[derive(Debug, Clone, Serialize, Deserialize)]
#[serde(rename_all = "PascalCase")]
pub struct AppItemData {
    #[serde(default)]
    pub platform: Option<String>,
    #[serde(default, deserialize_with = "null_to_default")]
    pub id: i64,
    #[serde(default, deserialize_with = "null_to_default")]
    pub category_id: String,
    #[serde(default, deserialize_with = "null_to_default")]
    pub name: String,
    #[serde(
        default = "default_unknown",
        deserialize_with = "null_to_default_unknown"
    )]
    pub created_by: String,
    #[serde(default)]
    pub submitted_by: Option<String>,
    #[serde(default)]
    pub version: Option<String>,
    #[serde(default)]
    pub playable_version: Option<String>,
    #[serde(default)]
    pub content_id: Option<String>,
    #[serde(default)]
    pub title_id: Option<String>,
    #[serde(default)]
    pub description: Option<String>,
    #[serde(default, rename = "DownloadFiles")]
    pub download_files: Vec<AppItemFile>,
}

/// Manual so `created_by` matches the serde default ("Unknown"), keeping
/// `Default` coherent with `Deserialize`.
impl Default for AppItemData {
    fn default() -> Self {
        AppItemData {
            platform: None,
            id: 0,
            category_id: String::new(),
            name: String::new(),
            created_by: default_unknown(),
            submitted_by: None,
            version: None,
            playable_version: None,
            content_id: None,
            title_id: None,
            description: None,
            download_files: Vec::new(),
        }
    }
}

/// Port of `PackageItemData` (PS3 PKG store entries).
#[derive(Debug, Clone, Serialize, Deserialize)]
#[serde(rename_all = "PascalCase")]
pub struct PackageItemData {
    /// Newtonsoft defaults a missing value-type `Id` to 0 — and most package
    /// entries omit it entirely (7239 of the first fixture's entries).
    #[serde(default, deserialize_with = "null_to_default")]
    pub id: i64,
    #[serde(default)]
    pub category: Option<String>,
    #[serde(default)]
    pub title_id: Option<String>,
    #[serde(default)]
    pub region: Option<String>,
    #[serde(default)]
    pub name: Option<String>,
    #[serde(default)]
    pub url: Option<String>,
    #[serde(default)]
    pub rap: Option<String>,
    #[serde(default)]
    pub content_id: Option<String>,
    #[serde(default)]
    pub modified_date: Option<String>,
    #[serde(default)]
    pub download_rap: Option<String>,
    #[serde(default)]
    pub size: Option<String>,
    #[serde(default)]
    pub sha256: Option<String>,
}

impl PackageItemData {
    /// Port of `IsNameMissing`.
    pub fn is_name_missing(&self) -> bool {
        self.name.as_deref().unwrap_or_default().is_empty()
    }
    /// Port of `IsUrlMissing` (`MISSING` sentinel or empty).
    pub fn is_url_missing(&self) -> bool {
        matches!(self.url.as_deref(), None | Some("") | Some("MISSING"))
    }
}

/// Port of `TrainerItem` (one trainer file for a game).
#[derive(Debug, Clone, Serialize, Deserialize)]
#[serde(rename_all = "PascalCase")]
pub struct TrainerItem {
    #[serde(default)]
    pub last_updated: Option<String>,
    #[serde(default, deserialize_with = "null_to_default")]
    pub name: String,
    #[serde(default, rename = "Type")]
    pub kind: Option<String>,
    #[serde(default, deserialize_with = "null_to_default")]
    pub url: String,
    #[serde(default, deserialize_with = "null_to_default")]
    pub install_paths: Vec<String>,
}

impl TrainerItem {
    /// Port of `TrainerItem.GetType` — Aurora else Xbdm.
    pub fn trainer_type(&self) -> TrainerType {
        if self
            .kind
            .as_deref()
            .is_some_and(|kind| kind.eq_ignore_ascii_case("aurora"))
        {
            TrainerType::Aurora
        } else {
            TrainerType::Xbdm
        }
    }
}

/// Xbox 360 trainer type.
#[derive(Debug, Clone, Copy, PartialEq, Eq, Serialize, Deserialize)]
#[serde(rename_all = "lowercase")]
pub enum TrainerType {
    Aurora,
    Xbdm,
}

/// Port of `TrainerGameItem` (Xbox 360 trainers, grouped by game).
#[derive(Debug, Clone, Serialize, Deserialize)]
#[serde(rename_all = "PascalCase")]
pub struct TrainerGameItem {
    #[serde(default, deserialize_with = "null_to_default")]
    pub title_id: String,
    #[serde(default)]
    pub description: Option<String>,
    #[serde(default, rename = "Trainers")]
    pub trainers: Vec<TrainerItem>,
}

/// Patch entry types for the Xbox 360 game patches database (JSON uses
/// lowercase snake_case keys — see `GamePatchItemData`).
#[derive(Debug, Clone, Serialize, Deserialize)]
pub struct GamePatchItemData {
    #[serde(rename = "hash")]
    pub hash: Option<String>,
    #[serde(rename = "title_id")]
    pub title_id: Option<String>,
    #[serde(rename = "title_name")]
    pub title_name: Option<String>,
    #[serde(rename = "patch")]
    pub patch: Option<Vec<PatchEntry>>,
}

#[derive(Debug, Clone, Serialize, Deserialize)]
pub struct PatchEntry {
    #[serde(rename = "author")]
    pub author: Option<String>,
    #[serde(rename = "desc", default, skip_serializing_if = "Option::is_none")]
    pub desc: Option<String>,
    #[serde(rename = "is_enabled", default, deserialize_with = "null_to_default")]
    pub is_enabled: bool,
    #[serde(rename = "name")]
    pub name: Option<String>,
    #[serde(rename = "be32", default, skip_serializing_if = "Option::is_none")]
    pub be32: Option<Vec<PatchWrite<u32>>>,
    #[serde(rename = "be16", default, skip_serializing_if = "Option::is_none")]
    pub be16: Option<Vec<PatchWrite<u16>>>,
    #[serde(rename = "be8", default, skip_serializing_if = "Option::is_none")]
    pub be8: Option<Vec<PatchWrite<u8>>>,
}

#[derive(Debug, Clone, Serialize, Deserialize)]
pub struct PatchWrite<T> {
    #[serde(rename = "address", default, deserialize_with = "null_to_default")]
    pub address: u32,
    #[serde(rename = "value")]
    pub value: T,
}

// ---- Collection wrappers (the root objects of each endpoint JSON) ----

/// Root of `categories.json` (`CategoriesData`).
#[derive(Debug, Clone, Serialize, Deserialize)]
#[serde(rename_all = "PascalCase")]
pub struct CategoriesData {
    #[serde(default)]
    pub last_updated: Option<String>,
    #[serde(default, deserialize_with = "null_to_default", rename = "Categories")]
    pub categories: Vec<CategoryItem>,
}

/// Root of the mods endpoints (`ModsData`): game-mods, homebrew, resources.
#[derive(Debug, Clone, Serialize, Deserialize)]
#[serde(rename_all = "PascalCase")]
pub struct ModsData {
    #[serde(default, deserialize_with = "null_to_default", rename = "Library")]
    pub library: Vec<ModItemData>,
}

/// Root of the PS3 package endpoints (`PackagesData`).
#[derive(Debug, Clone, Serialize, Deserialize)]
#[serde(rename_all = "PascalCase")]
pub struct PackagesData {
    #[serde(default)]
    pub category: Option<String>,
    #[serde(default, deserialize_with = "null_to_default", rename = "Packages")]
    pub packages: Vec<PackageItemData>,
}

/// Root of `xbox360/trainers.json` (`TrainersData`).
#[derive(Debug, Clone, Serialize, Deserialize)]
#[serde(rename_all = "PascalCase")]
pub struct TrainersData {
    #[serde(default, deserialize_with = "null_to_default", rename = "Library")]
    pub library: Vec<TrainerGameItem>,
}

/// Root of `game-saves.json` (`GameSavesData`).
#[derive(Debug, Clone, Serialize, Deserialize)]
#[serde(rename_all = "PascalCase")]
pub struct GameSavesData {
    #[serde(default, deserialize_with = "null_to_default", rename = "GameSaves")]
    pub game_saves: Vec<GameSaveItemData>,
}

/// Root of `ps4/homebrew.json` (`AppsData`).
#[derive(Debug, Clone, Serialize, Deserialize)]
#[serde(rename_all = "PascalCase")]
pub struct AppsData {
    #[serde(default, deserialize_with = "null_to_default", rename = "Library")]
    pub library: Vec<AppItemData>,
}

/// Root of `ps3/cheats/games.json` (`GamesDataPS3`).
#[derive(Debug, Clone, Serialize, Deserialize)]
#[serde(rename_all = "PascalCase")]
pub struct GamesDataPs3 {
    #[serde(default, deserialize_with = "null_to_default", rename = "Games")]
    pub games: Vec<GameItemDataPs3>,
}

/// Port of the PS3 `GameItemData` (cheats index entry).
#[derive(Debug, Clone, Serialize, Deserialize)]
#[serde(rename_all = "PascalCase")]
pub struct GameItemDataPs3 {
    #[serde(rename = "Game", default, deserialize_with = "null_to_default")]
    pub game: String,
    #[serde(rename = "Region", default, deserialize_with = "null_to_default")]
    pub region: String,
    #[serde(rename = "Version", default, deserialize_with = "null_to_default")]
    pub version: String,
    #[serde(rename = "File", default, deserialize_with = "null_to_default")]
    pub file: String,
}

/// Root of the Xbox 360 game-patches database (`GamePatchesData`).
#[derive(Debug, Clone, Serialize, Deserialize)]
#[serde(rename_all = "PascalCase")]
pub struct GamePatchesData {
    #[serde(default, deserialize_with = "null_to_default", rename = "GamePatches")]
    pub game_patches: Vec<GamePatchItemData>,
}

// ---- Dashboard (favorites + stats) ----

/// Root of `favorite-games.json` (`FavoriteGamesData`).
#[derive(Debug, Clone, Serialize, Deserialize)]
#[serde(rename_all = "PascalCase")]
pub struct FavoriteGamesData {
    #[serde(default, deserialize_with = "null_to_default", rename = "Favorites")]
    pub favorites: Vec<FavoriteGame>,
}

/// Port of `FavoriteGamesData.Favorite`.
#[derive(Debug, Clone, Serialize, Deserialize)]
#[serde(rename_all = "PascalCase")]
pub struct FavoriteGame {
    #[serde(default, deserialize_with = "null_to_default")]
    pub category_id: String,
    #[serde(default)]
    pub message: Option<String>,
    #[serde(default)]
    pub image_url: Option<String>,
    #[serde(default)]
    pub platform: Option<String>,
}

/// Root of `favorite-mods.json` (`FavoriteModsData`).
#[derive(Debug, Clone, Serialize, Deserialize)]
#[serde(rename_all = "PascalCase")]
pub struct FavoriteModsData {
    #[serde(default, deserialize_with = "null_to_default", rename = "Favorites")]
    pub favorites: Vec<FavoriteMod>,
}

/// Port of `FavoriteModsData.Favorite`.
#[derive(Debug, Clone, Serialize, Deserialize)]
#[serde(rename_all = "PascalCase")]
pub struct FavoriteMod {
    #[serde(default, deserialize_with = "null_to_default")]
    pub category_id: String,
    #[serde(rename = "ModId", default, deserialize_with = "null_to_default")]
    pub mod_id: i64,
    #[serde(default)]
    pub name: Option<String>,
    #[serde(default)]
    pub message: Option<String>,
    #[serde(default)]
    pub image_url: Option<String>,
    #[serde(default)]
    pub platform: Option<String>,
}

/// Port of `StatsData` — note the JSON uses camelCase here (upstream stats
/// file), unlike the PascalCase database files.
#[derive(Debug, Clone, Copy, Serialize, Deserialize)]
#[serde(rename_all = "camelCase")]
pub struct StatsData {
    #[serde(default, deserialize_with = "null_to_default")]
    pub total_downloads: i64,
    #[serde(default, deserialize_with = "null_to_default")]
    pub total_mods: i64,
}

// ---- Backup files (port of `Models/Resources/BackupFilesData.cs`) ----

/// Port of `BackupFile`.
#[derive(Debug, Clone, Serialize, Deserialize, PartialEq)]
#[serde(rename_all = "PascalCase", default)]
pub struct BackupFile {
    #[serde(deserialize_with = "null_to_default")]
    pub platform: crate::enums::Platform,
    pub category_id: Option<String>,
    pub file_name: Option<String>,
    pub local_path: Option<String>,
    pub install_path: Option<String>,
    pub created_date: Option<String>,
}

impl Default for BackupFile {
    fn default() -> Self {
        Self {
            platform: crate::enums::Platform::Ps3,
            category_id: None,
            file_name: None,
            local_path: None,
            install_path: None,
            created_date: None,
        }
    }
}

/// Port of `BackupFilesData` — the records only; the FTP download part of
/// `CreateBackupFile` belongs to the console layer (Phase 2).
#[derive(Debug, Clone, Default, Serialize, Deserialize, PartialEq)]
#[serde(rename_all = "PascalCase", default)]
pub struct BackupFilesData {
    #[serde(default, deserialize_with = "null_to_default", rename = "BackupFiles")]
    pub backup_files: Vec<BackupFile>,
}

impl BackupFilesData {
    /// Port of `GetGameFileBackup`: platform equal, category id and file name
    /// and install path contained ignoring case.
    pub fn get_game_file_backup(
        &self,
        platform: crate::enums::Platform,
        game_id: &str,
        file_name: &str,
        install_path: &str,
    ) -> Option<&BackupFile> {
        // The lower-cased needles are computed once, not once per record.
        let file_name_lc = file_name.to_ascii_lowercase();
        let install_path_lc = install_path.to_ascii_lowercase();
        self.backup_files.iter().find(|item| {
            item.platform == platform
                && item
                    .category_id
                    .as_deref()
                    .is_some_and(|c| c.eq_ignore_ascii_case(game_id))
                && item
                    .file_name
                    .as_deref()
                    .is_some_and(|f| f.to_ascii_lowercase().contains(&file_name_lc))
                && item
                    .install_path
                    .as_deref()
                    .is_some_and(|p| p.to_ascii_lowercase().contains(&install_path_lc))
        })
    }

    /// Port of `GetGameBackupFolder(ModItemData)`: Backup Files + category id.
    pub fn game_backup_folder(&self, category_id: &str) -> String {
        format!(
            "{}/{}",
            crate::io::UserFolders::current().backup_files,
            category_id
        )
    }

    /// Port of `UpdateBackupFile`: add when the index is `None`, else replace.
    pub fn update_backup_file(&mut self, index: Option<usize>, backup_file: BackupFile) {
        match index {
            None => self.backup_files.push(backup_file),
            Some(i) if i < self.backup_files.len() => self.backup_files[i] = backup_file,
            Some(_) => self.backup_files.push(backup_file),
        }
    }
}
