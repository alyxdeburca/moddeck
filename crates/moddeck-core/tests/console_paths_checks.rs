//! Rust translations of `SafeCacheChecks.cs` and `ConsolePathGuardChecks.cs`
//! (+ the upload guard).

use moddeck_core::console_paths::*;
use moddeck_core::simple_cache::{CacheMetadata, SimpleCache};

// ---- SafeCacheChecks.cs ----

fn new_folder(label: &str) -> String {
    let dir =
        std::env::temp_dir().join(format!("moddeck-selfcheck-{}-{label}", std::process::id()));
    std::fs::remove_dir_all(&dir).ok();
    dir.to_string_lossy().to_string()
}

#[test]
fn cache_missing_file() {
    let folder = new_folder("missing");
    let cache: SimpleCache<String> = SimpleCache::open(&folder, "missing.json").unwrap();
    assert_eq!(
        cache.get_all_keys().len(),
        0,
        "a missing file gives an empty cache"
    );
    assert!(
        !std::path::Path::new(&format!("{folder}/missing.json")).exists(),
        "opening does not create the file"
    );
}

fn assert_bad_file_is_renamed_aside(content: &str, label: &str) {
    let folder = new_folder(label);
    std::fs::create_dir_all(&folder).unwrap();
    let path = format!("{folder}/bad.json");
    std::fs::write(&path, content).unwrap();

    let mut cache: SimpleCache<String> = SimpleCache::open(&folder, "bad.json").unwrap();
    assert_eq!(
        cache.get_all_keys().len(),
        0,
        "{label} file gives an empty cache"
    );
    assert!(
        !std::path::Path::new(&path).exists(),
        "{label} file is no longer at the cache path"
    );

    let moved: Vec<_> = std::fs::read_dir(&folder)
        .unwrap()
        .filter_map(|e| e.ok().map(|e| e.path().to_string_lossy().to_string()))
        .filter(|p| p.contains("bad.json.corrupt-"))
        .collect();
    assert_eq!(
        moved.len(),
        1,
        "{label} file is kept under a .corrupt-<timestamp> name"
    );
    assert_eq!(
        std::fs::read_to_string(&moved[0]).unwrap(),
        content,
        "{label} file content is preserved"
    );

    // The cache must still work after falling back.
    cache
        .add(
            "k",
            "fresh".to_string(),
            Some(CacheMetadata {
                etag: Some("e1".into()),
                last_modified: None,
            }),
        )
        .unwrap();
    assert!(
        std::path::Path::new(&path).exists(),
        "a save after fallback writes the cache file"
    );

    std::fs::remove_dir_all(&folder).ok();
}

#[test]
fn cache_corrupt_file() {
    assert_bad_file_is_renamed_aside("{ this is not json", "corrupt");
}

#[test]
fn cache_truncated_file() {
    assert_bad_file_is_renamed_aside("{\"Cache\":{\"k\":{\"Data\":\"va", "truncated");
}

#[test]
fn cache_round_trip() {
    let folder = new_folder("round");
    let when = "2026-11-01T12:30:00+00:00";
    let mut writer: SimpleCache<String> = SimpleCache::open(&folder, "round.json").unwrap();
    writer
        .add(
            "alpha",
            "value-1".to_string(),
            Some(CacheMetadata {
                etag: Some("etag-1".into()),
                last_modified: Some(when.into()),
            }),
        )
        .unwrap();

    let reader: SimpleCache<String> = SimpleCache::open(&folder, "round.json").unwrap();
    assert!(
        reader.get_all_keys().contains(&"alpha".to_string()),
        "the saved key is read back"
    );

    let (value, metadata) = reader
        .try_get_value("alpha")
        .expect("TryGetValue finds the saved key");
    assert_eq!(value, "value-1", "saved data round trips");
    assert_eq!(
        metadata.unwrap().etag.as_deref(),
        Some("etag-1"),
        "saved ETag round trips"
    );

    assert!(
        reader.try_get_value("absent").is_none(),
        "an absent key is not found"
    );

    std::fs::remove_dir_all(&folder).ok();
}

#[test]
fn cache_atomic_save() {
    let folder = new_folder("atomic");
    let mut cache: SimpleCache<String> = SimpleCache::open(&folder, "atomic.json").unwrap();
    cache.add("one", "1".to_string(), None).unwrap();
    cache
        .add(
            "two",
            "2".to_string(),
            Some(CacheMetadata {
                etag: Some("e2".into()),
                last_modified: None,
            }),
        )
        .unwrap();

    assert!(
        !std::path::Path::new(&format!("{folder}/atomic.json.tmp")).exists(),
        "no temporary file is left after a save"
    );
    assert_eq!(
        std::fs::read_dir(&folder)
            .unwrap()
            .filter(|e| e
                .as_ref()
                .map(|e| {
                    let n = e.file_name().to_string_lossy().to_string();
                    n.contains(".corrupt-")
                })
                .unwrap_or(false))
            .count(),
        0,
        "a clean save creates no corrupt copy"
    );

    let reopened: SimpleCache<String> = SimpleCache::open(&folder, "atomic.json").unwrap();
    assert_eq!(
        reopened.get_all_keys().len(),
        2,
        "both saved entries are in the file after two saves"
    );

    std::fs::remove_dir_all(&folder).ok();
}

// ---- ConsolePathGuardChecks.cs ----

#[test]
fn guard_accepts_real_paths() {
    assert!(
        is_safe_console_file_path(Some("/dev_hdd0/packages/Game.pkg")),
        "package file"
    );
    assert!(
        is_safe_console_file_path(Some("/dev_hdd0/exdata/EP0001-EP0001_00-AAAA.rap")),
        "rap file"
    );
    assert!(
        is_safe_console_file_path(Some("/dev_hdd0/game/BLUS30001/USRDIR/EBOOT.BIN")),
        "game file"
    );
    assert!(
        is_safe_console_file_path(Some("/dev_usb001/PS3ISO/Game (USA).iso")),
        "usb file with spaces"
    );
    assert!(
        is_safe_console_file_path(Some("/dev_usb000/PS3ISO/x.dat")),
        "usb file at depth three"
    );
    assert!(
        is_safe_console_folder(Some("/dev_hdd0/game/BLUS30001")),
        "one game folder"
    );
    assert!(
        is_safe_console_folder(Some("/dev_hdd0/tmp/abc")),
        "tmp folder"
    );
    assert!(
        is_safe_console_folder(Some("/dev_usb001/PS3ISO/Game")),
        "usb folder"
    );
}

#[test]
fn guard_refuses_traversal_and_shape() {
    assert!(
        !is_safe_console_file_path(Some("/dev_hdd0/packages/../game/x.pkg")),
        "'..' in a file path"
    );
    assert!(
        !is_safe_console_file_path(Some("/dev_hdd0/game/../../x.bin")),
        "'..' that climbs out"
    );
    assert!(
        !is_safe_console_folder(Some("/dev_hdd0/game/..")),
        "'..' as the last segment"
    );
    assert!(
        !is_safe_console_folder(Some("/dev_hdd0/./game/X")),
        "'.' segment"
    );
    assert!(
        is_safe_console_file_path(Some("/dev_hdd0/packages/a..b.pkg")),
        "'..' inside a name is an ordinary name"
    );
    assert!(
        !is_safe_console_file_path(Some("//dev_hdd0/packages/x.pkg")),
        "double leading slash"
    );
    assert!(
        !is_safe_console_file_path(Some("/dev_hdd0//packages/x.pkg")),
        "empty middle segment"
    );
    assert!(
        !is_safe_console_file_path(Some("/dev_hdd0/packages/")),
        "file path ending in a slash"
    );
    assert!(!is_safe_console_file_path(Some("/")), "a lone slash");
    assert!(
        !is_safe_console_folder(Some("/dev_hdd0/game/BLUS30001//")),
        "two trailing slashes"
    );
    assert!(
        !is_safe_console_file_path(Some("/dev_hdd0\\packages\\x.pkg")),
        "backslash separators"
    );
    assert!(
        !is_safe_console_file_path(Some("/dev_hdd0/packages/a\\..\\..\\x.pkg")),
        "backslash climb"
    );
    assert!(
        !is_safe_console_file_path(Some("/dev_hdd0/packages/a\u{1}.pkg")),
        "control character"
    );
    assert!(
        !is_safe_console_file_path(Some("/dev_hdd0/packages/a\nb.pkg")),
        "line feed"
    );
    assert!(
        !is_safe_console_file_path(Some("/dev_hdd0/game/{REGION}/x.bin")),
        "unfilled region placeholder"
    );
    assert!(
        !is_safe_console_file_path(Some("/{USBDEV}/x/y.dat")),
        "unfilled USB placeholder"
    );
}

#[test]
fn guard_refuses_empty_relative_shallow() {
    assert!(!is_safe_console_file_path(None), "null");
    assert!(!is_safe_console_file_path(Some("")), "empty");
    assert!(!is_safe_console_file_path(Some("   ")), "spaces");
    assert!(
        !is_safe_console_file_path(Some("dev_hdd0/packages/x.pkg")),
        "no leading slash"
    );
    assert!(
        !is_safe_console_folder(Some("game/BLUS30001")),
        "relative folder"
    );
    assert!(!is_safe_console_folder(Some("/dev_hdd0")), "the drive root");
    assert!(
        !is_safe_console_folder(Some("/dev_hdd0/game")),
        "the game folder itself"
    );
    assert!(
        !is_safe_console_folder(Some("/dev_hdd0/home")),
        "the home folder itself"
    );
    assert!(
        !is_safe_console_folder(Some("/dev_usb000/PS3ISO")),
        "a USB library folder"
    );
    assert!(
        !is_safe_console_file_path(Some("/dev_hdd0/a.pkg")),
        "a file directly under the drive root"
    );
}

#[test]
fn guard_roots_are_exact_and_case_sensitive() {
    assert!(
        !is_safe_console_folder(Some("/dev_hdd1/game/BLUS30001")),
        "dev_hdd1 is not a listed root"
    );
    assert!(
        !is_safe_console_folder(Some("/dev_usb004/PS3ISO/Game")),
        "dev_usb004 is not a listed root"
    );
    assert!(
        !is_safe_console_folder(Some("/dev_hdd0x/game/BLUS30001")),
        "a root that only starts with dev_hdd0"
    );
    assert!(
        !is_safe_console_folder(Some("/Dev_Hdd0/game/BLUS30001")),
        "root names are case-sensitive"
    );
}

#[test]
fn guard_upload_targets() {
    assert!(is_safe_console_upload_target(
        Some("/dev_hdd0/packages/Game.pkg"),
        Some("/dev_hdd0/packages/Game.pkg")
    ));
    assert_eq!(
        upload_problem_with(Some("/x/{REGION}/y"), Some("/dev_hdd0/packages/Game.pkg")).as_deref(),
        Some("the install path template has a placeholder that is not filled in")
    );
    assert_eq!(
        upload_problem_with(Some("/x/../y"), Some("/dev_hdd0/packages/Game.pkg")).as_deref(),
        Some("the install path template has a '..' segment")
    );
    assert_eq!(
        upload_problem_with(None, Some("/dev_hdd0/x")).as_deref(),
        Some("the install path template is missing")
    );
    assert_eq!(
        upload_problem_with(Some("/dev_hdd0/packages/x.pkg"), Some("relative/x")).as_deref(),
        Some("the path is not absolute")
    );
}

// ---- ConsolePaths helpers ----

#[test]
fn console_paths_helpers() {
    assert_eq!(
        local_user_name_file("0001"),
        "/dev_hdd0/home/0001/localusername"
    );
    assert_eq!(get_directory("/dev_hdd0/tmp/a.txt"), "/dev_hdd0/tmp/");
    assert_eq!(get_directory("/x/y/"), "/x/y/");
    assert_eq!(get_directory("plain"), "/");
    assert_eq!(library(None, GAMES_ISO), "/dev_hdd0/PS3ISO/");
    assert_eq!(
        library(Some("dev_usb001"), GAMES_ISO),
        "/dev_usb001/PS3ISO/"
    );
    assert_eq!(device_roots(false).len(), 1);
    assert_eq!(device_roots(true).len(), 5, "internal + four USB ports");
    assert_eq!(
        find_usb_port(Some(&["dev_flash".to_string(), "dev_usb002".to_string()])).as_deref(),
        Some("dev_usb002")
    );
    assert!(find_usb_port(Some(&["dev_flash".to_string()])).is_none());
    assert!(find_usb_port(None).is_none());
}
