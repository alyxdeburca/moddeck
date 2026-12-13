//! Rust translation of the XboxHDKey half of
//! `Tests/SelfCheck/GameRegionsXboxHdKeyChecks.cs` (the GameRegions half is
//! ported in `install_rules_checks.rs` and is not repeated here). Cases:
//! `XboxHDKey.MakeKey`, `MakeKeyInvalid`, `Validators`, `ImportKeyvault`,
//! `ImportRejects`, `ImportMissingFile` and `FormMatchesCalculator`.
//!
//! The C# check compares the form's private MakeXboxHDKey against
//! XboxHdKeyCalculator.MakeKey; in C# the form's method just delegates to the
//! calculator (XboxHDKey.cs:357-360), so in Rust the two copies are one
//! function and the "form and calculator agree" assertion collapses into the
//! expected-vector assertions below.

use moddeck_core::hdkey::*;

const BOARD: [u8; 8] = [0x01, 0x23, 0x45, 0x67, 0x89, 0xAB, 0xCD, 0xEF];

/// Old XboxHDKey form's MakeXboxHDKey / XboxHdKeyCalculator.MakeKey via the
/// same Rust function (the C# form method delegates to the calculator).
fn key(console_serial: &str, motherboard_serial: &str) -> String {
    make_key(Some(console_serial), Some(motherboard_serial))
}

// XboxHDKey.MakeKey
#[test]
fn xbox_hd_key_make_key() {
    // Layout: 16 bytes, motherboard serial bytes at 4..11, first 4 console
    // serial ASCII bytes at 12..15, hex upper case.
    assert_eq!(
        key("123456789012", "0102030405060708"),
        "00000000010203040506070831323334",
        "plain key"
    );
    assert_eq!(
        key("123456789012", "0a0b0c0d0e0f1011"),
        "000000000A0B0C0D0E0F101131323334",
        "lower case hex input"
    );
    assert_eq!(
        key("000099998888", "FFFFFFFFFFFFFFFF"),
        "00000000FFFFFFFFFFFFFFFF30303030",
        "all 0xFF motherboard bytes"
    );
}

// XboxHDKey.MakeKeyInvalid
#[test]
fn xbox_hd_key_make_key_invalid() {
    assert_eq!(
        key("12345678901", "0102030405060708"),
        "",
        "11 character console serial"
    );
    assert_eq!(
        key("1234567890123", "0102030405060708"),
        "",
        "13 character console serial"
    );
    assert_eq!(
        key("12345678901A", "0102030405060708"),
        "",
        "non-numeric console serial"
    );
    assert_eq!(
        key("123456789012", "010203040506070"),
        "",
        "15 character motherboard serial"
    );
    assert_eq!(
        key("123456789012", "010203040506070G"),
        "",
        "non-hex motherboard serial"
    );
    assert_eq!(
        make_key(None, Some("0102030405060708")),
        "",
        "null console serial"
    );
    assert_eq!(
        make_key(Some("123456789012"), None),
        "",
        "null motherboard serial"
    );
    assert_eq!(make_key(Some(""), Some("")), "", "empty serials");
}

fn is(method: &str, value: Option<&str>) -> bool {
    match method {
        "IsNumeric" => is_numeric(value),
        "IsHexadecimal" => is_hexadecimal(value),
        _ => panic!("unknown method {method}"),
    }
}

// XboxHDKey.Validators
#[test]
fn xbox_hd_key_validators() {
    assert!(is("IsNumeric", Some("0123456789")), "IsNumeric digits");
    assert!(!is("IsNumeric", Some("12a4")), "IsNumeric letter");
    assert!(!is("IsNumeric", Some("12 4")), "IsNumeric space");
    assert!(!is("IsNumeric", Some("")), "IsNumeric empty");
    assert!(!is("IsNumeric", None), "IsNumeric null");

    assert!(
        is("IsHexadecimal", Some("0aF9bC")),
        "IsHexadecimal mixed case"
    );
    assert!(!is("IsHexadecimal", Some("0aG9")), "IsHexadecimal G");
    assert!(!is("IsHexadecimal", Some("")), "IsHexadecimal empty");
    assert!(!is("IsHexadecimal", None), "IsHexadecimal null");
}

/// Builds a synthetic keyvault: console serial at 0xA0, motherboard serial at
/// 0xB0, big-endian region code at 0xB8 (every offset moves up by 0x10 for the
/// 0x4000 byte layout).
fn build_keyvault(
    size: usize,
    console_serial: &str,
    motherboard_serial: &[u8],
    region: u16,
) -> Vec<u8> {
    let mut buffer = vec![0u8; size];
    let shift = if size == 0x3FF0 { 0 } else { 0x10 };
    for (i, c) in console_serial.chars().enumerate() {
        buffer[0xA0 + shift + i] = c as u8;
    }
    buffer[0xB0 + shift..0xB0 + shift + 8].copy_from_slice(motherboard_serial);
    buffer[0xB8 + shift] = (region >> 8) as u8;
    buffer[0xB9 + shift] = (region & 0xFF) as u8;
    buffer
}

fn new_temp_folder() -> std::path::PathBuf {
    let nanos = std::time::SystemTime::now()
        .duration_since(std::time::UNIX_EPOCH)
        .map(|d| d.as_nanos())
        .unwrap_or(0);
    let folder =
        std::env::temp_dir().join(format!("moddeck-hdkey-{}-{}", std::process::id(), nanos));
    std::fs::create_dir_all(&folder).expect("temp folder");
    folder
}

// XboxHDKey.ImportKeyvault
#[test]
fn xbox_hd_key_import_keyvault() {
    let folder = new_temp_folder();

    // Both accepted sizes, and each of the four accepted region codes.
    let regions: [u16; 4] = [0x00FF, 0x01FF, 0x01FC, 0x02FE];
    let sizes: [usize; 2] = [0x3FF0, 0x4000];
    for size in sizes {
        for region in regions {
            let path = folder.join(format!("kv-{size:X}-{region:04X}.bin"));
            std::fs::write(&path, build_keyvault(size, "123456789012", &BOARD, region))
                .expect("write keyvault");

            let (result, info) = import_from_file(Some(path.to_str().unwrap()));
            let label = format!("size 0x{size:X} region 0x{region:04X}");
            assert_eq!(result, KeyvaultImportResult::Success, "result for {label}");
            let info = info.expect("serials read");
            assert_eq!(
                info.console_serial, "123456789012",
                "console serial for {label}"
            );
            assert_eq!(
                info.motherboard_serial, "0123456789ABCDEF",
                "motherboard serial for {label}"
            );
        }
    }

    let _ = std::fs::remove_dir_all(&folder);
}

// XboxHDKey.ImportRejects
#[test]
fn xbox_hd_key_import_rejects() {
    let board = [0u8; 8];
    let folder = new_temp_folder();

    let bad_size = folder.join("short.bin");
    std::fs::write(&bad_size, vec![0u8; 100]).expect("write short file");
    let (result, info) = import_from_file(Some(bad_size.to_str().unwrap()));
    assert_eq!(result, KeyvaultImportResult::BadSize, "100 byte file");
    assert!(info.is_none(), "serials stay empty on a size error");

    let bad_region = folder.join("region.bin");
    std::fs::write(
        &bad_region,
        build_keyvault(0x3FF0, "123456789012", &board, 0x1234),
    )
    .expect("write region file");
    let (result, info) = import_from_file(Some(bad_region.to_str().unwrap()));
    assert_eq!(
        result,
        KeyvaultImportResult::BadRegion,
        "unknown region code"
    );
    assert!(info.is_none(), "serials stay empty on a region error");

    // A region code that is right but little endian (bytes swapped) must be
    // rejected too.
    let swapped = folder.join("swapped.bin");
    std::fs::write(
        &swapped,
        build_keyvault(0x3FF0, "123456789012", &board, 0xFF00),
    )
    .expect("write swapped file");
    let (result, info) = import_from_file(Some(swapped.to_str().unwrap()));
    assert_eq!(
        result,
        KeyvaultImportResult::BadRegion,
        "byte-swapped region code"
    );
    assert!(info.is_none(), "no serials for a rejected region");

    let (result, info) = import_from_file(Some(""));
    assert_eq!(result, KeyvaultImportResult::FileAccess, "empty path");
    assert!(info.is_none(), "no serials for an empty path");

    let (result, info) = import_from_file(None);
    assert_eq!(result, KeyvaultImportResult::FileAccess, "null path");
    assert!(info.is_none(), "no serials for a null path");

    let _ = std::fs::remove_dir_all(&folder);
}

// A missing file must give a handled result (ErrorFileAccess), not a
// FileNotFoundException. The FileInfo and Length reads in ImportXboxHDKey are
// inside a try block, so the missing file is reported through the normal
// error path.
// XboxHDKey.ImportMissingFile
#[test]
fn xbox_hd_key_import_missing_file() {
    let folder = new_temp_folder();
    let path = folder.join("does-not-exist.bin");
    let (result, info) = import_from_file(Some(path.to_str().unwrap()));
    assert_eq!(result, KeyvaultImportResult::FileAccess, "missing file");
    assert!(info.is_none(), "no serials for a missing file");
    let _ = std::fs::remove_dir_all(&folder);
}

// XboxHdKeyEquality.FormMatchesCalculator
//
// The form's private MakeXboxHDKey (reached by reflection in C#) and
// XboxHdKeyCalculator.MakeKey are two copies of one rule. Each vector goes
// through both in C#: they must agree, and the calculator must give the string
// worked out by hand from the old tool's MakeXboxHDKey
// (src/Arisen Studio/Forms/Tools/XBOX/XboxHDKey.cs:143-171). Old lines: :145
// and :147 (length and character checks), :155 (first four console
// characters), :160 (motherboard byte pairs), :163 and :164 (placement at key
// offsets 4 and 12), :166 (upper case hex output), :170 (empty string on
// failure). In Rust both are `make_key`.
#[test]
fn xbox_hd_key_equality_form_matches_calculator() {
    // Console serial, motherboard serial, expected key: 4 zero bytes,
    // 8 motherboard bytes, 4 console ASCII bytes.
    let valid: [(&str, &str, &str); 4] = [
        (
            "123456789012",
            "0102030405060708",
            "00000000010203040506070831323334",
        ),
        (
            "123456789012",
            "0a0b0c0d0e0f1011",
            "000000000A0B0C0D0E0F101131323334",
        ),
        (
            "000099998888",
            "FFFFFFFFFFFFFFFF",
            "00000000FFFFFFFFFFFFFFFF30303030",
        ),
        (
            "987654321098",
            "DEADBEEF00C0FFEE",
            "00000000DEADBEEF00C0FFEE39383736",
        ),
    ];

    for (console, motherboard, expected) in valid {
        let label = format!("console {console} motherboard {motherboard}");
        let from_calculator = make_key(Some(console), Some(motherboard));
        assert_eq!(from_calculator, expected, "calculator key for {label}");
        assert_eq!(
            from_calculator.chars().count(),
            32,
            "key length for {label}"
        );
        // The C# check also asserts the form copy equals the calculator copy;
        // in Rust `key()` is the same function, exercised via the same path
        // the form used.
        assert_eq!(key(console, motherboard), expected, "form key for {label}");
    }

    // Invalid input: both must give an empty string.
    let invalid: [(Option<&str>, Option<&str>); 8] = [
        (Some("12345678901"), Some("0102030405060708")),
        (Some("1234567890123"), Some("0102030405060708")),
        (Some("12345678901\u{0661}"), Some("0102030405060708")),
        (Some("123456789012"), Some("010203040506070")),
        (Some("123456789012"), Some("010203040506070G")),
        (None, Some("0102030405060708")),
        (Some("123456789012"), None),
        (Some(""), Some("")),
    ];

    for (console, motherboard) in invalid {
        let label = format!(
            "console {} motherboard {}",
            console.unwrap_or("null"),
            motherboard.unwrap_or("null")
        );
        assert_eq!(
            make_key(console, motherboard),
            "",
            "calculator key for invalid {label}"
        );
        assert_eq!(
            make_key(console, motherboard),
            "",
            "form key for invalid {label}"
        );
    }
}
