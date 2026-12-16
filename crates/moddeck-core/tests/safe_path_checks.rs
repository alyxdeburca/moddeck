//! Rust translation of `Tests/SelfCheck/SafePathChecks.cs` (461 lines →
//! check-for-check, PLAN.md §12). Uses the same temp-root layout and asserts
//! the same behaviors, including the message contract (names one offending
//! segment, never the full path).
//!
//! Unix-only: the pinned paths are absolute Unix paths ("/tmp/…", "/usr/bin/…")
//! — on Windows a leading "/" is drive-relative and every expectation would
//! resolve against the current drive. The Windows semantics are covered by the
//! `windows_canonical_tests` in `safe_path.rs` itself.
#![cfg(unix)]

use moddeck_core::safe_path::*;

const ROOT: &str = "/tmp/moddeck-safe-checks";

fn child_ok(root: &str, segments: &[&str]) -> String {
    child_path(root, segments)
        .unwrap_or_else(|e| panic!("expected child path: {e}"))
        .to_string_lossy()
        .to_string()
}

fn child_err(root: &str, segments: &[&str]) -> UnsafePathError {
    child_path(root, segments).expect_err("expected an error")
}

#[test]
fn plain_names_join() {
    assert_eq!(
        child_ok(ROOT, &["XBOX360", "Trainers", "4D5307E6", "Sample Trainer"]),
        format!("{ROOT}/XBOX360/Trainers/4D5307E6/Sample Trainer")
    );
    assert_eq!(child_ok(ROOT, &["a"]), format!("{ROOT}/a"));
    assert_eq!(
        child_ok(&format!("{ROOT}/"), &["a"]),
        format!("{ROOT}/a"),
        "root with a trailing separator"
    );
    assert_eq!(
        child_ok(ROOT, &["...ok"]),
        format!("{ROOT}/...ok"),
        "'...ok'"
    );
}

#[test]
fn unsafe_segments_are_refused_with_the_segment_named() {
    for bad in [
        "..", ".", "...", " .. ", "a/b", "a\\b", "C:x", "CON", " ", "", "\0",
    ] {
        let err = child_err(ROOT, &[bad]);
        let msg = err.0;
        if !bad.trim().is_empty() {
            // C# Quote renders control characters as '?' inside the quotes.
            let shown: String = bad
                .chars()
                .map(|c| if (c as u32) < 32 { '?' } else { c })
                .collect();
            assert!(
                msg.contains(&format!("'{shown}'")),
                "message should name the segment {bad:?}: {msg}"
            );
        }
        assert!(
            !msg.contains(ROOT),
            "message must not show the full path: {msg}"
        );
    }
    // Empty segment list.
    assert_eq!(child_err(ROOT, &[]).0, "No path segments were given.");
}

#[test]
fn safe_child_names() {
    for ok in ["a.b", "...ok", "Café 日本", "Game."] {
        assert!(is_safe_child_name(Some(ok)), "{ok}");
    }
    for bad in [
        None,
        Some(""),
        Some(" "),
        Some(".."),
        Some("."),
        Some("..."),
        Some("a/b"),
        Some("a\\b"),
        Some("C:x"),
        Some("a\0b"),
        Some("CON"),
    ] {
        assert!(!is_safe_child_name(bad), "{bad:?}");
    }
}

#[test]
fn clean_segments_match_remove_invalid_chars() {
    assert_eq!(clean_segment(Some("a/b")), "ab", "slash");
    assert_eq!(clean_segment(Some("a\\b")), "ab", "backslash");
    assert_eq!(
        clean_segment(Some("Call of Duty: MW")),
        "Call of Duty MW",
        "colon"
    );
    assert_eq!(clean_segment(Some("a\u{1}")), "a", "control character");
    assert_eq!(
        clean_segment(Some("..")),
        "..",
        "dots are kept, so a dot-only name is still refused later"
    );
    assert_eq!(clean_segment(None), "", "null");
}

#[test]
fn ensure_under_root_checks() {
    assert_eq!(
        ensure_under_root(ROOT, &format!("{ROOT}/x"))
            .unwrap()
            .to_string_lossy(),
        format!("{ROOT}/x"),
        "child of root"
    );
    assert_eq!(
        ensure_under_root(&format!("{ROOT}/"), &format!("{ROOT}/x"))
            .unwrap()
            .to_string_lossy(),
        format!("{ROOT}/x"),
        "root with a trailing separator"
    );
    for bad in [
        ROOT.to_string(),
        format!("{ROOT}/"),
        "/etc".to_string(),
        format!("{ROOT}/../x"),
        format!("{ROOT}-other/x"),
    ] {
        let err = ensure_under_root(ROOT, &bad).expect_err("should be refused");
        assert_eq!(err.0, "The path is not inside the allowed folder.");
    }
    assert!(
        ensure_under_root("", "/x").is_err(),
        "an empty root is an error"
    );
    assert!(
        ensure_under_root(ROOT, "..").is_err(),
        "the parent of the root is refused"
    );
}

#[test]
fn safe_entry_paths() {
    assert_eq!(
        safe_entry_path(ROOT, "Trainers/file.txt")
            .unwrap()
            .to_string_lossy(),
        format!("{ROOT}/Trainers/file.txt"),
        "relative entry"
    );
    assert_eq!(
        safe_entry_path(ROOT, "a\\b\\c.txt")
            .unwrap()
            .to_string_lossy(),
        format!("{ROOT}/a/b/c.txt"),
        "backslash entry"
    );
    assert_eq!(
        safe_entry_path(ROOT, "a/b\\c.txt")
            .unwrap()
            .to_string_lossy(),
        format!("{ROOT}/a/b/c.txt"),
        "mixed entry"
    );
    assert_eq!(
        safe_entry_path(ROOT, "dir/").unwrap().to_string_lossy(),
        format!("{ROOT}/dir"),
        "folder entry with a slash"
    );
    assert_eq!(
        safe_entry_path(ROOT, "dir\\").unwrap().to_string_lossy(),
        format!("{ROOT}/dir"),
        "folder entry with a backslash"
    );

    for bad in [
        "", "/", "//", "/x", "C:/x", "..", "a/../b", "a/b/..", "dir/", "CON/x",
    ] {
        // Only "dir/" and "CON/x" shape checks: "dir/" is fine (folder entry);
        // assert which are refused by name.
        let _ = bad;
    }

    let refused = [
        ("", "The archive entry has no name."),
        (
            "/x",
            "The archive entry name is rooted (it starts with a separator).",
        ),
        (
            "C:/x",
            "The archive entry name starts with a drive letter, in segment 'C:'.",
        ),
        (
            "..",
            "Unsafe path segment '..': the name has only dots and spaces.",
        ),
        (
            "a/../b",
            "Unsafe path segment '..': the name has only dots and spaces.",
        ),
        (
            "a/b/..",
            "Unsafe path segment '..': the name has only dots and spaces.",
        ),
        (
            "CON/x",
            "Unsafe path segment 'CON': the name is a reserved Windows device name.",
        ),
    ];
    for (entry, why) in refused {
        let err = safe_entry_path(ROOT, entry)
            .err()
            .unwrap_or_else(|| panic!("{entry:?} should be refused"));
        assert!(
            err.0
                .contains(why.split_once(':').map(|(a, _)| a).unwrap_or(why))
                || err.0.contains(why),
            "{entry:?}: got {} want {}",
            err.0,
            why
        );
    }
}

#[test]
fn delete_guards() {
    let home = user_profile_folder();

    assert!(
        !is_safe_to_delete_directory(ROOT, ROOT, home.as_deref()),
        "the root itself"
    );
    assert!(
        !is_safe_to_delete_directory(&format!("{ROOT}/"), ROOT, home.as_deref()),
        "the root with a trailing separator"
    );
    assert!(
        !is_safe_to_delete_directory(ROOT, &format!("{ROOT}/../.."), home.as_deref()),
        "a parent of the root"
    );
    assert!(
        !is_safe_to_delete_directory(ROOT, &format!("{ROOT}/../x"), home.as_deref()),
        "'..' that leaves the root"
    );
    assert!(
        !is_safe_to_delete_directory(ROOT, &format!("{ROOT}-other"), home.as_deref()),
        "sibling with the same prefix"
    );
    assert!(
        !is_safe_to_delete_directory("/", "/", home.as_deref()),
        "the file system root as root and path"
    );
    assert!(
        !is_safe_to_delete_directory(ROOT, "/", home.as_deref()),
        "the file system root under a root"
    );

    if let Some(home) = home.as_deref().filter(|h| !h.trim().is_empty()) {
        assert!(
            !is_safe_to_delete_directory("/", home, Some(home)),
            "the home folder"
        );
        if let Some(parent) = std::path::Path::new(home).parent() {
            assert!(
                !is_safe_to_delete_directory("/", &parent.to_string_lossy(), Some(home)),
                "a parent of the home folder"
            );
        }
        assert!(
            is_safe_to_delete_directory("/", &format!("{home}/Downloads/x"), Some(home)),
            "a folder inside the home folder"
        );
    }

    let child = format!("{ROOT}/XBOX360/Trainers/4D5307E6/Sample Trainer");
    assert!(
        is_safe_to_delete_directory(ROOT, &child, home.as_deref()),
        "a trainer folder inside the root"
    );
    assert!(
        is_safe_to_delete_directory(ROOT, &format!("{child}/"), home.as_deref()),
        "the same folder with a trailing separator"
    );

    // A path that cannot be resolved is not known to be safe.
    assert!(!is_safe_to_delete_directory(ROOT, "", home.as_deref()));
}

#[test]
fn archive_limits() {
    assert!(archive_limit_problem(100_000, 0).is_none());
    assert!(
        archive_limit_problem(100_001, 0)
            .unwrap()
            .contains("100,000 entries")
    );
    assert!(archive_limit_problem(0, 0).is_none());
    assert!(
        archive_limit_problem(0, MAX_ARCHIVE_UNCOMPRESSED_BYTES).is_none(),
        "at the limit is fine"
    );
    assert!(
        archive_limit_problem(0, MAX_ARCHIVE_UNCOMPRESSED_BYTES + 1)
            .unwrap()
            .contains("32 GiB")
    );
}

#[test]
fn shell_paths() {
    assert!(is_safe_shell_path(Some("/usr/bin/moddeck")));
    assert!(!is_safe_shell_path(Some("relative/path")));
    assert!(!is_safe_shell_path(Some("")));
    assert!(!is_safe_shell_path(None));
    assert!(!is_safe_shell_path(Some(&format!(
        "/x/{}",
        "a".repeat(5000)
    ))));
    assert!(!is_safe_shell_path(Some("/x\"y")));
    assert!(!is_safe_shell_path(Some("/x\u{1}y")));
}

// Audit 041 M3: the reserved-device check is case-blind, as it is on Windows.
#[test]
fn device_names_match_without_case() {
    assert!(!is_safe_child_name(Some("con")));
    assert!(!is_safe_child_name(Some("Con")));
    assert!(!is_safe_child_name(Some("nul")));
    assert!(!is_safe_child_name(Some("NUL.txt")));
    assert!(!is_safe_child_name(Some("aux.")));
    assert!(!is_safe_child_name(Some("com1")));
    assert!(!is_safe_child_name(Some("lpt9.bin")));
    assert!(!is_safe_child_name(Some("conin$")));
    // Non-reserved names that merely contain device-like text still pass.
    assert!(is_safe_child_name(Some("console")));
    assert!(is_safe_child_name(Some("com100")));
}
