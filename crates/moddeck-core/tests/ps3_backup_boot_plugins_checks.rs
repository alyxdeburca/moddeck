//! Rust translation of `Tests/SelfCheck/Ps3BackupBootPluginsChecks.cs`, plus
//! the `BackupFilesData` record rules.

use moddeck_core::enums::Platform;
use moddeck_core::models::{BackupFile, BackupFilesData};
use moddeck_core::ps3_tools::*;

// ---- SizeTextMissingFile ----
#[test]
fn size_text_missing_file() {
    assert_eq!(
        backup_size_text(false, 4096, false, "Bytes"),
        "No File Exists",
        "missing file, unformatted"
    );
    assert_eq!(
        backup_size_text(false, 4096, true, "Bytes"),
        "No File Exists",
        "missing file, formatted"
    );
}

// ---- SizeTextUnformatted ----
#[test]
fn size_text_unformatted() {
    assert_eq!(
        backup_size_text(true, 0, false, "Bytes"),
        "0 Bytes",
        "zero bytes"
    );
    assert_eq!(
        backup_size_text(true, 1234, false, "Bytes"),
        "1234 Bytes",
        "1234 bytes, no scaling"
    );
    assert_eq!(
        backup_size_text(true, 1024, false, "Bytes"),
        "1024 Bytes",
        "unformatted never scales"
    );
}

// ---- SizeTextFormatted ----
#[test]
fn size_text_formatted() {
    assert_eq!(
        backup_size_text(true, 0, true, "Bytes"),
        "0 B",
        "zero, formatted"
    );
    assert_eq!(backup_size_text(true, 512, true, "Bytes"), "512 B", "512 B");
    assert_eq!(
        backup_size_text(true, 1024, true, "Bytes"),
        "1 KB",
        "exactly 1 KB"
    );
    assert_eq!(
        backup_size_text(true, 3 * 1024 * 1024, true, "Bytes"),
        "3 MB",
        "3 MB"
    );
    assert_eq!(
        backup_size_text(true, 5i64 << 60, true, "Bytes"),
        "5 EB",
        "5 EB, top unit"
    );
    assert_eq!(
        backup_size_text(true, 1536, true, "Bytes"),
        "1.5 KB",
        "1.5 KB"
    );
}

// ---- BackupRestoreTexts ----
#[test]
fn backup_restore_texts() {
    assert_eq!(
        missing_local_file_warning("game.sprx", "Game Title", "/tmp/game.sprx"),
        "Local file: game.sprx for game: Game Title can't be found at path: /tmp/game.sprx.\n\n\
         If you have moved this file then edit the backup and choose the locate the file, \
         otherwise re-install your game update and backup the orginal game file again.",
        "missing warning text, verbatim (typos kept)"
    );
    assert_eq!(
        backup_success_text("a.sprx", "/dev_hdd0/game/a.sprx"),
        "Successfully backed up file a.sprx from /dev_hdd0/game/a.sprx.",
        "backup success"
    );
    assert_eq!(
        backup_failed_text(),
        "There was a problem downloading the file. Make sure the file exists on your console.",
        "backup failure, no exception text"
    );
    assert_eq!(
        restore_success_text("a.sprx", "/dev_hdd0/game/a.sprx"),
        "Successfully restored file: a.sprx to path: /dev_hdd0/game/a.sprx",
        "restore success"
    );
    assert_eq!(
        restore_failed_text(),
        "There was an issue restoring this file. Make sure the file exists on your computer and try again.",
        "restore failure, no exception text"
    );
}

// ---- CreatedOnLocalTime (TZ-independent consistency) ----
#[test]
fn created_on_text_is_a_local_civil_datetime() {
    // 2025-12-04 12:40:00 UTC.
    let utc = 1_764_852_000i64;
    let text = created_on_text(utc);
    // Shape only (the local zone differs per machine): M/d/yyyy h:mm:ss tt.
    assert!(regex_lite()(&text), "got: {text}");
}

fn regex_lite() -> fn(&str) -> bool {
    |text: &str| {
        // M/d/yyyy h:mm:ss tt
        let (date, time_ampm) = text.split_once(' ').unwrap_or_default();
        let mut date_parts = date.split('/');
        let (m, d, y) = (
            date_parts.next().unwrap_or_default(),
            date_parts.next().unwrap_or_default(),
            date_parts.next().unwrap_or_default(),
        );
        let ok_date =
            !m.is_empty() && !d.is_empty() && y.len() == 4 && y.chars().all(|c| c.is_ascii_digit());
        ok_date
            && (time_ampm.ends_with(" AM") || time_ampm.ends_with(" PM"))
            && time_ampm.contains(':')
    }
}

// ---- BootParseLineEndings ----
#[test]
fn boot_parse_line_endings() {
    assert_eq!(
        boot_plugins_file::parse_lines("a\rb").len(),
        2,
        "lone CR ends a line"
    );
    assert_eq!(
        boot_plugins_file::parse_lines("a\n"),
        vec!["a"],
        "final newline adds no empty row"
    );
    assert_eq!(
        boot_plugins_file::parse_lines("\n"),
        vec![""],
        "a file of one newline has one empty row"
    );
    assert_eq!(
        boot_plugins_file::parse_lines("\n")[0],
        "",
        "that row is empty"
    );
}

// ---- BootParseCommentsAndBlanks ----
#[test]
fn boot_parse_comments_and_blanks() {
    let lines = boot_plugins_file::parse_lines("# off\n/dev_hdd0/plugins/a.sprx\n\n");
    assert_eq!(
        lines.len(),
        3,
        "comment, plugin and blank rows are all kept"
    );
    assert_eq!(lines[0], "# off", "comment line kept verbatim");
    assert_eq!(lines[2], "", "middle or last blank row kept");
}

// ---- BootSerializeEmptyAndCrlf ----
#[test]
fn boot_serialize_empty_and_crlf() {
    assert_eq!(
        boot_plugins_file::serialize(&[], Some("\n")),
        "",
        "empty list writes an empty file"
    );
    assert_eq!(
        boot_plugins_file::serialize(&[Some("a"), None, Some("b")], Some("\r\n")),
        "a\r\n\r\nb\r\n",
        "CRLF, null entry written as empty line"
    );
    assert_eq!(
        boot_plugins_file::serialize(&[Some("a"), None, Some("b")], None),
        "a\r\n\r\nb\r\n",
        "CRLF is the default on every platform"
    );
}

// ---- Boot contains/clean/paths (from BootPluginsFile docs) ----
#[test]
fn boot_contains_and_clean() {
    let parsed = boot_plugins_file::parse_lines("# off\n/dev_hdd0/plugins/A.sprx\n");
    let lines: Vec<Option<&str>> = parsed.iter().map(|s| Some(s.as_str())).collect();
    assert!(
        boot_plugins_file::contains_plugin(&lines, " /dev_hdd0/plugins/a.sprx "),
        "case + space ignored"
    );
    assert!(
        !boot_plugins_file::contains_plugin(&lines, "# off"),
        "comments never match"
    );
    assert!(
        !boot_plugins_file::contains_plugin(&lines, ""),
        "empty never matches"
    );

    let cleaned = boot_plugins_file::clean(&[Some("  /a.sprx  "), None, Some(" ; note")]);
    assert_eq!(
        cleaned,
        vec!["/a.sprx", "; note"],
        "blank rows dropped, whitespace trimmed; comment content is not blank"
    );

    assert!(boot_plugins_file::is_comment("# off"));
    assert!(boot_plugins_file::is_comment("; note"));
    assert!(!boot_plugins_file::is_comment("/a.sprx"));
}

#[test]
fn boot_paths_and_files() {
    assert_eq!(
        boot_plugins_file::working_folder("/app/ModDeck"),
        "/app/ModDeck/Boot Plugins"
    );
    assert_eq!(
        boot_plugins_file::working_file_path("/app/ModDeck"),
        "/app/ModDeck/Boot Plugins/boot_plugins.txt"
    );
    assert_eq!(
        boot_plugins_file::backup_folder("/backups"),
        "/backups/Boot Plugins"
    );
    assert_eq!(
        boot_plugins_file::backup_file_path("/backups"),
        "/backups/Boot Plugins/boot_plugins.txt"
    );

    let dir = std::env::temp_dir().join(format!("moddeck-boot-{}", std::process::id()));
    let path = dir.join("Boot Plugins/boot_plugins.txt");
    boot_plugins_file::write_file(
        path.to_str().unwrap(),
        &[Some("/a.sprx"), None, Some("/b.sprx")],
    )
    .unwrap();
    let read = boot_plugins_file::read_file(path.to_str().unwrap()).unwrap();
    assert_eq!(read, vec!["/a.sprx", "", "/b.sprx"]);
    // No BOM: the file starts with the raw text.
    let bytes = std::fs::read(&path).unwrap();
    assert_ne!(&bytes[..3], &[0xEF, 0xBB, 0xBF], "no byte order mark");
    // A missing file reads as empty.
    assert_eq!(
        boot_plugins_file::read_file(path.with_extension("missing").to_str().unwrap()).unwrap(),
        Vec::<String>::new()
    );
    std::fs::remove_dir_all(&dir).ok();
}

// ---- BackupFilesData record rules ----
#[test]
fn backup_files_data_lookup_and_update() {
    let mut data = BackupFilesData::default();
    let record = BackupFile {
        platform: Platform::Ps3,
        category_id: Some("tlou".into()),
        file_name: Some("EBOOT.BIN".into()),
        local_path: Some("/backups/tlou/EBOOT.BIN".into()),
        install_path: Some("/dev_hdd0/game/TL/USRDIR/EBOOT.BIN".into()),
        created_date: None,
    };
    data.update_backup_file(None, record.clone());
    data.update_backup_file(
        Some(0),
        BackupFile {
            file_name: Some("EBOOT2.BIN".into()),
            ..record.clone()
        },
    );
    assert_eq!(
        data.backup_files.len(),
        1,
        "index update replaces, does not append"
    );

    let found = data.get_game_file_backup(Platform::Ps3, "TLOU", "eboot", "usrdir");
    assert!(found.is_some(), "case-insensitive contains lookups");
    assert!(
        data.get_game_file_backup(Platform::Ps4, "TLOU", "eboot", "usrdir")
            .is_none()
    );
    assert!(
        data.get_game_file_backup(Platform::Ps3, "other", "eboot", "usrdir")
            .is_none()
    );
}

// Audit 055 medium: a BOM-prefixed boot_plugins.txt must not make the first
// plugin undetectable (U+FEFF is not white space for trim()).
#[test]
fn read_file_strips_a_leading_utf8_bom() {
    let dir = std::env::temp_dir().join(format!("moddeck-boot-bom-{}", std::process::id()));
    std::fs::create_dir_all(&dir).expect("the folder is created");
    let path = dir.join("boot_plugins.txt");
    std::fs::write(
        &path,
        b"\xEF\xBB\xBF/dev_hdd0/plugins/x.sprx\r\n/dev_hdd0/plugins/y.sprx",
    )
    .expect("the BOM file is written");

    let read = boot_plugins_file::read_file(path.to_str().unwrap()).unwrap();
    assert_eq!(
        read,
        vec!["/dev_hdd0/plugins/x.sprx", "/dev_hdd0/plugins/y.sprx"]
    );
    assert!(
        boot_plugins_file::contains_plugin(
            &[read[0].as_str().into(), Some(read[1].as_str())],
            "/dev_hdd0/plugins/x.sprx"
        ),
        "the first plugin is detected despite the BOM"
    );

    std::fs::remove_dir_all(&dir).ok();
}

// Audit R7: write_file is atomic — the bytes go through a synced temporary
// file and are renamed, so no temporary file is ever left behind.
#[test]
fn write_file_leaves_no_temporary_file_behind() {
    let dir = std::env::temp_dir().join(format!("moddeck-boot-atomic-{}", std::process::id()));
    std::fs::create_dir_all(&dir).expect("the folder is created");
    let path = dir.join("boot_plugins.txt");

    // An existing file is replaced in one piece.
    std::fs::write(&path, "old content\n").expect("the old file is written");
    boot_plugins_file::write_file(path.to_str().unwrap(), &[Some("/a.sprx")]).unwrap();
    assert_eq!(
        boot_plugins_file::read_file(path.to_str().unwrap()).unwrap(),
        vec!["/a.sprx"]
    );

    // No sibling temporary file survives a successful write.
    let leftovers: Vec<_> = std::fs::read_dir(&dir)
        .unwrap()
        .map(|e| e.unwrap().file_name().to_string_lossy().into_owned())
        .filter(|name| name.contains(".tmp-"))
        .collect();
    assert!(
        leftovers.is_empty(),
        "no temporary file is left behind, found: {leftovers:?}"
    );

    std::fs::remove_dir_all(&dir).ok();
}
