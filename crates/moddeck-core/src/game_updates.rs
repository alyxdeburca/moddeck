//! PS3 game update parsing and `TitlePatch` XML data models.
//!
//! Pure parsing of the Sony PS3 "title patch" XML (the text of
//! `<titleid>-ver.xml`) into display rows. This module never downloads
//! anything: the caller fetches the XML text and passes it in.

use serde::{Deserialize, Serialize};

/// One row of the PS3 game updates list.
#[derive(Debug, Clone, PartialEq, Eq)]
pub struct GameUpdateRow {
    pub url: String,
    pub sha1: String,
    pub file_name: String,
    pub version: String,
    /// Size text, already formatted for display.
    pub size: String,
    pub min_firmware: String,
}

/// Port of the `TitlePatch` XML model (`titlepatch` root element).
#[derive(Debug, Clone, Serialize, Deserialize, PartialEq)]
#[serde(rename = "titlepatch")]
pub struct TitlePatch {
    #[serde(rename = "tag")]
    pub tag: Option<Tag>,
    #[serde(rename = "@status")]
    pub status: Option<String>,
    #[serde(rename = "@titleid")]
    pub titleid: Option<String>,
}

/// Port of the `Tag` element.
#[derive(Debug, Clone, Serialize, Deserialize, PartialEq)]
pub struct Tag {
    #[serde(rename = "package", default)]
    pub package: Vec<Package>,
}

/// Port of the `Package` element (attributes; optional `paramsfo` child).
#[derive(Debug, Clone, Serialize, Deserialize, PartialEq)]
#[serde(rename = "package")]
pub struct Package {
    #[serde(rename = "@version")]
    pub version: Option<String>,
    #[serde(rename = "@size")]
    pub size: Option<String>,
    #[serde(rename = "@sha1sum")]
    pub sha1sum: Option<String>,
    #[serde(rename = "@url")]
    pub url: Option<String>,
    #[serde(rename = "@ps3_system_ver")]
    pub ps3_system_ver: Option<String>,
    #[serde(rename = "paramsfo")]
    pub paramsfo: Option<Paramsfo>,
}

/// Port of the `paramsfo` element.
#[derive(Debug, Clone, Serialize, Deserialize, PartialEq)]
#[serde(rename = "paramsfo")]
pub struct Paramsfo {
    #[serde(rename = "TITLE")]
    pub title: Option<String>,
}

/// Address of the update list for a title id. Only builds the string; does
/// not connect.
pub fn get_update_list_url(title_id: &str) -> Result<String, UnsafeTitleId> {
    let id = title_id.trim();
    if id.is_empty() {
        return Err(UnsafeTitleId);
    }
    Ok(format!(
        "https://a0.ww.np.dl.playstation.net/tpl/np/{id}/{id}-ver.xml"
    ))
}

/// Marker error for an empty title id (the C# throws `ArgumentException`).
#[derive(Debug, Clone, Copy, PartialEq, Eq)]
pub struct UnsafeTitleId;

/// Parse the XML text into the shared `TitlePatch` model. Returns `None` when
/// the text is empty or is not a valid titlepatch document (the old code threw
/// and the form showed "invalid title id").
pub fn try_parse(xml: &str) -> Option<TitlePatch> {
    if xml.trim().is_empty() {
        return None;
    }

    // Hardened like the C# XmlReaderSettings: no DTDs, no resolver, size cap.
    if xml.len() > 2_000_000 {
        return None;
    }

    let mut reader = quick_xml::Reader::from_str(xml);
    let mut buf = Vec::new();
    let mut patch: Option<TitlePatch> = None;
    let mut current_package: Option<Package> = None;
    let mut in_paramsfo = false;
    let mut title_text = String::new();

    loop {
        match reader.read_event_into(&mut buf) {
            Ok(quick_xml::events::Event::Start(ref e)) => {
                let name = e.name().as_ref().to_ascii_lowercase();
                match name.as_slice() {
                    b"titlepatch" => {
                        patch = Some(TitlePatch {
                            tag: None,
                            status: attr_of(e, "status"),
                            titleid: attr_of(e, "titleid"),
                        });
                    }
                    b"tag" => {
                        if let Some(p) = patch.as_mut() {
                            p.tag.get_or_insert(Tag {
                                package: Vec::new(),
                            });
                        }
                    }
                    b"package" => {
                        current_package = Some(Package {
                            version: attr_of(e, "version"),
                            size: attr_of(e, "size"),
                            sha1sum: attr_of(e, "sha1sum"),
                            url: attr_of(e, "url"),
                            ps3_system_ver: attr_of(e, "ps3_system_ver"),
                            paramsfo: None,
                        });
                    }
                    b"paramsfo" => {
                        in_paramsfo = true;
                        title_text.clear();
                    }
                    _ => {}
                }
            }
            Ok(quick_xml::events::Event::Empty(ref e)) => {
                let name = e.name().as_ref().to_ascii_lowercase();
                if name.as_slice() == b"titlepatch" && patch.is_none() {
                    patch = Some(TitlePatch {
                        tag: None,
                        status: attr_of(e, "status"),
                        titleid: attr_of(e, "titleid"),
                    });
                }
                if name.as_slice() == b"package"
                    && let Some(p) = patch.as_mut()
                {
                    p.tag
                        .get_or_insert(Tag {
                            package: Vec::new(),
                        })
                        .package
                        .push(Package {
                            version: attr_of(e, "version"),
                            size: attr_of(e, "size"),
                            sha1sum: attr_of(e, "sha1sum"),
                            url: attr_of(e, "url"),
                            ps3_system_ver: attr_of(e, "ps3_system_ver"),
                            paramsfo: None,
                        });
                }
            }
            Ok(quick_xml::events::Event::Text(ref t)) => {
                if in_paramsfo && let Ok(text) = t.xml_content() {
                    title_text.push_str(&text);
                }
            }
            Ok(quick_xml::events::Event::End(ref e)) => {
                let name = e.name().as_ref().to_ascii_lowercase();
                match name.as_slice() {
                    b"paramsfo" => {
                        if let Some(package) = current_package.as_mut() {
                            package.paramsfo = Some(Paramsfo {
                                title: if title_text.is_empty() {
                                    None
                                } else {
                                    Some(title_text.clone())
                                },
                            });
                        }
                        in_paramsfo = false;
                    }
                    b"package" => {
                        if let (Some(p), Some(package)) = (patch.as_mut(), current_package.take()) {
                            p.tag
                                .get_or_insert(Tag {
                                    package: Vec::new(),
                                })
                                .package
                                .push(package);
                        }
                    }
                    _ => {}
                }
            }
            Ok(quick_xml::events::Event::Eof) => break,
            Err(_) => return None,
            _ => {}
        }
        buf.clear();
    }

    patch
}

fn attr_of(e: &quick_xml::events::BytesStart<'_>, key: &str) -> Option<String> {
    e.attributes()
        .flatten()
        .find(|a| a.key.as_ref().eq_ignore_ascii_case(key.as_bytes()))
        .and_then(|a| a.unescape_value().ok())
        .map(|v| v.into_owned())
}

/// Game title for the label: the title of the newest package, with any "(...)"
/// removed, trimmed, and the UTF-8 mojibake for the registered sign repaired.
/// `None` when no title is present.
pub fn get_clean_title(patch: &TitlePatch) -> Option<String> {
    let packages = get_packages(patch);
    let last = packages.last()?;
    Some(clean_title(last.paramsfo.as_ref()?.title.as_deref()?))
}

/// Removes any "(...)", trims, and repairs the mojibake for the registered
/// sign (the server text can show U+00AE as UTF-8 read as Latin-1: U+00C2
/// U+00AE).
pub fn clean_title(raw_title: &str) -> String {
    let no_brackets = remove_parens(raw_title);
    no_brackets.replace("\u{C2}\u{AE}", "\u{AE}")
}

fn remove_parens(text: &str) -> String {
    // Regex \(.*?\) — non-greedy, dot means any char but newline here; the C#
    // regex '.' excludes \n. Simple scan implementation.
    let mut out = String::with_capacity(text.len());
    let mut depth = false;
    for c in text.chars() {
        match c {
            '(' => {
                depth = true;
            }
            ')' => {
                depth = false;
            }
            _ if !depth => out.push(c),
            _ => {}
        }
    }
    out.trim().to_string()
}

/// Update rows, newest first (the XML lists oldest first; the old form
/// reversed it in place). `format_size` turns a byte count into display text;
/// `None` shows "N bytes". Does not modify the patch.
pub fn to_rows(
    patch: &TitlePatch,
    format_size: Option<&dyn Fn(i64) -> String>,
) -> Vec<GameUpdateRow> {
    let packages = get_packages(patch);
    let mut rows = Vec::new();
    for update in packages.iter().rev() {
        rows.push(GameUpdateRow {
            url: update.url.clone().unwrap_or_default(),
            sha1: update.sha1sum.clone().unwrap_or_default(),
            file_name: file_name_from_url(update.url.as_deref().unwrap_or_default()),
            version: trim_leading_zeros(update.version.as_deref().unwrap_or_default()),
            size: format_size_text(update.size.as_deref(), format_size),
            min_firmware: min_firmware(update.ps3_system_ver.as_deref()),
        });
    }
    rows
}

/// Minimum firmware text. The XML carries values like "04.8800": leading zeros
/// are dropped and the last 3 characters of the original length are cut off,
/// which gives "4.88". Never throws.
pub fn min_firmware(ps3_system_ver: Option<&str>) -> String {
    let Some(ver) = ps3_system_ver.filter(|v| !v.is_empty()) else {
        return String::new();
    };
    // Count in characters, never bytes: a non-ASCII value from the remote XML
    // must not panic on a mid-character byte index.
    let trimmed = ver.trim_start_matches('0');
    let count = trimmed
        .chars()
        .count()
        .min(ver.chars().count().saturating_sub(3));
    trimmed.chars().take(count).collect()
}

/// File name part of a URL, without the query string. Empty if the URL is
/// missing or not absolute.
pub fn file_name_from_url(url: &str) -> String {
    let Ok(rest) = url::strip_scheme_and_host(url) else {
        return String::new();
    };
    let path = rest.split('?').next().unwrap_or("");
    path_get_file_name(path)
}

// small local URL helpers (the full URL crate stays out of the core)
mod url {
    /// Splits "scheme://host/path" into "/path" — empty/None when not absolute.
    pub fn strip_scheme_and_host(url: &str) -> Result<String, ()> {
        let (scheme, rest) = url.split_once("://").ok_or(())?;
        if scheme.is_empty() {
            return Err(());
        }
        match rest.find('/') {
            Some(i) => Ok(rest[i..].to_string()),
            None => Ok(String::new()),
        }
    }
}

use crate::rules::backup_planner::path_get_file_name;

pub fn trim_leading_zeros(version: &str) -> String {
    version.trim_start_matches('0').to_string()
}

fn format_size_text(
    size_text: Option<&str>,
    format_size: Option<&dyn Fn(i64) -> String>,
) -> String {
    let Some(size_text) = size_text else {
        return String::new();
    };
    match size_text.parse::<i64>() {
        Ok(bytes) => match format_size {
            Some(format) => format(bytes),
            None => format!("{bytes} bytes"),
        },
        // Not a number: show what the server sent rather than throw.
        Err(_) => size_text.to_string(),
    }
}

fn get_packages(patch: &TitlePatch) -> &[Package] {
    static EMPTY: [Package; 0] = [];
    match &patch.tag {
        Some(tag) => &tag.package,
        None => &EMPTY,
    }
}
