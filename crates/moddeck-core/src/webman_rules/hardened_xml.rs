//! Hardened remote-XML settings (Rust port of
//! `src/ModDeck Mono/Services/HardenedXmlSettings.cs`, the hardened entry of
//! `Services/GameUpdateParser.TryParse`, and the hardened-parse slice of
//! `Services/Adapters/NewsFeedLoader.cs`).
//!
//! DTDs are refused, so no entity is declared or expanded; nothing is
//! fetched; the character limit stops an oversized document, or a large
//! entity expansion, from using unbounded memory. The shared `TitlePatch`
//! parse itself lives in `crate::game_updates` (owned by another slice, not
//! edited here) — this module adds the hardened wrapper the SelfCheck family
//! `HardenedXmlChecks` exercises, plus a minimal news-feed parse for the
//! news cases of that family.

use crate::game_updates::{TitlePatch, try_parse};

/// Character limit for remote XML documents (the PSN title patch and the news
/// feed). A proposed value: the real file sizes were not measured.
pub const REMOTE_MAX_CHARACTERS: i64 = 2_000_000;

/// Upper bound for the title patch (the titleid-ver.xml text), in characters.
pub const TITLE_PATCH_MAX_CHARACTERS: i64 = REMOTE_MAX_CHARACTERS;

/// Port of `HardenedXmlSettings.Create`: settings that refuse DTDs, have no
/// resolver, and stop reading after `max_characters` characters. `Err` when
/// the limit is not positive (the C# throws `ArgumentOutOfRangeException`).
pub fn create(max_characters: i64) -> Result<HardenedXmlSettings, String> {
    if max_characters <= 0 {
        return Err("The character limit must be positive.".to_string());
    }

    Ok(HardenedXmlSettings {
        max_characters,
        dtd_prohibited: true,
        resolver: None,
    })
}

/// Port of the `XmlReaderSettings` members the checks read.
#[derive(Debug, Clone, Copy, PartialEq, Eq)]
pub struct HardenedXmlSettings {
    /// `MaxCharactersInDocument` and `MaxCharactersFromEntities`.
    pub max_characters: i64,
    /// `DtdProcessing.Prohibit`.
    pub dtd_prohibited: bool,
    /// `XmlResolver` — always null, so nothing can be fetched.
    pub resolver: Option<()>,
}

/// Whether the reader refuses `text`, as `XmlReader.Create(settings).Read()`
/// to the end would: the reason (an `XmlException` message in the C#) when
/// the text is refused, `None` when it reads cleanly. Only the two refusals
/// the settings cause are modelled (a DTD, and an oversized document);
/// well-formedness is left to the parsers below.
pub fn read_all_error(text: &str, settings: &HardenedXmlSettings) -> Option<String> {
    if settings.dtd_prohibited && has_doctype(text) {
        return Some("DTD is prohibited.".to_string());
    }

    if text.len() as i64 > settings.max_characters {
        return Some("The maximum character limit was exceeded.".to_string());
    }

    None
}

/// Case-insensitive `<!DOCTYPE` search, as `DtdProcessing.Prohibit` refuses
/// any DTD whatever its case.
fn has_doctype(text: &str) -> bool {
    let lower = text.to_ascii_lowercase();
    lower.contains("<!doctype")
}

/// The hardened title-patch parse (port of `GameUpdateParser.TryParse`):
/// `None` for empty text, for a document with a DOCTYPE (refused before any
/// entity is looked up), for a document over the character limit, and for
/// text that is not a valid titlepatch document.
///
/// The underlying parse is [`crate::game_updates::try_parse`]; it is reused
/// unchanged because that file belongs to another porting slice.
pub fn try_parse_hardened(xml: &str) -> Option<TitlePatch> {
    if xml.trim().is_empty() {
        return None;
    }

    let Ok(settings) = create(TITLE_PATCH_MAX_CHARACTERS) else {
        return None;
    };

    if read_all_error(xml.trim(), &settings).is_some() {
        return None;
    }

    try_parse(xml)
}

// ---- news feed (hardened slice of NewsFeedLoader) --------------------------

/// The declared news body limit (5 MB), refused before it is read.
pub const MAX_NEWS_BYTES: usize = 5 * 1024 * 1024;

/// One item of the news feed.
#[derive(Debug, Clone, PartialEq, Eq)]
pub struct NewsEntry {
    pub title: Option<String>,
    pub description: Option<String>,
    /// Unix seconds of `pubDate`, or `None` — the C# `DateTime.MinValue`
    /// ("no date") case.
    pub published: Option<i64>,
}

/// Why a news feed was refused or failed to load.
#[derive(Debug, Clone, Copy, PartialEq, Eq)]
pub enum NewsError {
    /// A feed with a DOCTYPE is refused by the parser (no entity is fetched),
    /// so the load fails cleanly (the C# throws `XmlException`).
    Refused,
    /// The body is not well-formed XML.
    Malformed,
    /// A declared body over [`MAX_NEWS_BYTES`] is refused before it is read
    /// (the C# throws `InvalidDataException`).
    Oversize,
}

/// The body-size cap (`ReadCappedAsync`): a body over [`MAX_NEWS_BYTES`] is
/// refused before it is read.
pub fn read_capped(body: &[u8]) -> Result<(), NewsError> {
    if body.len() > MAX_NEWS_BYTES {
        return Err(NewsError::Oversize);
    }
    Ok(())
}

/// Parses a news feed. A feed with a DOCTYPE is refused (`NewsError::Refused`);
/// a missing `pubDate` gives `published: None` ("no date"), not an exception
/// and not a made-up date.
pub fn parse_news(xml: &str) -> Result<Vec<NewsEntry>, NewsError> {
    if has_doctype(xml) {
        return Err(NewsError::Refused);
    }

    let mut reader = quick_xml::Reader::from_str(xml);
    let mut entries = Vec::new();
    let mut buf = Vec::new();
    let mut current: Option<(Option<String>, Option<String>, Option<String>)> = None;
    let mut text_target = 0; // 0 none, 1 title, 2 description
    let mut text = String::new();

    loop {
        match reader.read_event_into(&mut buf) {
            Ok(quick_xml::events::Event::Start(ref e)) => match e.name().as_ref() {
                b"item" => current = Some((None, None, None)),
                b"title" if current.is_some() => {
                    text_target = 1;
                    text.clear();
                }
                b"description" if current.is_some() => {
                    text_target = 2;
                    text.clear();
                }
                b"pubDate" if current.is_some() => {
                    text_target = 3;
                    text.clear();
                }
                _ => {}
            },
            Ok(quick_xml::events::Event::Text(ref t)) => {
                if text_target != 0
                    && let Ok(decoded) = t.xml_content()
                {
                    text.push_str(&decoded);
                }
            }
            Ok(quick_xml::events::Event::End(ref e)) => {
                if let Some(item) = current.as_mut() {
                    match e.name().as_ref() {
                        b"title" => item.0 = Some(text.clone()),
                        b"description" => item.1 = Some(text.clone()),
                        b"pubDate" => item.2 = Some(text.clone()),
                        _ => {}
                    }
                }
                let closed_item = e.name().as_ref() == b"item";
                if closed_item && let Some((title, description, published)) = current.take() {
                    entries.push(NewsEntry {
                        title,
                        description,
                        published: published.as_deref().and_then(parse_rfc2822),
                    });
                }
                text_target = 0;
            }
            Ok(quick_xml::events::Event::Eof) => break,
            Err(_) => return Err(NewsError::Malformed),
            _ => {}
        }
        buf.clear();
    }

    Ok(entries)
}

/// RFC-822 date from a `pubDate`, in unix seconds; unparseable dates are "no
/// date", like the C# date parse failing.
fn parse_rfc2822(value: &str) -> Option<i64> {
    let zoned = jiff::fmt::rfc2822::parse(value.trim()).ok()?;
    Some(zoned.timestamp().as_second())
}
