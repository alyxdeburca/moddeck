//! Settings parity tests against the real `SettingsData.json` shape
//! (a redacted copy of the live file from the C# v0.1.1 install).

use anyhow::Result;
use moddeck_core::enums::{Platform, PlatformType, SettingsCategoryType};
use moddeck_core::io::UserFolders;
use moddeck_core::settings::*;
use serde_json::Value;

const FIXTURE: &str = concat!(
    env!("CARGO_MANIFEST_DIR"),
    "/../../tests/fixtures/settings/SettingsData.json"
);

fn fixture() -> String {
    std::fs::read_to_string(FIXTURE).expect("settings fixture present")
}

/// The real file parses, and every legacy value survives exactly.
#[test]
fn real_settings_file_parses_like_the_c_dto() -> Result<()> {
    let settings: SettingsData = serde_json::from_str(&fixture())?;

    // The one profile on the-thinker: Xbox 360 default profile.
    assert_eq!(settings.console_profiles.len(), 1);
    let profile = &settings.console_profiles[0];
    assert_eq!(profile.id, Some(668558));
    assert_eq!(profile.name.as_deref(), Some("Default Profile"));
    assert_eq!(profile.platform, Platform::Xbox360);
    assert_eq!(profile.platform_type, PlatformType::Xbox360FatWhite);
    assert_eq!(profile.port, 21);
    assert!(profile.use_default_login);
    assert!(profile.is_default);

    // First-run / language / path values straight from the C# era.
    assert!(!settings.first_time_use);
    assert_eq!(settings.language, "English");
    assert_eq!(settings.console_path_ps3, "/dev_hdd0/");
    assert_eq!(settings.console_path_xbox, "HDD:\\");
    assert_eq!(settings.launch_ini_file_path, "Hdd:\\launch.ini");
    assert_eq!(
        settings.package_install_path_ps4,
        "/data/pkg/{TitleId}/{Name}-{Version}.pkg"
    );
    assert!(settings.always_backup_game_files);
    assert!(settings.remember_game_regions);

    // Runtime path defaults as the C# app wrote them.
    assert!(settings.path_app_data.ends_with("ModDeck/"));
    assert!(settings.path_downloads.ends_with("Downloads/"));

    // `LocalPathPS3` was the user's Desktop folder (DefaultLocalFolder).
    assert!(settings.local_path_ps3.contains("/home/"));
    Ok(())
}

/// Parse → serialize → parse round-trips through a semantic-equality check
/// (this is the "no half-states on disk" contract with the C# releases).
#[test]
fn settings_round_trip_is_stable() -> Result<()> {
    let settings: SettingsData = serde_json::from_str(&fixture())?;
    let re: Value = serde_json::from_str(&serde_json::to_string(&settings)?)?;
    let original: Value = serde_json::from_str(&fixture())?;
    assert_eq!(
        original, re,
        "serialized settings must be semantically identical"
    );
    Ok(())
}

/// Unknown properties are ignored (Newtonsoft behavior) and missing ones get
/// the C# defaults.
#[test]
fn unknown_keys_are_ignored_and_missing_keys_default() -> Result<()> {
    let json = r#"{
        "SomeFutureProperty": true,
        "FirstTimeUse": false,
        "Language": "Svenska",
        "WindowState": 2
    }"#;
    let settings: SettingsData = serde_json::from_str(json)?;
    assert!(!settings.first_time_use);
    assert_eq!(settings.language, "Svenska");
    assert_eq!(settings.window_state, 2);
    // Everything untouched keeps the C# initializers.
    assert!(settings.remember_game_regions);
    assert!(settings.always_backup_game_files);
    assert_eq!(settings.console_path_ps3, "/dev_hdd0/");
    assert_eq!(
        settings.boot_plugins_file_path,
        "/dev_hdd0/boot_plugins.txt"
    );
    Ok(())
}

/// Unreadable settings are quarantined as `<path>.corrupt-<utc>` and defaults
/// are returned (AppBootstrapper D-167).
#[test]
fn corrupt_settings_are_quarantined_then_defaults_load() -> Result<()> {
    let dir = std::env::temp_dir().join(format!("moddeck-test-{}", std::process::id()));
    std::fs::create_dir_all(&dir)?;
    let path = dir.join("SettingsData.json");
    std::fs::write(&path, "{ this is not json")?;

    let (settings, outcome) = load_settings(&path);
    assert!(matches!(outcome, LoadOutcome::CorruptCopy(_)));
    assert!(settings.first_time_use, "defaults returned");

    match outcome {
        LoadOutcome::CorruptCopy(copy) => {
            assert!(!copy.is_empty(), "quarantine copy succeeded");
            let name = std::path::Path::new(&copy)
                .file_name()
                .unwrap()
                .to_string_lossy();
            assert!(name.starts_with("SettingsData.json.corrupt-"));
            // Copy names look like: corrupt-20261212-224815 (UTC).
            let stamp = &name["SettingsData.json.corrupt-".len()..];
            assert_eq!(stamp.len(), 15, "yyyyMMdd-HHmmss");
            assert!(stamp[..8].chars().all(|c| c.is_ascii_digit()));
            assert!(std::path::Path::new(&copy).exists());
        }
        _ => unreachable!(),
    }

    std::fs::remove_dir_all(&dir).ok();
    Ok(())
}

/// Save → load round-trip through the atomic writer.
#[test]
fn save_then_load_round_trips() -> Result<()> {
    let dir = std::env::temp_dir().join(format!("moddeck-save-{}", std::process::id()));
    let path = dir.join("nested/SettingsData.json");
    let settings = SettingsData {
        language: "Español".to_string(),
        window_state: 2,
        console_profiles: vec![ConsoleProfile {
            platform: Platform::Xbox360,
            platform_type: PlatformType::Xbox360FatWhite,
            ..Default::default()
        }],
        favorite_mods: vec![FavoriteItem {
            category_type: SettingsCategoryType::Package,
            platform: Platform::Ps3,
            mod_id: 42,
            category_id: Some("pkg".into()),
        }],
        ..Default::default()
    };

    save_settings(&path, &settings)?;
    let (loaded, outcome) = load_settings(&path);
    assert!(matches!(outcome, LoadOutcome::Loaded));
    assert_eq!(loaded, settings, "byte-stable through the atomic writer");

    std::fs::remove_dir_all(&dir).ok();
    Ok(())
}

/// The corrupt-copy timestamp matches the C# D-167 format (UTC yyyyMMdd-HHmmss).
#[test]
fn corrupt_copy_suffix_format() {
    let stamp = corrupt_copy_suffix_utc();
    assert_eq!(stamp.len(), 15);
    assert_eq!(&stamp[8..9], "-");
    assert!(
        stamp
            .chars()
            .filter(|c| *c != '-')
            .all(|c| c.is_ascii_digit())
    );
}

/// The fixed folder layout under the data root (C# `UserFolders`).
#[test]
fn user_folders_layout() {
    let f = UserFolders::current();
    // Normalized: the runtime separator is `\` on Windows, `/` elsewhere.
    let layout = f.settings_data.replace('\\', "/");
    assert!(layout.ends_with("/ModDeck/SettingsData.json"));
    let logs = f.logs.replace('\\', "/");
    assert!(logs.ends_with("/ModDeck/Logs"));
}
