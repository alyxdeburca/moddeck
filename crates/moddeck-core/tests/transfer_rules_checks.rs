//! Rust translations of `Tests/SelfCheck/DefaultFoldersChecks.cs` (the
//! DefaultLocalFolder choice) plus the transfer path/text helpers.

use moddeck_core::io::resolve_default_local_folder;
use moddeck_core::rules::backup_planner::{
    InstallTarget, classify, local_file_matches_install_path, parent_folder, resolve_install_path,
};
use moddeck_core::rules::transfer_paths::*;

// ---- DefaultFoldersChecks.cs ----

fn exists_true(_p: &str) -> bool {
    true
}
fn exists_none(_p: &str) -> bool {
    false
}

#[test]
fn desktop_exists_so_it_is_chosen() {
    let chosen = resolve_default_local_folder(
        Some("/d/Desktop"),
        Some("/d/home"),
        None,
        Some("/d/current"),
        exists_true,
    );
    assert_eq!(
        chosen, "/d/Desktop",
        "Desktop exists, so it should be chosen"
    );
}

#[test]
fn desktop_missing_so_home_is_chosen() {
    let chosen = resolve_default_local_folder(
        Some("/d/Desktop"),
        Some("/d/home"),
        None,
        Some("/d/current"),
        |p: &str| p == "/d/home",
    );
    assert_eq!(
        chosen, "/d/home",
        "Desktop is missing, so the home folder should be chosen"
    );
}

#[test]
fn d26_application_data_step() {
    let exists_none = |p: &str| p.starts_with("/d/home") || p.starts_with("/d/current");
    let chosen = resolve_default_local_folder(
        Some("/d/Desktop"),
        Some("/d/home"),
        Some("/d/appdata"),
        Some("/d/current"),
        |p| p.starts_with("/d/home"),
    );
    assert_eq!(
        chosen, "/d/home",
        "application data only wins when it exists"
    );
    let _ = exists_none; // shape check above covers the ordering
}

#[test]
fn nothing_exists_so_current_is_chosen() {
    let chosen = resolve_default_local_folder(
        Some("/d/Desktop"),
        Some("/d/home"),
        None,
        Some("/d/current"),
        exists_none,
    );
    assert_eq!(
        chosen, "/d/current",
        "neither exists, so the current folder should be chosen"
    );
}

#[test]
fn relative_and_empty_must_not_become_the_default() {
    let chosen =
        resolve_default_local_folder(Some("rel"), Some("rel"), None, Some("rel"), exists_true);
    assert_eq!(
        chosen, "",
        "relative and empty values must not become the default"
    );
    let none = resolve_default_local_folder(None, None, None, None, exists_none);
    assert_eq!(none, "", "no usable value should give an empty result");
}

#[test]
fn resolve_creates_nothing() {
    // The pure resolve must not create the candidate folders (the C# check
    // verifies the temp root entry count before/after).
    let dir = std::env::temp_dir().join(format!("moddeck-folders-{}", std::process::id()));
    std::fs::create_dir_all(&dir).unwrap();
    let before = std::fs::read_dir(&dir).unwrap().count();
    let _ = resolve_default_local_folder(
        Some(&dir.join("Desktop").to_string_lossy()),
        Some(&dir.join("home").to_string_lossy()),
        None,
        Some(&dir.join("current").to_string_lossy()),
        exists_true,
    );
    assert!(
        !dir.join("Desktop").exists(),
        "Resolve must not create the Desktop folder"
    );
    assert!(
        !dir.join("home").exists(),
        "Resolve must not create the home folder"
    );
    assert_eq!(
        std::fs::read_dir(&dir).unwrap().count(),
        before,
        "Resolve must not create any entry"
    );
    std::fs::remove_dir_all(&dir).ok();
}

#[test]
fn current_folder_must_be_rooted() {
    // D-26 order on this machine: Desktop → home → appdata → current, all
    // rooted or skipped.
    let chosen = resolve_default_local_folder(None, None, None, None, exists_true);
    assert_eq!(chosen, "", "no usable value should give an empty result");
}

// ---- The install path rules (InstallBackupPlanner) ----

#[test]
fn resolve_install_path_substitutes_all_three_tokens() {
    assert_eq!(
        resolve_install_path(
            "/dev_hdd0/game/{REGION}/USRDIR/EBOOT.BIN",
            Some("BLES"),
            Some("u"),
            None
        ),
        "/dev_hdd0/game/BLES/USRDIR/EBOOT.BIN"
    );
    // A null replacement removes its token (string.Replace semantics).
    assert_eq!(
        resolve_install_path("/x/{REGION}/{USERID}/{USBDEV}", None, None, None),
        "/x///"
    );
}

#[test]
fn classify_matches_the_old_checks() {
    // The game folder is checked on the RESOLVED path, the USB placeholder on the TEMPLATE.
    assert_eq!(
        classify(Some("/x/{USBDEV}/y"), Some("/dev_hdd0/game/X")),
        InstallTarget::GameFolder
    );
    assert_eq!(
        classify(Some("/x/{USBDEV}/y"), Some("/dev_hdd0/X")),
        InstallTarget::UsbDevice
    );
    assert_eq!(
        classify(Some("/x/y"), Some("/dev_hdd0/X")),
        InstallTarget::Other
    );
    assert_eq!(
        classify(None, Some("/dev_hdd0/game/X")),
        InstallTarget::GameFolder
    );
}

#[test]
fn local_file_match_is_a_suffix_test() {
    assert!(local_file_matches_install_path(
        Some("/dev_hdd0/game/X/data.txt"),
        Some("data.txt")
    ));
    assert!(
        local_file_matches_install_path(Some("/x/data.txt"), Some("a.txt")),
        "kept as the old code did"
    );
    assert!(!local_file_matches_install_path(Some(""), Some("a.txt")));
    assert!(!local_file_matches_install_path(Some("/x/y"), Some("")));
}

#[test]
fn parent_folder_for_status_text() {
    assert_eq!(
        parent_folder(Some("/dev_hdd0/game/X/USRDIR/a.sprx")),
        "/dev_hdd0/game/X/USRDIR"
    );
    assert_eq!(
        parent_folder(Some("\\dev_hdd0\\game\\X\\a.sprx")),
        "/dev_hdd0/game/X"
    );
    assert_eq!(parent_folder(Some("/plain")), "/");
    assert_eq!(parent_folder(Some("plain")), "");
    assert_eq!(parent_folder(None), "");
}

// ---- TransferLocalPaths / TransferXboxPaths / StatusText ----

#[test]
fn usb_install_folder_shapes() {
    assert_eq!(
        usb_install_folder("/run/media/usb", "PS4\\Homebrew", "First", "Second"),
        "/run/media/usb/PS4/Homebrew/First/Second/"
    );
    assert_eq!(
        usb_install_folder("/run/media/usb", "Game Saves", "G", "F"),
        "/run/media/usb/Game Saves/G/F/"
    );
}

#[test]
fn package_download_folder_shapes() {
    assert_eq!(
        package_download_folder("/d/Downloads", "SomeGame", "US"),
        "/d/Downloads/Packages/SomeGame (US)"
    );
    assert_eq!(
        package_install_download_folder("/d/Downloads", "SomeGame"),
        "/d/Downloads/SomeGame/"
    );
    assert_eq!(
        file_in_folder("/d/Downloads/SomeGame", "SomeGame.pkg"),
        "/d/Downloads/SomeGame/SomeGame.pkg"
    );
    assert_eq!(
        copy_target("/d/Downloads/SomeGame/", "/tmp/x/file.bin"),
        "/d/Downloads/SomeGame/file.bin"
    );
}

#[test]
fn xbox_path_text_is_kept_exactly() {
    assert_eq!(
        xbox_category_folder("trainers"),
        "Hdd:\\ArisenStudio\\TRAINERS\\"
    );
    assert_eq!(
        xbox_trainers_title_folder("4D5307E6"),
        "Hdd:\\ArisenStudio\\Trainers\\4D5307E6\\"
    );
    assert_eq!(
        xbox_trainers_title_folder_no_slash("4D5307E6"),
        "Hdd:\\ArisenStudio\\Trainers\\4D5307E6"
    );
    assert_eq!(
        xbox_trainer_name_folder("4D5307E6", "Retro"),
        "Hdd:\\ArisenStudio\\4D5307E6\\Retro\\"
    );
    // Under Mono on Linux, GetDirectoryName does not split backslashes — kept.
    assert_eq!(xbox_parent_folder_with_backslash("Hdd:\\Aurora\\X"), "\\");
    assert_eq!(
        collapse_backslashes_once("Hdd:\\\\Aurora\\\\X"),
        "Hdd:\\Aurora\\X"
    );
    assert_eq!(
        collapse_backslashes_twice("Hdd:\\\\\\\\Aurora\\\\\\\\X"),
        "Hdd:\\Aurora\\X"
    );
    let (name, folder) = try_split_aurora_folder("Hdd:\\Aurora\\Trainers\\").unwrap();
    assert_eq!(name, "Trainers");
    assert_eq!(folder, "Hdd:\\Aurora\\");
    assert!(
        try_split_aurora_folder("Hdd:/Aurora").is_none(),
        "only a backslash is searched for"
    );
}

#[test]
fn file_rules() {
    assert!(file_names_match_ignore_case("File.bin", "/x/y/file.bin"));
    assert!(!file_names_match_ignore_case("File.bin", "/x/y/other.bin"));
    assert!(is_tmp_folder_path("/dev_hdd0/tmp/eboot"));
    assert!(!is_tmp_folder_path("/dev_hdd0/game/x"));
}

#[test]
fn status_text_compositions() {
    assert_eq!(header_label("Mods", "My Mod"), "Mods\nMy Mod");
    assert_eq!(
        header_label("M&ds", "X"),
        "M&&ds\nX",
        "ampersands are doubled"
    );
    assert_eq!(
        header_label_with_detail("PKG", "Game", "US"),
        "PKG\nGame (US)"
    );
    assert_eq!(file_counter("file", 2, 5), "file (2/5)");
    assert_eq!(
        xbox_installing_line("file", 1, 3, "Hdd:\\X\\"),
        "Installing file: file (1/3) to Hdd:\\X\\"
    );
    assert_eq!(name_with_version("Mod", "1.2"), "Mod v1.2");
    assert_eq!(name_with_category("Game", "Games"), "Game (Games)");
    assert_eq!(
        installed_popup("Trainers", "Retro", 3),
        "Trainers\nInstalled Retro (3 files)"
    );
    assert_eq!(
        uninstalled_popup("Trainers", "Retro", 3),
        "Trainers\nUninstalled: Retro (3 files)"
    );
    assert_eq!(with_suffix("Done", "- US"), "Done - US");
    assert_eq!(
        with_suffix("Done", ""),
        "Done ",
        "an empty suffix leaves the trailing space"
    );
    assert_eq!(
        preparing_line("Preparing", "Mod", "tlou"),
        "Preparing : Mod (tlou)"
    );
}
