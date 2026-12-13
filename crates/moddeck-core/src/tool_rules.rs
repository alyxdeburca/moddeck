//! Pure tool rules (check-for-check ports of the subjects exercised by
//! `Tests/SelfCheck/ToolRuleChecks.cs` and `CustomModRulesChecks.cs`):
//!
//! - the profile platform combo mapping (`Forms/Dialogs/NewProfileDialog.cs`)
//! - the custom mod save rules (`Services/Extra/CustomModRules.cs`)
//! - blank name / empty creator refusals and the package read guard
//!   (`Services/Extra/NameRefusalRules.cs`)
//! - the Xbox serial box visibility rule (`Forms/Tools/XBOX/XboxHDKey.cs`)
//! - the catalogue load deadline (`Database/Client/DatabaseClient.cs`)
//!
//! The webMAN games listing parser subject of `ToolRuleChecks` is ported in
//! [`crate::webman_rules`] by its own owner. No dialogs, no network, no
//! console I/O here.

use crate::enums::{Platform, PlatformType};
use crate::models::CategoryType;
use crate::safe_path;

// ---- Profile platform combo (NewProfileDialog.cs) ----

/// The combo index for a platform type, the reverse of the type-for-position
/// table. The items are display labels, so a lookup by name never matched (the
/// profile opened with a blank platform). An unknown type gives -1, which the
/// save path already treats as "keep the profile as it is".
pub fn platform_combo_index(type_: PlatformType) -> i32 {
    match type_ {
        PlatformType::PlayStation3Fat => 0,
        PlatformType::PlayStation3Slim => 1,
        PlatformType::PlayStation3SuperSlim => 2,
        PlatformType::PlayStation4 => 3,
        PlatformType::Xbox360FatWhite => 4,
        PlatformType::Xbox360EliteFatBlack => 5,
        PlatformType::Xbox360Slim => 6,
        PlatformType::Xbox360SlimE => 7,
    }
}

/// `PlatformComboIndex` for a raw settings value: a value that is not one of
/// the enum discriminators has no position (-1).
pub fn platform_combo_index_of_discriminator(value: i32) -> i32 {
    match PlatformType::from_discriminator(value) {
        Some(type_) => platform_combo_index(type_),
        None => -1,
    }
}

/// The one table of the platform combo: position to platform type and
/// platform. `None` when the position is not listed (the caller then falls
/// back to PS3 Fat, as the old switch's default did).
pub fn try_platform_for_combo_index(index: i32) -> Option<(PlatformType, Platform)> {
    match index {
        0 => Some((PlatformType::PlayStation3Fat, Platform::Ps3)),
        1 => Some((PlatformType::PlayStation3Slim, Platform::Ps3)),
        2 => Some((PlatformType::PlayStation3SuperSlim, Platform::Ps3)),
        3 => Some((PlatformType::PlayStation4, Platform::Ps4)),
        4 => Some((PlatformType::Xbox360FatWhite, Platform::Xbox360)),
        5 => Some((PlatformType::Xbox360EliteFatBlack, Platform::Xbox360)),
        6 => Some((PlatformType::Xbox360Slim, Platform::Xbox360)),
        7 => Some((PlatformType::Xbox360SlimE, Platform::Xbox360)),
        _ => None,
    }
}

// ---- Custom mod rules (Services/Extra/CustomModRules.cs) ----

/// One row of the Installation Files grid in NewCustomDialog: a file on this
/// computer and where it goes on the console.
#[derive(Debug, Clone, Default)]
pub struct CustomModFileRow {
    /// The file on this computer (old grid column LABEL_LOCAL_FILE).
    pub local_path: String,
    /// The path on the console, including the file name (old grid column
    /// LABEL_INSTALL_PATH).
    pub install_path: String,
}

/// The values typed into NewCustomDialog, copied out of the controls before
/// they are checked or mapped. C# strings are nullable; a null and an empty
/// string behave the same in every rule below, so the port uses plain
/// `String`s.
#[derive(Debug, Clone)]
pub struct CustomModFormValues {
    /// The platform chosen in the Platform list.
    pub platform: Platform,
    /// False when the Platform list had no selection (D-125). Validate then
    /// refuses the save instead of using a default.
    pub platform_chosen: bool,
    /// The category type chosen in the Category Type list.
    pub category_type: CategoryType,
    /// The category text (the combo box accepts typed text).
    pub category: String,
    /// The name text.
    pub name: String,
    /// The mod type text (the combo box accepts typed text).
    pub mod_type: String,
    /// The version text.
    pub version: String,
    /// The description text.
    pub description: String,
    /// One entry per grid row, in grid order.
    pub files: Vec<CustomModFileRow>,
}

impl Default for CustomModFormValues {
    /// The C# property initializers: Platform = PS3, PlatformChosen = true,
    /// CategoryType = Game.
    fn default() -> Self {
        Self {
            platform: Platform::Ps3,
            platform_chosen: true,
            category_type: CategoryType::Game,
            category: String::new(),
            name: String::new(),
            mod_type: String::new(),
            version: String::new(),
            description: String::new(),
            files: Vec::new(),
        }
    }
}

/// One reason the form cannot be saved. `message` is the text shown to the
/// user.
#[derive(Debug, Clone, PartialEq, Eq)]
pub struct CustomModProblem {
    /// The field the problem is about.
    pub field: String,
    /// The text shown to the user.
    pub message: String,
}

impl CustomModProblem {
    pub fn new(field: &str, message: &str) -> Self {
        Self {
            field: field.to_string(),
            message: message.to_string(),
        }
    }
}

/// Port of `ListItem` (Extensions/DataExtensions.cs): a name/value pair stored
/// inside `CustomItemData.Files`. `name` keeps the local path and `value` the
/// install path, as the old grid columns did.
#[derive(Debug, Clone, Default, PartialEq, Eq)]
pub struct ListItem {
    pub value: String,
    pub name: String,
}

/// Port of `CustomItemData` (Models/Configuration/SettingsData.cs): a stored
/// custom mod, as the save maps onto it.
#[derive(Debug, Clone)]
pub struct CustomItemData {
    pub id: i64,
    pub platform: Platform,
    pub category_type: CategoryType,
    pub category: String,
    pub name: String,
    pub mod_type: String,
    pub version: String,
    pub description: String,
    pub files: Vec<ListItem>,
}

impl Default for CustomItemData {
    /// The C# property initializers (Id = 0, Platform = PS3,
    /// CategoryType = Game).
    fn default() -> Self {
        Self {
            id: 0,
            platform: Platform::Ps3,
            category_type: CategoryType::Game,
            category: String::new(),
            name: String::new(),
            mod_type: String::new(),
            version: String::new(),
            description: String::new(),
            files: Vec::new(),
        }
    }
}

/// Shown when a name is not a plain name. Matches the rules in
/// [`safe_path::is_safe_child_name`].
pub const NAME_RULE_MESSAGE: &str = "A name cannot be '.' or '..', cannot be only dots and spaces, cannot contain / \\ : or a control character, and cannot be a reserved device name such as CON.";

/// Check the typed values. Returns an empty list when the mod can be saved.
/// Messages keep the old form's wording (old NewCustomDialog.cs:181-208); the
/// name and file-row checks are new.
pub fn validate_custom_mod(values: &CustomModFormValues) -> Vec<CustomModProblem> {
    let mut problems = Vec::new();

    // D-125: a save with no platform is refused with a message; it is never
    // saved silently as PS3.
    if !values.platform_chosen {
        problems.push(CustomModProblem::new(
            "Platform",
            "You must choose a platform.",
        ));
    }

    if trimmed(&values.category).is_empty() {
        problems.push(CustomModProblem::new(
            "Category",
            "You must choose a category/game.",
        ));
    }

    let name = trimmed(&values.name);
    if name.is_empty() {
        problems.push(CustomModProblem::new("Name", "You must enter a name."));
    } else if !is_safe_name(Some(&name)) {
        problems.push(CustomModProblem::new("Name", NAME_RULE_MESSAGE));
    }

    if trimmed(&values.mod_type).is_empty() {
        problems.push(CustomModProblem::new(
            "ModType",
            "You must choose a mod type.",
        ));
    }

    if trimmed(&values.version).is_empty() {
        problems.push(CustomModProblem::new(
            "Version",
            "You must enter a version. Enter '1.0' if it doesn't have one.",
        ));
    }

    let rows = values.files.len();
    let rows_complete = values
        .files
        .iter()
        .all(|row| !trimmed(&row.local_path).is_empty() && !trimmed(&row.install_path).is_empty());

    if rows == 0 {
        problems.push(CustomModProblem::new(
            "Files",
            "You must have at least one file.",
        ));
    } else if !rows_complete {
        problems.push(CustomModProblem::new(
            "Files",
            "Each file needs a path on this computer and an install path on the console.",
        ));
    }

    problems
}

/// Copy the typed values onto a mod. Call only after
/// [`validate_custom_mod`] returned no problems. Every field is copied, and
/// every file row is kept (the old form kept only the last row, old
/// NewCustomDialog.cs:216-222).
pub fn copy_to_custom_mod(
    values: &CustomModFormValues,
    target: &mut CustomItemData,
    blank_description_text: &str,
) {
    target.platform = values.platform;
    target.category_type = values.category_type;
    target.category = trimmed(&values.category);
    target.name = trimmed(&values.name);
    target.mod_type = trimmed(&values.mod_type);
    target.version = trimmed(&values.version);
    target.description = if values.description.trim().is_empty() {
        blank_description_text.to_string()
    } else {
        values.description.trim().to_string()
    };

    target.files = values
        .files
        .iter()
        .map(|row| ListItem {
            name: trimmed(&row.local_path),
            value: trimmed(&row.install_path),
        })
        .collect();
}

/// The platform for a position in the Platform list (PlayStation 3,
/// PlayStation 4, Xbox 360), or `None` when out of range.
pub fn custom_mod_platform_for_index(index: i32) -> Option<Platform> {
    match index {
        0 => Some(Platform::Ps3),
        1 => Some(Platform::Ps4),
        2 => Some(Platform::Xbox360),
        _ => None,
    }
}

/// The Platform list position for a platform: the reverse of
/// [`custom_mod_platform_for_index`]. The list items are labels, so a lookup
/// by name never matched a saved mod's platform (the dialog opened with a
/// blank platform box). Returns -1 when the platform is not in the list.
pub fn custom_mod_index_for_platform(platform: Platform) -> i32 {
    match platform {
        Platform::Ps3 => 0,
        Platform::Ps4 => 1,
        Platform::Xbox360 => 2,
    }
}

/// Whether a name is a plain name. Delegates to the safe-path helper
/// ([`safe_path::is_safe_child_name`]), which owns the segment rules. Note:
/// that rule also refuses a colon and a slash, so a display name such as
/// "Mod: Ultimate" is refused (open decision D2).
pub fn is_safe_name(name: Option<&str>) -> bool {
    match name {
        Some(name) => !name.trim().is_empty() && safe_path::is_safe_child_name(Some(name.trim())),
        None => false,
    }
}

fn trimmed(value: &str) -> String {
    value.trim().to_string()
}

// ---- Name refusal rules (Services/Extra/NameRefusalRules.cs, D-85) ----

/// True for a package name with no usable text: null, empty, only spaces, or
/// only dots and spaces (for example "." or "...").
pub fn is_blank_package_name(name: Option<&str>) -> bool {
    let Some(name) = name else {
        return true;
    };
    name.trim().is_empty() || name.trim_matches([' ', '.']).is_empty()
}

/// True when no creator name remains: the text is empty, or every part between
/// the old separators ('/' and '&') is blank. The creator is used as a
/// download folder name, so an empty one cannot be installed.
pub fn is_empty_creator_name(created_by: Option<&str>) -> bool {
    let Some(created_by) = created_by else {
        return true;
    };
    if created_by.trim().is_empty() {
        return true;
    }
    created_by
        .split(['/', '&'])
        .all(|part| part.trim().is_empty())
}

/// Package read guard (Delaunay, 2026-11-28). Plain strings only, so the rule
/// does not depend on the database DTO. The old type reads Name and ContentId
/// inside its path properties and reads Rap inside IsRapRequired; with a null
/// field those reads throw. The adapter asks this rule first, so a null field
/// is refused (or treated as "no RAP") instead.
pub mod package_read_rules {
    /// .NET `string.IsNullOrWhiteSpace` (null, empty, or white space only) —
    /// what the C# HasName/HasNameAndContentId use.
    fn is_present(value: Option<&str>) -> bool {
        value.is_some_and(|value| !value.trim().is_empty())
    }

    /// True when both the name and the content id are present: the install and
    /// uninstall paths need them.
    pub fn has_name_and_content_id(name: Option<&str>, content_id: Option<&str>) -> bool {
        is_present(name) && is_present(content_id)
    }

    /// True when the package name is present (the uninstall path needs only
    /// the name).
    pub fn has_name(name: Option<&str>) -> bool {
        is_present(name)
    }

    /// Whether the RAP file is downloaded and installed. Same result as the
    /// old IsRapRequired && !IsRapMissing for a non-null Rap: required unless
    /// Rap is "NOT REQUIRED" with no URL; missing when Rap is "MISSING" or
    /// empty. A null Rap is treated as no RAP (the old code would have thrown
    /// here).
    pub fn include_rap(rap: Option<&str>, url: Option<&str>) -> bool {
        let Some(rap) = rap else {
            return false;
        };
        if rap.is_empty() {
            return false;
        }

        let required = rap != "NOT REQUIRED" || !is_null_or_empty(url);
        let missing = rap == "MISSING";
        required && !missing
    }

    /// .NET `string.IsNullOrEmpty` (true for null or empty; no trimming) —
    /// what the C# IncludeRap uses for the package URL.
    fn is_null_or_empty(value: Option<&str>) -> bool {
        value.is_none_or(|value| value.is_empty())
    }
}

// ---- Xbox serial box (Forms/Tools/XBOX/XboxHDKey.cs, DEV-xbox-serial-validation) ----

/// Pure rule: the console serial box is shown only for text that is present
/// and is not a 12-digit number. Empty text is not shown (nothing was typed
/// yet). Checked by ToolRules.XboxSerialBox.* (Tests/SelfCheck/ToolRuleChecks.cs).
pub fn should_show_console_serial_box(text: Option<&str>) -> bool {
    is_present(text) && !(text.is_some_and(|t| t.len() == 12) && is_numeric(text))
}

/// Pure rule: the motherboard serial box is shown only for text that is
/// present and is not a 16-character hexadecimal string.
pub fn should_show_motherboard_serial_box(text: Option<&str>) -> bool {
    is_present(text) && !(text.is_some_and(|t| t.len() == 16) && is_hexadecimal(text))
}

fn is_present(value: Option<&str>) -> bool {
    match value {
        Some(value) => !value.is_empty(),
        None => false,
    }
}

fn is_numeric(value: Option<&str>) -> bool {
    let Some(value) = value else {
        return false;
    };
    if value.is_empty() {
        return false;
    }
    value.bytes().all(|c| c.is_ascii_digit())
}

fn is_hexadecimal(value: Option<&str>) -> bool {
    let Some(value) = value else {
        return false;
    };
    if value.is_empty() {
        return false;
    }
    value.bytes().all(|c| c.is_ascii_hexdigit())
}

// ---- Catalogue load deadline (Database/Client/DatabaseClient.cs) ----

/// The overall limit for one catalogue load (all files together). Each request
/// keeps its own 30 s client timeout; this stops the sequential load from
/// running for minutes when a host is slow. Pure: the clock is passed in, so
/// no request is made and no time is read here.
///
/// C# `CatalogueDeadline.Limit` (`TimeSpan.FromSeconds(30)`).
pub const CATALOGUE_DEADLINE_LIMIT_SECONDS: i64 = 30;

/// `CatalogueDeadline.HasPassed`: true when the load has been running for the
/// whole limit or longer. `started_utc` and `now_utc` are epoch seconds (the
/// checks use whole seconds, and DateTime.UTC second precision is what the
/// deadline compares).
pub fn catalogue_deadline_has_passed(started_utc: i64, now_utc: i64) -> bool {
    now_utc - started_utc >= CATALOGUE_DEADLINE_LIMIT_SECONDS
}

/// `CatalogueDeadline.Remaining`: how much of the limit is left. Clamped at
/// zero — after the limit nothing is left, never negative.
pub fn catalogue_deadline_remaining(started_utc: i64, now_utc: i64) -> std::time::Duration {
    let left = CATALOGUE_DEADLINE_LIMIT_SECONDS - (now_utc - started_utc);
    if left > 0 {
        std::time::Duration::from_secs(left as u64)
    } else {
        std::time::Duration::ZERO
    }
}
