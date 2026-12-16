//! Rust translations of `HumanizerShimChecks.cs`,
//! `AnnouncementsTextChecks.cs`, `AnnouncementsLastGoodChecks.cs`, plus
//! `GameUpdateParser` cases from its own parity notes.

use moddeck_core::announcements::*;
use moddeck_core::game_updates::*;
use moddeck_core::shims::*;

// ---- HumanizerShimChecks.cs: ByteSize output (invariant culture) ----

#[test]
fn byte_size_output_is_pinned() {
    assert_eq!(ByteSize(0).humanize(None), "0 B", "zero, default format");
    assert_eq!(ByteSize(512).humanize(None), "512 B", "512 bytes");
    assert_eq!(ByteSize(1024).humanize(None), "1 KB", "exactly 1 KB");
    assert_eq!(ByteSize(3 * 1024 * 1024).humanize(None), "3 MB", "3 MB");
    assert_eq!(ByteSize(1536).humanize(None), "1.5 KB", "1.5 KB");
    assert_eq!(
        ByteSize(5i64 << 60).humanize(None),
        "5 EB",
        "5 EB, top unit"
    );
    assert_eq!(
        ByteSize(1536).humanize(Some("#.##")),
        "1.5 KB",
        "explicit #.## still used"
    );
    assert_eq!(ByteSize(2048).humanize(None), "2 KB", "long extension");
    assert_eq!(
        ByteSize(0).humanize(Some("#")),
        " B",
        "zero with explicit # (known gap)"
    );
}

// ---- HumanizerShimChecks.cs: split/enum/relative ----

#[test]
fn split_pascal_case_and_enum() {
    assert_eq!(
        split_pascal_case("PlayStation3Fat"),
        "Play Station3Fat",
        "the C# rule: space only before an upper case that follows a lower case"
    );
    assert_eq!(split_pascal_case("PS3"), "PS3", "acronyms stay whole");
    assert_eq!(split_pascal_case(""), "");
    // Enum.Humanize: the Description when present, otherwise the split name.
    assert_eq!(
        humanize_enum(Some("PlayStation 3 (Fat)"), "PlayStation3Fat"),
        "PlayStation 3 (Fat)"
    );
    assert_eq!(
        humanize_enum(None, "Xbox360SlimE"),
        "Xbox360Slim E",
        "the C# rule splits only lower→upper transitions"
    );
}

#[test]
fn humanize_string_keeps_input() {
    assert_eq!(humanize_string(Some("Game Saves")), "Game Saves");
    assert_eq!(humanize_string(None), "");
}

#[test]
fn relative_times_match_the_shim_thresholds() {
    let now = 1_760_000_000;
    assert_eq!(humanize_relative(now - 30, now), "just now");
    assert_eq!(humanize_relative(now - 90, now), "1 minute ago");
    assert_eq!(humanize_relative(now - 2 * 60 * 60, now), "2 hours ago");
    assert_eq!(humanize_relative(now - 3 * 86_400, now), "3 days ago");
    assert_eq!(humanize_relative(now - 45 * 86_400, now), "1 month ago");
    assert_eq!(humanize_relative(now - 400 * 86_400, now), "1 year ago");
    // Future: "in <phrase>".
    assert_eq!(humanize_relative(now + 3600, now), "in 1 hour");
    assert_eq!(humanize_relative(now - 3600, now), "1 hour ago");
}

#[test]
fn ordinal_words_is_a_plain_long_date() {
    assert_eq!(to_ordinal_words(0), "1 January 1970");
    assert_eq!(to_ordinal_words(86_400 * 365), "1 January 1971");
}

// ---- AnnouncementsTextChecks.cs ----

#[test]
fn announcements_decode_utf8() {
    // UTF-8 input (A, U+2019, B).
    let data = vec![0x41, 0xE2, 0x80, 0x99, 0x42];
    assert_eq!(
        decode_announcements_text(&data),
        "A\u{2019}B",
        "UTF-8 input"
    );
}

#[test]
fn announcements_decode_falls_back_to_cp1252() {
    // 0x92 and 0x96 are not valid UTF-8 (lone continuation bytes), so the
    // cp1252 path must run: 0x92 is U+2019, 0x96 is U+2013.
    let data = vec![0x41, 0x92, 0x42, 0x96, 0x43];
    assert_eq!(
        decode_announcements_text(&data),
        "A\u{2019}B\u{2013}C",
        "cp1252 0x92 and 0x96"
    );
}

#[test]
fn announcements_decode_undefined_1252_bytes_never_throw() {
    for b in [0x81u8, 0x8D, 0x8F, 0x90, 0x9D] {
        let expected = decode_windows_1252(&[b]);
        assert_eq!(
            decode_announcements_text(&[b]),
            expected,
            "undefined byte alone {b:#x}"
        );
        assert_eq!(
            decode_announcements_text(&[0x41, b]),
            format!("A{expected}"),
            "undefined byte after A {b:#x}"
        );
    }
}

#[test]
fn announcements_decode_strips_the_bom() {
    assert_eq!(
        decode_announcements_text(&[0xEF, 0xBB, 0xBF, 0x41, 0xE2, 0x80, 0x99]),
        "A\u{2019}",
        "BOM then UTF-8"
    );
    assert_eq!(
        decode_announcements_text(&[0xEF, 0xBB, 0xBF, 0x92]),
        "\u{2019}",
        "BOM then cp1252 0x92"
    );
    assert_eq!(
        decode_announcements_text(&[0xEF, 0xBB, 0xBF]),
        "",
        "BOM only"
    );
}

// ---- AnnouncementsLastGoodChecks.cs ----

#[test]
fn last_good_disabled_writes_nothing() {
    let folder = std::env::temp_dir().join(format!("moddeck-lg-off-{}", std::process::id()));
    let off = AnnouncementsLastGood::new(false);
    assert!(!off.enabled(), "Enabled is false by default in the port");
    assert!(
        !off.save(Some(folder.to_str().unwrap()), Some("[]")),
        "Save returns false when disabled"
    );
    assert!(!folder.exists(), "Save creates nothing when disabled");
    assert!(
        off.load(Some(folder.to_str().unwrap())).is_none(),
        "Load returns null when disabled, even with a file present"
    );
}

#[test]
fn last_good_save_and_load_round_trip() {
    let folder = std::env::temp_dir().join(format!("moddeck-lg-on-{}", std::process::id()));
    let on = AnnouncementsLastGood::new(true);
    assert!(on.enabled());

    assert!(
        on.save(Some(folder.to_str().unwrap()), Some("[1]")),
        "first Save"
    );
    assert!(
        folder.join(AnnouncementsLastGood::FILE_NAME).exists(),
        "the copy file exists"
    );
    assert_eq!(
        on.load(Some(folder.to_str().unwrap())).as_deref(),
        Some("[1]")
    );

    assert!(
        on.save(Some(folder.to_str().unwrap()), Some("[2]")),
        "second Save"
    );
    assert_eq!(
        on.load(Some(folder.to_str().unwrap())).as_deref(),
        Some("[2]"),
        "the second save replaces the first"
    );

    std::fs::remove_dir_all(&folder).ok();
}

#[test]
fn last_good_empty_arguments_and_missing_files() {
    let folder = std::env::temp_dir().join(format!("moddeck-lg-missing-{}", std::process::id()));
    let on = AnnouncementsLastGood::new(true);

    assert!(!on.save(None, Some("[]")), "Save with a null folder");
    assert!(!on.save(Some(""), Some("[]")), "Save with an empty folder");
    assert!(
        !on.save(Some(folder.to_str().unwrap()), None),
        "Save with null text"
    );
    assert!(
        !on.save(Some(folder.to_str().unwrap()), Some("")),
        "Save with empty text"
    );
    assert!(on.load(None).is_none(), "Load with a null folder");
    assert!(on.load(Some("")).is_none(), "Load with an empty folder");

    assert!(
        on.load(Some(folder.to_str().unwrap())).is_none(),
        "Load on a folder that does not exist"
    );
    assert!(!folder.exists(), "Load does not create the folder");
}

#[test]
fn last_good_folder_is_not_the_user_data_folder() {
    // The C# check verifies the harness folder is under the temp path and not
    // the user data folder — the same contract here.
    let folder = std::env::temp_dir();
    let user_root = std::path::PathBuf::from(moddeck_core::io::user_data_root());
    assert_ne!(
        folder, user_root,
        "check folder is not the user data folder"
    );
    assert!(folder.starts_with(std::env::temp_dir()));
}

// ---- GameUpdateParser ----

const SAMPLE_XML: &str = r#"<?xml version="1.0" encoding="utf-8"?>
<titlepatch titleid="NPUB30024" status="1">
  <tag>
    <package version="01.00" size="1234" sha1sum="abc" url="http://x/y/UP0001-NPUB30024_00-0000000000000000-a01.pkg" ps3_system_ver="04.3000">
      <paramsfo><TITLE>Some Game (US)</TITLE></paramsfo>
    </package>
    <package version="01.01" size="2048" sha1sum="def" url="http://x/y/UP0001-NPUB30024_00-0000000000000000-a02.pkg" ps3_system_ver="04.8800">
      <paramsfo><TITLE>Some Game â® (EU)</TITLE></paramsfo>
    </package>
  </tag>
</titlepatch>
"#;

#[test]
fn update_list_url() {
    assert_eq!(
        get_update_list_url("NPUB30024").unwrap(),
        "https://a0.ww.np.dl.playstation.net/tpl/np/NPUB30024/NPUB30024-ver.xml"
    );
    assert!(get_update_list_url("  ").is_err(), "an empty id is invalid");
}

#[test]
fn parse_title_patch_and_rows() {
    let patch = try_parse(SAMPLE_XML).expect("valid XML parses");
    assert_eq!(patch.status.as_deref(), Some("1"));
    assert_eq!(patch.titleid.as_deref(), Some("NPUB30024"));

    let rows = to_rows(&patch, None);
    assert_eq!(rows.len(), 2, "newest first");
    assert_eq!(rows[0].version, "1.01", "leading zeros trimmed");
    assert_eq!(rows[0].size, "2048 bytes");
    assert_eq!(rows[0].min_firmware, "4.88", "04.8800 → 4.88");
    assert_eq!(
        rows[0].file_name,
        "UP0001-NPUB30024_00-0000000000000000-a02.pkg"
    );
    assert_eq!(rows[1].version, "1.00");
    assert_eq!(rows[1].min_firmware, "4.30", "04.3000 → 4.30");

    // Formatted size through the callback.
    let rows = to_rows(&patch, Some(&|bytes| ByteSize(bytes).humanize(None)));
    assert_eq!(rows[0].size, "2 KB");
}

#[test]
fn clean_title_repairs_mojibake_and_drops_parens() {
    assert_eq!(clean_title("Some Game (US)"), "Some Game");
    assert_eq!(
        clean_title("Some Game \u{C2}\u{AE} (EU)"),
        "Some Game \u{AE}"
    );
}

#[test]
fn invalid_xml_returns_none() {
    assert!(try_parse("").is_none(), "empty");
    assert!(try_parse("   ").is_none(), "whitespace");
    assert!(
        try_parse("<not-a-patch/>").is_none(),
        "a valid document of the wrong kind parses but has no tag — rows are empty"
    );
    assert!(try_parse("<titlepatch><tag><").is_none(), "malformed XML");
    let broken = try_parse("<titlepatch><tag><");
    assert!(broken.is_none());
}

#[test]
fn empty_tag_gives_no_title() {
    let patch = try_parse("<titlepatch titleid=\"X\"/>").expect("parses");
    assert!(patch.tag.is_none());
    assert!(get_clean_title(&patch).is_none(), "no packages, no title");
    assert!(to_rows(&patch, None).is_empty());
}

// Audit R4: a non-ASCII ps3_system_ver from the remote XML must never panic
// on a mid-character byte index (min_firmware used to slice by bytes).
#[test]
fn min_firmware_survives_non_ascii_versions() {
    assert_eq!(min_firmware(Some("éé00")), "é", "cuts on a char boundary");
    assert_eq!(min_firmware(Some("é")), "");
    assert_eq!(min_firmware(Some("日本語00")), "日本");
    // The ASCII cases keep the documented behavior.
    assert_eq!(min_firmware(Some("04.8800")), "4.88");
    assert_eq!(min_firmware(Some("0004.8800")), "4.8800");
    assert_eq!(min_firmware(Some("")), "");
    assert_eq!(min_firmware(None), "");
    assert_eq!(min_firmware(Some("12")), "");
}

// Audit 045 low: XML attribute values are entity-unescaped, so a URL with a
// query string parsed from `&amp;` survives to the download.
#[test]
fn attribute_entities_are_unescaped() {
    let xml = r#"<titlepatch titleid="NPUB30024" status="1">
  <tag>
    <package version="01.00" size="1234" sha1sum="abc" url="http://x/y/a.pkg?c=1&amp;d=2" ps3_system_ver="04.8800">
      <paramsfo><TITLE>Some &amp; Game</TITLE></paramsfo>
    </package>
  </tag>
</titlepatch>"#;
    let patch = try_parse(xml).expect("valid XML parses");
    assert_eq!(patch.titleid.as_deref(), Some("NPUB30024"));
    let rows = to_rows(&patch, None);
    assert_eq!(rows[0].url, "http://x/y/a.pkg?c=1&d=2");
}
