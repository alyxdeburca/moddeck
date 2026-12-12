//! Game region rules (Rust port of
//! `src/ModDeck Mono/Services/Extra/GameRegionPlanner.cs`). They take the data
//! they need as arguments, so the FTP calls, the dialogs and the settings
//! object stay with the caller. No console is needed to check them.

use crate::settings::GameRegion;

/// One row of the saved game regions list, with what the Save All check needs.
#[derive(Debug, Clone, PartialEq, Eq)]
pub struct GameRegionRow {
    pub game_id: String,
    pub game_title: String,
    pub region: String,
    /// The regions the game supports (the category's Regions).
    pub supported_regions: Vec<String>,
}

/// A folder to look for on the console: /dev_hdd0/game/<REGION>, for one game
/// and one of its regions.
#[derive(Debug, Clone, PartialEq, Eq)]
pub struct GameRegionProbe {
    pub game_id: String,
    pub region: String,
    pub console_path: String,
}

/// Why a region could not be used for an install.
#[derive(Debug, Clone, Copy, PartialEq, Eq)]
pub enum GameRegionFailure {
    None,
    /// No region was chosen or found (NO_GAME_REGION_SELECTED).
    NoRegionSelected,
    /// The region is not one the game supports (NOT_SUPPORTED_GAME_REGION).
    NotSupported,
    /// The console has no game folder for the region (NO_GAME_REGION_FOLDER_FOUND).
    NoRegionFolder,
}

/// Outcome of [`check_install_region`].
#[derive(Debug, Clone, PartialEq, Eq)]
pub struct GameRegionDecision {
    pub can_install: bool,
    pub failure: GameRegionFailure,
    /// The region to use. Empty when the install does not need one, or failed.
    pub region: String,
    /// True when the region should be saved to the settings.
    pub remember_region: bool,
}

impl Default for GameRegionDecision {
    fn default() -> Self {
        Self {
            can_install: true,
            failure: GameRegionFailure::None,
            region: String::new(),
            remember_region: false,
        }
    }
}

pub const REGION_FOLDER_ROOT: &str = "/dev_hdd0/game/";

/// The console folder that shows a region is installed: /dev_hdd0/game/<region>.
pub fn probe_path(region: Option<&str>) -> String {
    format!("{}{}", REGION_FOLDER_ROOT, region.unwrap_or(""))
}

/// Folders to probe for one game, one per supported region, in the category's
/// order.
pub fn plan_probes(game_id: &str, supported_regions: Option<&[String]>) -> Vec<GameRegionProbe> {
    let Some(supported) = supported_regions else {
        return Vec::new();
    };
    supported
        .iter()
        .filter(|r| !r.is_empty())
        .map(|region| GameRegionProbe {
            game_id: game_id.to_string(),
            region: region.clone(),
            console_path: probe_path(Some(region)),
        })
        .collect()
}

/// Folders to probe for the "Detect from console" button: every region of
/// every game, in the order given (game by game).
pub fn plan_detection<'a>(
    game_regions: impl IntoIterator<Item = (&'a str, &'a [String])>,
) -> Vec<GameRegionProbe> {
    game_regions
        .into_iter()
        .flat_map(|(game_id, regions)| plan_probes(game_id, Some(regions)))
        .collect()
}

/// Same rule as `SettingsData.UpdateGameRegion`: replace the region of a known
/// game id (ignoring case), else add a row.
pub fn upsert(saved: &mut Vec<GameRegion>, game_id: &str, region: &str) {
    let index = saved.iter().position(|x| {
        x.game_id
            .as_deref()
            .is_some_and(|g| g.eq_ignore_ascii_case(game_id))
    });
    match index {
        Some(i) => saved[i].region = Some(region.to_string()),
        None => saved.push(GameRegion {
            game_id: Some(game_id.to_string()),
            region: Some(region.to_string()),
        }),
    }
}

/// Save the probes that were found. A game with several hits ends with the
/// last one, as the old loop did. Pass `clear_first` to make the old
/// "all saved game regions will be cleared" warning true. Returns the number
/// of hits applied.
pub fn apply_detected(
    saved: &mut Vec<GameRegion>,
    found: &[GameRegionProbe],
    clear_first: bool,
) -> usize {
    if clear_first {
        saved.clear();
    }
    let mut applied = 0;
    for probe in found {
        if probe.game_id.is_empty() || probe.region.is_empty() {
            continue;
        }
        upsert(saved, &probe.game_id, &probe.region);
        applied += 1;
    }
    applied
}

/// The region saved for a game, or `None`. Returns `None` when remembering is
/// off (the install then asks or detects).
pub fn find_remembered(
    saved: &[GameRegion],
    game_id: &str,
    remember_game_regions: bool,
) -> Option<String> {
    if !remember_game_regions {
        return None;
    }
    saved
        .iter()
        .find(|entry| {
            entry
                .game_id
                .as_deref()
                .is_some_and(|g| g.eq_ignore_ascii_case(game_id))
                && !entry.region.as_deref().unwrap_or_default().is_empty()
        })
        .and_then(|e| e.region.clone())
}

/// True when the region is one of the supported ones (ignoring case). A null
/// or empty region is never supported.
pub fn is_supported(supported_regions: &[String], region: Option<&str>) -> bool {
    let Some(region) = region.filter(|r| !r.is_empty()) else {
        return false;
    };
    supported_regions
        .iter()
        .any(|s| s.eq_ignore_ascii_case(region))
}

/// Remove one saved region by row number. False when the row number is
/// outside the list (the old code called RemoveAt and threw when none was
/// focused).
pub fn remove_at(saved: &mut Vec<GameRegion>, index: usize) -> bool {
    if index >= saved.len() {
        return false;
    }
    saved.remove(index);
    true
}

/// The first row whose region is not supported by its game (the Save All
/// check). The old check was case sensitive; this one ignores case, like the
/// install check.
pub fn find_first_invalid<'a>(
    rows: impl IntoIterator<Item = &'a GameRegionRow>,
) -> Option<&'a GameRegionRow> {
    rows.into_iter()
        .find(|row| !is_supported(&row.supported_regions, Some(&row.region)))
}

/// Text of the "Invalid Region" box for a row from [`find_first_invalid`].
pub fn invalid_region_message(row: &GameRegionRow) -> String {
    format!(
        "Game Region: {} is not supported for Game Title: {}\n\nPlease change it to one that's supported for this game.",
        row.region, row.game_title
    )
}

/// The install-time region check from TransferDialog, after the region has
/// been found or chosen.
///
/// `legacy_inverted_folder_check`: the old code cancelled when a folder for
/// the region WAS found, and carried on when none was (the message says the
/// opposite). `false` (the default) cancels when none is found; `true` copies
/// the old behavior exactly.
#[allow(clippy::too_many_arguments)]
pub fn check_install_region(
    requires_game_region: bool,
    region: Option<&str>,
    mod_is_any_region: bool,
    supported_regions: &[String],
    console_game_folders: Option<&[String]>,
    remember_game_regions: bool,
    legacy_inverted_folder_check: bool,
) -> GameRegionDecision {
    let mut decision = GameRegionDecision::default();

    if !requires_game_region {
        return decision;
    }

    let region = region.filter(|r| !r.is_empty());
    let Some(region) = region else {
        decision.can_install = false;
        decision.failure = GameRegionFailure::NoRegionSelected;
        return decision;
    };

    if mod_is_any_region && !is_supported(supported_regions, Some(region)) {
        decision.can_install = false;
        decision.failure = GameRegionFailure::NotSupported;
        return decision;
    }

    if let Some(folders) = console_game_folders {
        let folder_found = folders.iter().any(|folder| {
            folder
                .to_ascii_lowercase()
                .contains(&region.to_ascii_lowercase())
        });
        let cancel = legacy_inverted_folder_check == folder_found;
        if cancel {
            decision.can_install = false;
            decision.failure = GameRegionFailure::NoRegionFolder;
            return decision;
        }
    }

    decision.region = region.to_string();
    decision.remember_region = remember_game_regions;
    decision
}
