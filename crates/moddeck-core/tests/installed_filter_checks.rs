//! Rust translation of `Tests/SelfCheck/InstalledFilterChecks.cs` (canned
//! rows, the same five rows in the same order).

use moddeck_core::installed_filter::*;

fn canned() -> Vec<InstalledRowInfo> {
    vec![
        InstalledRowInfo {
            key: "1|A|1|mod".into(),
            name: "Alpha Game Mod".into(),
            mod_type: Some("Mod".into()),
            region: Some("USA".into()),
            version: Some("1.00".into()),
        },
        InstalledRowInfo {
            key: "1|A|2|mod".into(),
            name: "Beta Tool".into(),
            mod_type: Some("Homebrew".into()),
            region: Some("EUR/USA".into()),
            version: Some("1.01/1.02".into()),
        },
        InstalledRowInfo {
            key: "2|B|3|custom".into(),
            name: "Gamma Cheat Pack".into(),
            mod_type: Some("homebrew".into()),
            region: Some("n/a".into()),
            version: None,
        },
        InstalledRowInfo {
            key: "2|B|4|mod".into(),
            name: "Delta Save Tool".into(),
            mod_type: Some("Mod/Homebrew".into()),
            region: Some("-".into()),
            version: Some("n/a".into()),
        },
        InstalledRowInfo {
            key: "3|C|5|mod".into(),
            name: "Epsilon Xbox Mod".into(),
            mod_type: Some("Mod".into()),
            region: Some("PAL".into()),
            version: Some("2.00".into()),
        },
    ]
}

/// The names of the canned rows that pass, in row order, joined with "|".
fn passing(mod_type: Option<&str>, region: Option<&str>, version: Option<&str>) -> String {
    canned()
        .iter()
        .filter(|row| row_passes(row, mod_type, region, version))
        .map(|row| row.name.clone())
        .collect::<Vec<_>>()
        .join("|")
}

// InstalledFilter.IsIgnorable
#[test]
fn is_ignorable_values() {
    assert!(is_ignorable(None), "null is ignorable");
    assert!(is_ignorable(Some("")), "empty is ignorable");
    assert!(is_ignorable(Some("   ")), "blank is ignorable");
    assert!(is_ignorable(Some("-")), "dash is ignorable");
    assert!(is_ignorable(Some("n/a")), "n/a is ignorable");
    assert!(
        is_ignorable(Some("N/A")),
        "N/A is ignorable (ignoring case)"
    );
    assert!(
        is_ignorable(Some("All")),
        "all is ignorable (ignoring case)"
    );
    assert!(!is_ignorable(Some("USA")), "USA is not ignorable");
    assert!(!is_ignorable(Some("1.00")), "a version is not ignorable");
}

// InstalledFilter.Options.DistinctSortedNoIgnored
#[test]
fn options_distinct_sorted_no_ignored() {
    let options = options(["n/a", "Mod", "-", "homebrew", "Mod"]);
    assert_eq!(options.len(), 2, "distinct count");
    assert_eq!(
        options[0], "homebrew",
        "first option (sorted, ignoring case)"
    );
    assert_eq!(options[1], "Mod", "second option keeps its first spelling");
}

// InstalledFilter.Options.FromCannedRows
#[test]
fn options_from_canned_rows() {
    let rows = canned();
    let mod_types = rows
        .iter()
        .filter_map(|r| r.mod_type.as_deref())
        .collect::<Vec<_>>();
    // The C# check builds the option lists from the rows' matchable tokens.
    let regions = rows
        .iter()
        .flat_map(|r| region_tokens(r.region.as_deref()))
        .collect::<Vec<_>>();
    let versions = rows
        .iter()
        .flat_map(|r| version_tokens(r.version.as_deref()))
        .collect::<Vec<_>>();

    assert_eq!(
        options(&mod_types),
        ["Homebrew", "Mod", "Mod/Homebrew"].map(|s| s.to_string()),
        "mod type choices"
    );
    assert_eq!(
        options(&regions),
        ["EUR", "PAL", "USA"].map(|s| s.to_string()),
        "region choices"
    );
    assert_eq!(
        options(&versions),
        ["1.00", "1.01", "1.02", "2.00"].map(|s| s.to_string()),
        "version choices"
    );
}

// InstalledFilter.Tokens
#[test]
fn tokens_split() {
    assert_eq!(
        region_tokens(Some("EUR/USA")),
        ["EUR", "USA"].map(|s| s.to_string()),
        "slash split"
    );
    assert_eq!(
        region_tokens(Some("USA USA")),
        ["USA"].map(|s| s.to_string()),
        "repeat removed"
    );
    assert!(region_tokens(Some("n/a")).is_empty(), "n/a gives no region");
    assert!(region_tokens(None).is_empty(), "null gives no region");
    assert_eq!(
        version_tokens(Some("1.01/1.02")),
        ["1.01", "1.02"].map(|s| s.to_string()),
        "slash split"
    );
    assert_eq!(
        version_tokens(Some(" 1.00 ")),
        ["1.00"].map(|s| s.to_string()),
        "trimmed"
    );
    assert!(
        version_tokens(Some("n/a")).is_empty(),
        "n/a gives no version"
    );
    assert!(version_tokens(None).is_empty(), "null gives no version");
}

// InstalledFilter.FormatRegion
#[test]
fn format_region_default() {
    assert_eq!(format_region(None), "n/a", "null region");
    assert_eq!(format_region(Some("")), "n/a", "empty region");
}

// InstalledFilter.RowPasses
#[test]
fn row_passes_matrix() {
    assert_eq!(
        passing(None, None, None),
        "Alpha Game Mod|Beta Tool|Gamma Cheat Pack|Delta Save Tool|Epsilon Xbox Mod",
        "(All) keeps every row, including rows without a value"
    );
    assert_eq!(
        passing(Some("homebrew"), None, None),
        "Beta Tool|Gamma Cheat Pack",
        "Homebrew matches Homebrew and homebrew, not Mod/Homebrew"
    );
    assert_eq!(
        passing(Some("Mod"), None, None),
        "Alpha Game Mod|Epsilon Xbox Mod",
        "Mod matches Mod only"
    );
    assert_eq!(
        passing(None, Some("USA"), None),
        "Alpha Game Mod|Beta Tool",
        "USA matches USA and EUR/USA"
    );
    assert_eq!(
        passing(None, Some("EUR"), None),
        "Beta Tool",
        "EUR matches the EUR/USA row"
    );
    assert_eq!(
        passing(None, Some("PAL"), None),
        "Epsilon Xbox Mod",
        "PAL matches the Xbox row"
    );
    assert_eq!(
        passing(None, None, Some("1.0")),
        "",
        "1.0 is not a substring match for 1.00"
    );
    assert_eq!(
        passing(None, None, Some("1.00")),
        "Alpha Game Mod",
        "1.00 matches the one row"
    );
    assert_eq!(
        passing(None, None, Some("1.02")),
        "Beta Tool",
        "1.02 matches the slash-split row"
    );
    assert_eq!(
        passing(None, None, Some("2.00")),
        "Epsilon Xbox Mod",
        "2.00 matches the Xbox row"
    );
    assert_eq!(
        passing(Some("Mod"), Some("USA"), Some("1.00")),
        "Alpha Game Mod",
        "all three choices match one row"
    );
    assert_eq!(
        passing(Some("Mod"), Some("EUR"), Some("1.00")),
        "",
        "region EUR excludes the Mod row"
    );
    assert_eq!(
        passing(Some("homebrew"), Some("EUR"), Some("1.02")),
        "Beta Tool",
        "Homebrew, EUR and 1.02 match the slash-split row"
    );
    assert_eq!(
        passing(Some("homebrew"), None, Some("1.00")),
        "",
        "version 1.00 is not on the Homebrew row"
    );
}
