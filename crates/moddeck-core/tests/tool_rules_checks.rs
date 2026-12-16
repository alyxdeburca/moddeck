//! Rust translation of `Tests/SelfCheck/ToolRuleChecks.cs` and
//! `Tests/SelfCheck/CustomModRulesChecks.cs` — every `SelfCheckCase` becomes
//! one `#[test]` with the same name in a comment.
//!
//! The ten `ToolRules.Games.*` cases of `ToolRuleChecks` (the webMAN games
//! listing parser) are NOT translated here: the webMAN parser is ported in
//! `webman_rules` by its own owner.

use moddeck_core::app_install::ps4_usb_copy_rules as rules;
use moddeck_core::enums::{Platform, PlatformType};
use moddeck_core::models::CategoryType;
use moddeck_core::tool_rules::*;

// ---- ToolRules.PlatformCombo ----

// ToolRules.PlatformCombo.TypeToPositionAndBack
#[test]
fn platform_combo_type_round_trip() {
    let listed_types = [
        PlatformType::PlayStation3Fat,
        PlatformType::PlayStation3Slim,
        PlatformType::PlayStation3SuperSlim,
        PlatformType::PlayStation4,
        PlatformType::Xbox360FatWhite,
        PlatformType::Xbox360EliteFatBlack,
        PlatformType::Xbox360Slim,
        PlatformType::Xbox360SlimE,
    ];
    let expected_platforms = [
        Platform::Ps3,
        Platform::Ps3,
        Platform::Ps3,
        Platform::Ps4,
        Platform::Xbox360,
        Platform::Xbox360,
        Platform::Xbox360,
        Platform::Xbox360,
    ];

    for i in 0..listed_types.len() {
        let position = platform_combo_index(listed_types[i]);
        assert!(
            position == i as i32,
            "type {:?} is at position {} (got {})",
            listed_types[i],
            i,
            position
        );

        let (type_, platform) = try_platform_for_combo_index(position)
            .unwrap_or_else(|| panic!("position {} is listed", position));
        assert_eq!(
            listed_types[i], type_,
            "position {} gives back the same type",
            position
        );
        assert_eq!(
            expected_platforms[i], platform,
            "position {} gives its platform",
            position
        );
    }
}

// ToolRules.PlatformCombo.PositionToTypeAndBack
#[test]
fn platform_combo_position_round_trip() {
    for position in 0..8 {
        let (type_, _platform) =
            try_platform_for_combo_index(position).expect("the position is listed");
        assert_eq!(
            position,
            platform_combo_index(type_),
            "type from position {} goes back to it",
            position
        );
    }
}

// ToolRules.PlatformCombo.OutsideTheListIsRefused
#[test]
fn platform_combo_outside() {
    assert!(
        try_platform_for_combo_index(8).is_none(),
        "position 8 is not listed"
    );
    assert!(
        try_platform_for_combo_index(-1).is_none(),
        "position -1 is not listed"
    );
    assert_eq!(
        platform_combo_index_of_discriminator(9999),
        -1,
        "a type that is not in the list has no position"
    );
}

// ---- ToolRules.CustomPlatform ----

// ToolRules.CustomPlatform.IndexAndBack
#[test]
fn custom_platform_index_round_trip() {
    for index in 0..3 {
        let platform = custom_mod_platform_for_index(index).expect("the position has a platform");
        assert_eq!(
            index,
            custom_mod_index_for_platform(platform),
            "position {} goes back to itself",
            index
        );
    }
}

// ToolRules.CustomPlatform.PlatformAndBack
#[test]
fn custom_platform_round_trip() {
    for platform in [Platform::Ps3, Platform::Ps4, Platform::Xbox360] {
        let index = custom_mod_index_for_platform(platform);
        assert!(index >= 0, "{:?} is in the list", platform);
        assert_eq!(
            custom_mod_platform_for_index(index),
            Some(platform),
            "{:?} goes back to itself",
            platform
        );
    }
}

// ToolRules.CustomPlatform.OutsideTheListIsRefused
#[test]
fn custom_platform_outside() {
    assert_eq!(
        custom_mod_platform_for_index(3),
        None,
        "position 3 is not listed"
    );
    assert_eq!(
        custom_mod_platform_for_index(-1),
        None,
        "position -1 is not listed"
    );
    // The C# casts 9999 to the enum; the port takes the raw value.
    assert_eq!(
        custom_mod_platform_for_index(9999),
        None,
        "a platform that is not in the list has no position"
    );
}

// ---- ToolRules.Ps4Guard ----

// ToolRules.Ps4Guard.ArchiveInsideDownloadsAllowed
#[test]
fn ps4_archive_inside() {
    // The archive is one plain file name inside the downloads folder: allowed.
    assert!(
        rules::can_delete_archive_file(
            Some("/srv/ModDeckDownloads"),
            Some("/srv/ModDeckDownloads/app.zip"),
            Some("/srv/ModDeckDownloads/app.zip"),
        ),
        "the recorded archive directly in the downloads folder is allowed"
    );
    assert!(
        rules::can_delete_archive_file(
            Some("/srv/ModDeckDownloads/"),
            Some("/srv/ModDeckDownloads/app.zip"),
            Some("/srv/ModDeckDownloads/app.zip"),
        ),
        "a trailing separator on the downloads folder does not change the answer"
    );
    assert!(
        rules::can_delete_archive_file(
            Some("/srv/ModDeckDownloads"),
            Some("/srv/ModDeckDownloads/Apps/app.zip"),
            Some("/srv/ModDeckDownloads/Apps/app.zip"),
        ),
        "the recorded archive in a subfolder is allowed when it is exactly the recorded path"
    );
    assert!(
        !rules::can_delete_archive_file(
            Some("/srv/ModDeckDownloads"),
            Some("/srv/ModDeckDownloads/Apps/other.zip"),
            Some("/srv/ModDeckDownloads/Apps/app.zip"),
        ),
        "another file in a subfolder is refused, even inside the downloads folder"
    );
    assert!(
        !rules::can_delete_archive_file(
            Some("/srv/ModDeckDownloads"),
            Some("/srv/ModDeckDownloads/app.zip"),
            Some(""),
        ),
        "no recorded path refuses"
    );
}

// ToolRules.Ps4Guard.SiblingFolderWithSamePrefixRefused
#[test]
fn ps4_sibling_prefix() {
    // "/srv/ModDeckDownloads2" starts with the same text but is a different folder.
    assert!(
        !rules::can_delete_archive_file(
            Some("/srv/ModDeckDownloads"),
            Some("/srv/ModDeckDownloads2/app.zip"),
            Some("/srv/ModDeckDownloads2/app.zip"),
        ),
        "an archive in a sibling folder with the same prefix is refused"
    );
    assert!(
        !rules::can_delete_download_folder(
            Some("/srv/ModDeckDownloads"),
            Some("/srv/ModDeckDownloads2/app"),
        ),
        "a folder in a sibling folder with the same prefix is refused"
    );
}

// ToolRules.Ps4Guard.NullInputsRefused
#[test]
fn ps4_null_inputs() {
    assert!(
        !rules::can_delete_archive_file(
            None,
            Some("/srv/ModDeckDownloads/app.zip"),
            Some("/srv/ModDeckDownloads/app.zip"),
        ),
        "a null downloads folder refuses"
    );
    assert!(
        !rules::can_delete_archive_file(
            Some("/srv/ModDeckDownloads"),
            None,
            Some("/srv/ModDeckDownloads/app.zip"),
        ),
        "a null archive path refuses"
    );
    assert!(
        !rules::can_delete_download_folder(None, Some("/srv/ModDeckDownloads/app")),
        "a null downloads folder refuses a folder"
    );
    assert!(
        !rules::can_delete_download_folder(Some("/srv/ModDeckDownloads"), None),
        "a null folder refuses"
    );
}

// ToolRules.Ps4Guard.DownloadFolderSiblingAndRootRefused
#[test]
fn ps4_folder_refusals() {
    // The downloads folder itself, a sibling with the same prefix and the root are never deleted.
    assert!(
        !rules::can_delete_download_folder(
            Some("/srv/ModDeckDownloads"),
            Some("/srv/ModDeckDownloads"),
        ),
        "the downloads folder is not deleted"
    );
    assert!(
        !rules::can_delete_download_folder(
            Some("/srv/ModDeckDownloads"),
            Some("/srv/ModDeckDownloads2"),
        ),
        "a sibling folder with the same prefix is not deleted"
    );
    assert!(
        !rules::can_delete_download_folder(Some("/srv/ModDeckDownloads"), Some("/")),
        "the file system root is not deleted"
    );
}

// ---- ToolRules.PackageRead ----

// ToolRules.PackageRead.NameAndContentId
#[test]
fn package_read_name_and_content_id() {
    let rule = package_read_rules::has_name_and_content_id;
    assert!(!rule(None, Some("CONTENT01")), "a null name is refused");
    assert!(!rule(Some("Game"), None), "a null content id is refused");
    assert!(
        !rule(Some("   "), Some("CONTENT01")),
        "a blank name is refused"
    );
    assert!(
        !rule(Some("Game"), Some("")),
        "an empty content id is refused"
    );
    assert!(
        rule(Some("Game"), Some("CONTENT01")),
        "a name and a content id together are accepted"
    );
}

// ToolRules.PackageRead.NameOnly
#[test]
fn package_read_name_only() {
    assert!(
        !package_read_rules::has_name(None),
        "a null name is refused for uninstall"
    );
    assert!(
        !package_read_rules::has_name(Some("")),
        "an empty name is refused for uninstall"
    );
    assert!(
        package_read_rules::has_name(Some("Game")),
        "a name is accepted for uninstall"
    );
}

// ToolRules.PackageRead.IncludeRap
#[test]
fn package_read_include_rap() {
    let include = package_read_rules::include_rap;
    const URL: &str = "https://example.invalid/package.pkg";
    assert!(
        !include(None, Some(URL)),
        "a null RAP is not required (no crash)"
    );
    assert!(
        !include(Some(""), Some(URL)),
        "an empty RAP is missing, so it is not included"
    );
    assert!(
        !include(Some("MISSING"), Some(URL)),
        "a MISSING RAP is not included"
    );
    assert!(
        !include(Some("NOT REQUIRED"), None),
        "NOT REQUIRED with no package URL is not included"
    );
    assert!(
        include(Some("NOT REQUIRED"), Some(URL)),
        "NOT REQUIRED with a package URL is still included (old IsRapRequired)"
    );
    assert!(
        include(Some("0123456789ABCDEF0123456789ABCDEF"), Some(URL)),
        "a real RAP value is included"
    );
}

// ---- ToolRules.XboxSerialBox ----

// ToolRules.XboxSerialBox.ConsoleSerial
#[test]
fn xbox_serial_box_console() {
    let rule = should_show_console_serial_box;
    assert!(!rule(None), "no text: no box");
    assert!(!rule(Some("")), "empty text: no box");
    assert!(
        rule(Some("12345678901")),
        "11 digits (incomplete) with text: box"
    );
    assert!(
        rule(Some("1234567890123")),
        "13 digits (too long) with text: box"
    );
    assert!(
        rule(Some("12345678901A")),
        "12 characters with a letter: box"
    );
    assert!(!rule(Some("123456789012")), "12 digits: valid, no box");
}

// ToolRules.XboxSerialBox.MotherboardSerial
#[test]
fn xbox_serial_box_motherboard() {
    let rule = should_show_motherboard_serial_box;
    assert!(!rule(None), "no text: no box");
    assert!(!rule(Some("")), "empty text: no box");
    assert!(rule(Some("ABCDEF")), "partial hex with text: box");
    assert!(rule(Some("0123456789ABCDEG")), "16 characters with G: box");
    assert!(
        !rule(Some("0123456789ABCDEF")),
        "16 upper-case hex digits: valid, no box"
    );
    assert!(
        !rule(Some("0123456789abcdef")),
        "16 lower-case hex digits: valid, no box"
    );
}

// ---- ToolRules.NameRefusal ----

// ToolRules.NameRefusal.BlankPackageNames
#[test]
fn name_refusal_blank_package() {
    assert!(is_blank_package_name(None), "null is blank");
    assert!(is_blank_package_name(Some("")), "empty is blank");
    assert!(is_blank_package_name(Some("   ")), "spaces only is blank");
    assert!(is_blank_package_name(Some(".")), "a dot alone is blank");
    assert!(
        is_blank_package_name(Some(" . . ")),
        "dots and spaces only is blank"
    );
    assert!(
        !is_blank_package_name(Some("EP0001-NPEB00001_00-APP.pkg")),
        "a real package name is not blank"
    );
    assert!(
        !is_blank_package_name(Some(".pkg")),
        "a name with text after the dot is not blank"
    );
}

// ToolRules.NameRefusal.EmptyCreatorNames
#[test]
fn name_refusal_empty_creator() {
    assert!(is_empty_creator_name(None), "no creator is empty");
    assert!(is_empty_creator_name(Some(" ")), "spaces only is empty");
    assert!(
        is_empty_creator_name(Some("/ & /")),
        "only separators is empty"
    );
    assert!(
        !is_empty_creator_name(Some("Team Alpha")),
        "a creator is not empty"
    );
    assert!(
        !is_empty_creator_name(Some("/ Team Beta")),
        "one creator after a separator is not empty"
    );
}

// ---- ToolRules.CatalogueDeadline ----

// ToolRules.CatalogueDeadline.Is30Seconds
#[test]
fn catalogue_deadline_is_30_seconds() {
    assert_eq!(
        CATALOGUE_DEADLINE_LIMIT_SECONDS, 30,
        "the whole catalogue load has a 30 second limit"
    );
}

// ToolRules.CatalogueDeadline.HasPassedAt30
#[test]
fn catalogue_deadline_has_passed_at_30() {
    let start = 1_792_243_200; // 2026-11-28 12:00:00 UTC
    assert!(
        !catalogue_deadline_has_passed(start, start + 29),
        "29 seconds is inside the limit"
    );
    assert!(
        catalogue_deadline_has_passed(start, start + 30),
        "exactly 30 seconds has passed the limit"
    );
}

// ToolRules.CatalogueDeadline.RemainingNeverNegative
#[test]
fn catalogue_deadline_remaining_never_negative() {
    let start = 1_792_243_200; // 2026-11-28 12:00:00 UTC
    assert_eq!(
        catalogue_deadline_remaining(start, start + 10),
        std::time::Duration::from_secs(20),
        "10 seconds in leaves 20"
    );
    assert_eq!(
        catalogue_deadline_remaining(start, start + 45),
        std::time::Duration::ZERO,
        "after the limit nothing is left, never negative"
    );
}

// ---- CustomMods.Validate ----

/// The canned good form of `CustomModRulesChecks.Good()`.
fn good() -> CustomModFormValues {
    let mut values = CustomModFormValues {
        platform: Platform::Ps3,
        category_type: CategoryType::Game,
        category: "Canned Game".into(),
        name: "Canned Mod".into(),
        mod_type: "EBOOT".into(),
        version: "1.0".into(),
        description: "A canned description.".into(),
        ..CustomModFormValues::default()
    };
    values.files.push(CustomModFileRow {
        local_path: "canned/EBOOT.BIN".into(),
        install_path: "/dev_hdd0/game/CANNED0001/USRDIR/EBOOT.BIN".into(),
    });
    values
}

fn find<'a>(problems: &'a [CustomModProblem], field: &str) -> Option<&'a CustomModProblem> {
    problems.iter().find(|p| p.field == field)
}

// CustomMods.Validate.CleanValuesAccepted
#[test]
fn custom_mods_clean_values_accepted() {
    assert!(
        validate_custom_mod(&good()).is_empty(),
        "a complete form has no problems"
    );
}

// CustomMods.Validate.BlankNameRejected
#[test]
fn custom_mods_blank_name_rejected() {
    let mut empty = good();
    empty.name = String::new();
    assert!(
        find(&validate_custom_mod(&empty), "Name").is_some(),
        "an empty name is refused"
    );

    let mut spaces = good();
    spaces.name = "   ".into();
    assert!(
        find(&validate_custom_mod(&spaces), "Name").is_some(),
        "a white-space name is refused"
    );
}

// CustomMods.Validate.DotOnlyNamesRejected
#[test]
fn custom_mods_dot_only_names_rejected() {
    for name in [".", "..", " .. ", "..."] {
        let mut values = good();
        values.name = name.into();
        assert!(
            find(&validate_custom_mod(&values), "Name").is_some(),
            "the name '{}' is refused",
            name
        );
    }
}

// CustomMods.Validate.PlainNamesAccepted
#[test]
fn custom_mods_plain_names_accepted() {
    for name in ["Canned Mod", "Mod v1.2", "...ok"] {
        let mut values = good();
        values.name = name.into();
        assert!(
            find(&validate_custom_mod(&values), "Name").is_none(),
            "the name '{}' is accepted",
            name
        );
    }
}

// CustomMods.Validate.RequiredMessagesMatchOld
#[test]
fn custom_mods_required_messages_match_old() {
    let mut no_category = good();
    no_category.category = String::new();
    assert_eq!(
        find(&validate_custom_mod(&no_category), "Category")
            .expect("category message")
            .message,
        "You must choose a category/game.",
        "category message"
    );

    let mut no_mod_type = good();
    no_mod_type.mod_type = String::new();
    assert_eq!(
        find(&validate_custom_mod(&no_mod_type), "ModType")
            .expect("mod type message")
            .message,
        "You must choose a mod type.",
        "mod type message"
    );

    let mut no_version = good();
    no_version.version = " ".into();
    assert_eq!(
        find(&validate_custom_mod(&no_version), "Version")
            .expect("version message")
            .message,
        "You must enter a version. Enter '1.0' if it doesn't have one.",
        "version message"
    );

    let mut no_files = good();
    no_files.files.clear();
    assert_eq!(
        find(&validate_custom_mod(&no_files), "Files")
            .expect("files message")
            .message,
        "You must have at least one file.",
        "files message"
    );

    let mut everything = good();
    everything.category = String::new();
    everything.mod_type = String::new();
    everything.version = String::new();
    everything.files.clear();
    assert_eq!(
        validate_custom_mod(&everything).len(),
        4,
        "all four missing fields are reported"
    );
}

// CustomMods.Validate.FileRowNeedsBothPaths
#[test]
fn custom_mods_file_row_needs_both_paths() {
    let mut no_install = good();
    no_install.files[0].install_path = String::new();
    assert!(
        find(&validate_custom_mod(&no_install), "Files").is_some(),
        "a file row without an install path is refused"
    );

    let mut no_local = good();
    no_local.files[0].local_path = " ".into();
    assert!(
        find(&validate_custom_mod(&no_local), "Files").is_some(),
        "a file row without a local path is refused"
    );
}

// ---- CustomMods.CopyTo ----

// CustomMods.CopyTo.KeepsNameVersionTypeCategory
#[test]
fn custom_mods_copy_to_keeps_name_version_type_category() {
    let mut values = good();
    values.platform = Platform::Xbox360;
    values.category_type = CategoryType::Homebrew;
    values.name = "  Canned Mod  ".into();

    let mut target = CustomItemData {
        id: 4242,
        ..CustomItemData::default()
    };
    copy_to_custom_mod(&values, &mut target, "No Input");

    assert_eq!(target.name, "Canned Mod", "name is trimmed and kept");
    assert_eq!(target.version, "1.0", "version is kept");
    assert_eq!(target.mod_type, "EBOOT", "mod type is kept");
    assert_eq!(target.category, "Canned Game", "category is kept");
    assert_eq!(target.platform, Platform::Xbox360, "platform is kept");
    assert_eq!(
        target.category_type,
        CategoryType::Homebrew,
        "category type is kept"
    );
    assert_eq!(
        target.description, "A canned description.",
        "description text is kept"
    );
    assert_eq!(target.id, 4242, "id is not changed by the copy");
}

// CustomMods.CopyTo.KeepsEveryFileRow
#[test]
fn custom_mods_copy_to_keeps_every_file_row() {
    let mut values = good();
    values.files.push(CustomModFileRow {
        local_path: "canned/CFG.TXT".into(),
        install_path: "/dev_hdd0/game/CANNED0001/USRDIR/CFG.TXT".into(),
    });

    let mut target = CustomItemData::default();
    copy_to_custom_mod(&values, &mut target, "No Input");

    assert_eq!(target.files.len(), 2, "both rows are kept");
    assert_eq!(
        target.files[0].name, "canned/EBOOT.BIN",
        "first row local path"
    );
    assert_eq!(
        target.files[1].value, "/dev_hdd0/game/CANNED0001/USRDIR/CFG.TXT",
        "second row install path"
    );
}

// CustomMods.CopyTo.BlankDescriptionUsesPlaceholder
#[test]
fn custom_mods_copy_to_blank_description_uses_placeholder() {
    let mut values = good();
    values.description = "   ".into();

    let mut target = CustomItemData::default();
    copy_to_custom_mod(&values, &mut target, "No Input");

    assert_eq!(
        target.description, "No Input",
        "a blank description stores the placeholder"
    );
}

// ---- CustomMods.PlatformIndex ----

// CustomMods.PlatformIndex.MatchesListOrder
#[test]
fn custom_mods_platform_index_matches_list_order() {
    assert_eq!(
        custom_mod_platform_for_index(0),
        Some(Platform::Ps3),
        "index 0 is PlayStation 3"
    );
    assert_eq!(
        custom_mod_platform_for_index(1),
        Some(Platform::Ps4),
        "index 1 is PlayStation 4"
    );
    assert_eq!(
        custom_mod_platform_for_index(2),
        Some(Platform::Xbox360),
        "index 2 is Xbox 360"
    );
    assert_eq!(
        custom_mod_platform_for_index(3),
        None,
        "index 3 has no platform"
    );
}
