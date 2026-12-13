//! Pure filter rules for the Installed Files page (Rust port of
//! `src/ModDeck Mono/Forms/Pages/InstalledFilterRules.cs`, ledger MW1-140 to
//! MW1-142). No controls, no settings, no network.
//!
//! Ignored values follow `LibraryFields.IsIgnorable`: blank, "-", "n/a" and
//! "all". Region is split on spaces and slashes and version on slashes, as the
//! library does for Xbox layouts. Mod type is matched as one whole value.

/// The region shown and matched when a download has none (old MainWindow.cs:2853, 2870, 2983).
pub const NO_REGION: &str = "n/a";

/// One row of the installed list, reduced to the fields the filter matches
/// (the C# `InstalledRowInfo` carries more for display).
#[derive(Debug, Clone, Default, PartialEq)]
pub struct InstalledRowInfo {
    pub key: String,
    pub name: String,
    /// Mod type of the catalogue mod or custom mod; `None` when unknown.
    pub mod_type: Option<String>,
    /// Region of the download, "n/a" when empty.
    pub region: Option<String>,
    /// Version of the download.
    pub version: Option<String>,
}

/// True for a value that is never offered as a choice and never matches:
/// blank, "-", "n/a" or "all".
pub fn is_ignorable(value: Option<&str>) -> bool {
    let Some(value) = value else {
        return true;
    };
    if value.trim().is_empty() {
        return true;
    }
    let text = value.trim();
    text == "-" || text.eq_ignore_ascii_case("n/a") || text.eq_ignore_ascii_case("all")
}

/// The region text for a download: "n/a" when it is empty or None, as the old
/// grid showed it.
pub fn format_region(region: Option<&str>) -> String {
    match region {
        Some(r) if !r.is_empty() => r.to_string(),
        _ => NO_REGION.to_string(),
    }
}

/// The matchable regions of a row: split on spaces and slashes, ignorable and
/// repeated parts left out.
pub fn region_tokens(region: Option<&str>) -> Vec<String> {
    tokens(region, |c| c == ' ' || c == '/')
}

/// The matchable versions of a row: split on slashes, ignorable and repeated
/// parts left out.
pub fn version_tokens(version: Option<&str>) -> Vec<String> {
    tokens(version, |c| c == '/')
}

/// The choices for one filter: the given values, trimmed, without ignorable
/// values, without repeats (ignoring case), sorted ignoring case. The first
/// spelling of a repeated value is kept.
pub fn options<I>(values: I) -> Vec<String>
where
    I: IntoIterator,
    I::Item: AsRef<str>,
{
    let mut result: Vec<String> = Vec::new();
    for value in values {
        let value = value.as_ref();
        if is_ignorable(Some(value)) {
            continue;
        }
        let text = value.trim().to_string();
        if !result.iter().any(|r| r.eq_ignore_ascii_case(&text)) {
            result.push(text);
        }
    }
    result.sort_by_key(|a| a.to_ascii_lowercase());
    result
}

/// True when the choice is `None` ("(All)") or equals one of the tokens,
/// ignoring case. Never a substring match.
pub fn has_token(tokens: &[String], chosen: Option<&str>) -> bool {
    match chosen {
        None => true,
        Some(chosen) => tokens.iter().any(|t| t.eq_ignore_ascii_case(chosen)),
    }
}

/// True when the row passes the three choices. A `None` choice means "(All)"
/// and passes every row, including rows with no value. A row with no value
/// never matches a chosen value.
pub fn row_passes(
    row: &InstalledRowInfo,
    mod_type: Option<&str>,
    region: Option<&str>,
    version: Option<&str>,
) -> bool {
    if mod_type.is_some()
        && (is_ignorable(row.mod_type.as_deref())
            || !row
                .mod_type
                .as_deref()
                .is_some_and(|t| t.trim().eq_ignore_ascii_case(mod_type.unwrap())))
    {
        return false;
    }
    if !has_token(&region_tokens(row.region.as_deref()), region) {
        return false;
    }
    has_token(&version_tokens(row.version.as_deref()), version)
}

fn tokens(text: Option<&str>, separators: impl Fn(char) -> bool + Copy) -> Vec<String> {
    let mut result = Vec::new();
    if is_ignorable(text) {
        return result;
    }
    for part in text
        .unwrap_or_default()
        .split(separators)
        .filter(|p| !p.is_empty())
    {
        let token = part.trim();
        if !is_ignorable(Some(token)) && !result.iter().any(|r| r.eq_ignore_ascii_case(token)) {
            result.push(token.to_string());
        }
    }
    result
}

#[cfg(test)]
mod basics {
    use super::*;

    #[test]
    fn ignorable_values() {
        for ignorable in [
            None,
            Some(""),
            Some("   "),
            Some("-"),
            Some("n/a"),
            Some("N/A"),
            Some("All"),
        ] {
            assert!(is_ignorable(ignorable), "{ignorable:?}");
        }
        assert!(!is_ignorable(Some("USA")));
        assert!(!is_ignorable(Some("1.00")));
    }
}
