//! Localization (check-for-check port of `src/ModDeck Mono/Localization/`):
//! [`LanguageCatalog`], the resx reader ([`ResxLanguageLoader`], [`ResxTextResolver`]),
//! the global text lookup ([`ResourceText`], [`DialogText`], [`AliasedText`],
//! [`MessageTextSanitizer`]) and the start-up language install ([`LanguageStartup`]).
//!
//! The WinForms pieces (WinForms controls, the legacy `ResourceManager` class) have
//! no direct Rust equivalent: the legacy manager is modelled as the [`LegacyResources`]
//! trait, and the C# regexes for HTML flattening are hand-rolled scanners (no `regex`
//! crate in this workspace). Their outputs are pinned by the same SelfCheck families
//! the C# code has.

use std::collections::HashMap;
use std::sync::{LazyLock, Mutex};

pub mod english_key_table;
pub mod key_aliases;

use english_key_table::{CODE_FALLBACK_ONLY, DEFINED_IN_EN_US};
use key_aliases::{ENGLISH_TEXT, MISSING_IN, TARGETS};

/// The language every other language falls back to (C# `LanguageCatalog.DefaultCulture`).
pub const DEFAULT_CULTURE: &str = "en_US";

/// The name saved for the default language (C# `LanguageCatalog.DefaultName`).
pub const DEFAULT_NAME: &str = "English";

/// The resx language names shipped in the DevExpress Languages folder
/// (C# `ResxLanguageLoader.SupportedCultures`).
pub const SUPPORTED_CULTURES: [&str; 6] = ["en_US", "es_ES", "pt_BR", "ro_RO", "sv_SE", "tr_TR"];

// -------------------------------------------------------------------------------------------------------------
// LanguageCatalog
// -------------------------------------------------------------------------------------------------------------

/// The languages the old app offers: `(display name, resx culture)`, in the old combo's
/// order (Forms/Windows/MainWindow.cs:4637-4645, SettingsPage.cs:29-36). The old map has
/// a commented-out "Portugues" (pt_PT) entry; it is not offered here either.
const CATALOG: [(&str, &str); 6] = [
    ("English", "en_US"),
    ("Espa\u{00f1}ol", "es_ES"),
    ("Portugu\u{00ea}s (Brasil)", "pt_BR"),
    ("Rom\u{00e2}n\u{0103}", "ro_RO"),
    ("Svenska", "sv_SE"),
    ("T\u{00fc}rk\u{00e7}e", "tr_TR"),
];

/// The display names, in the old combo's order (C# `LanguageCatalog.DisplayNames`).
pub fn display_names() -> Vec<&'static str> {
    CATALOG.iter().map(|(name, _)| *name).collect()
}

/// True when the text is exactly one of the display names the old app saves.
pub fn is_supported_name(name: Option<&str>) -> bool {
    culture_for_name(name).is_some()
}

/// The resx culture for an exact display name ("Español" gives "es_ES"), or `None` when
/// the name is not one of the six. Surrounding white space is ignored; the comparison is
/// otherwise exact, as in the old GetLanguageResource.
pub fn culture_for_name(name: Option<&str>) -> Option<&'static str> {
    let name = name?;
    if name.trim().is_empty() {
        return None;
    }
    let trimmed = name.trim();
    CATALOG
        .iter()
        .find(|(display, _)| *display == trimmed)
        .map(|(_, culture)| *culture)
}

/// The resx culture to load for a saved value. A display name maps through
/// [`culture_for_name`]. A resx code ("es_ES", "es-ES", "es") maps through
/// [`normalize_culture`]. `None`, empty or unknown input gives [`DEFAULT_CULTURE`],
/// so the result is always one of the six culture names.
pub fn culture_for(saved_value: Option<&str>) -> String {
    match saved_value {
        None => DEFAULT_CULTURE.to_string(),
        Some(value) if value.trim().is_empty() => DEFAULT_CULTURE.to_string(),
        Some(value) => match culture_for_name(Some(value)) {
            Some(culture) => culture.to_string(),
            None => normalize_culture(Some(value)),
        },
    }
}

/// The display name for a resx culture, or [`DEFAULT_NAME`] when the culture is not one
/// of the six (C# `LanguageCatalog.NameForCulture`).
pub fn name_for_culture(culture: &str) -> &'static str {
    CATALOG
        .iter()
        .find(|(_, resx)| *resx == culture)
        .map(|(name, _)| *name)
        .unwrap_or(DEFAULT_NAME)
}

// -------------------------------------------------------------------------------------------------------------
// ResxLanguageLoader
// -------------------------------------------------------------------------------------------------------------

/// Maps "es-ES", "es_es", "es" and similar to a name in [`SUPPORTED_CULTURES`]. A bare
/// language code picks the first supported language that starts with it. `None`, empty
/// or unknown input gives [`DEFAULT_CULTURE`] (C# `ResxLanguageLoader.NormalizeCulture`).
pub fn normalize_culture(culture: Option<&str>) -> String {
    let Some(culture) = culture else {
        return DEFAULT_CULTURE.to_string();
    };
    if culture.trim().is_empty() {
        return DEFAULT_CULTURE.to_string();
    }
    let code = culture.trim().replace('-', "_");
    for supported in SUPPORTED_CULTURES {
        if supported.eq_ignore_ascii_case(&code) {
            return supported.to_string();
        }
    }

    let language = match code.find('_') {
        Some(index) if index > 0 => &code[..index],
        _ => code.as_str(),
    };
    for supported in SUPPORTED_CULTURES {
        if supported
            .to_ascii_lowercase()
            .starts_with(&format!("{}_", language.to_ascii_lowercase()))
        {
            return supported.to_string();
        }
    }

    DEFAULT_CULTURE.to_string()
}

/// Reads one .resx file. Missing or unreadable file: empty dictionary. The second value
/// is `None` on success, otherwise says why the result is empty
/// (C# `ResxLanguageLoader.LoadFile`).
pub fn load_file(path: &str) -> (HashMap<String, String>, Option<String>) {
    if path.trim().is_empty() {
        return (HashMap::new(), Some("No resx path given.".to_string()));
    }

    match std::fs::metadata(path) {
        Err(error) if error.kind() == std::io::ErrorKind::NotFound => {
            (HashMap::new(), Some(format!("Resx file not found: {path}")))
        }
        Err(error) => (
            HashMap::new(),
            Some(format!("Cannot read resx file {path}: {error}")),
        ),
        Ok(_) => match std::fs::read(path) {
            Err(error) => (
                HashMap::new(),
                Some(format!("Cannot read resx file {path}: {error}")),
            ),
            Ok(bytes) => {
                let (values, problem) = load_stream(&bytes);
                let problem = problem.map(|text| format!("{path}: {text}"));
                (values, problem)
            }
        },
    }
}

/// Reads {directory}/{culture}.resx. The culture is normalised first
/// (C# `ResxLanguageLoader.LoadCulture`).
pub fn load_culture(
    directory: Option<&str>,
    culture: &str,
) -> (HashMap<String, String>, Option<String>) {
    let name = normalize_culture(Some(culture));
    let Some(directory) = directory else {
        return (
            HashMap::new(),
            Some(format!("No resx directory given ({name}).")),
        );
    };

    // Exact name first; on a case-sensitive file system also accept "en_us.resx"
    // (C# FindFile).
    let exact = format!("{directory}/{name}.resx");
    if !std::path::Path::new(&exact).exists()
        && let Ok(entries) = std::fs::read_dir(directory)
    {
        for entry in entries.flatten() {
            let file_name = entry.file_name();
            let file_name = file_name.to_string_lossy();
            if file_name.eq_ignore_ascii_case(&format!("{name}.resx")) {
                return load_file(&entry.path().to_string_lossy());
            }
        }
    }
    load_file(&exact)
}

/// Reads every [`SUPPORTED_CULTURES`] file found in the directory. One entry per
/// supported culture; a language whose file is missing or broken maps to an empty
/// dictionary (C# `ResxLanguageLoader.LoadDirectory`).
pub fn load_directory(
    directory: Option<&str>,
) -> (HashMap<String, HashMap<String, String>>, Vec<String>) {
    let mut result = HashMap::new();
    let mut problems = Vec::new();
    for culture in SUPPORTED_CULTURES {
        let (values, problem) = load_culture(directory, culture);
        result.insert(culture.to_string(), values);
        if let Some(problem) = problem {
            problems.push(problem);
        }
    }
    (result, problems)
}

/// Resolves an XML entity reference name (`amp`, `lt`, `#65`, `#x42`) to its
/// replacement text. Predefined XML entities resolve as in `DtdProcessing.
/// Prohibit`; numeric character references decode to their character; anything
/// else (custom DTD entities) is refused.
fn resolve_entity(name: &str) -> Option<String> {
    if let Some(resolved) = quick_xml::escape::resolve_predefined_entity(name) {
        return Some(resolved.to_string());
    }
    let code = if let Some(hex) = name.strip_prefix("#x").or_else(|| name.strip_prefix("#X")) {
        u32::from_str_radix(hex, 16).ok()
    } else {
        name.strip_prefix('#')
            .and_then(|decimal| decimal.parse::<u32>().ok())
    }?;
    char::from_u32(code).map(|c| c.to_string())
}

/// Reads .resx XML from bytes. Broken XML: empty dictionary and a problem string
/// (C# `ResxLanguageLoader.LoadStream`).
///
/// Only `<data name="KEY"><value>...</value></data>` string entries are read. A `data`
/// element with a `type` or `mimetype` attribute (icons, bitmaps, serialized objects)
/// is skipped, `metadata` is never looked at, and an entry with an empty value is
/// skipped. If a name appears twice the last one wins. DTDs are refused, as
/// `DtdProcessing.Prohibit` did.
pub fn load_stream(bytes: &[u8]) -> (HashMap<String, String>, Option<String>) {
    let empty = || (HashMap::new(), Some("No resx stream given.".to_string()));
    if bytes.is_empty() {
        // The C# overload receives a null stream; an empty byte slice is the closest
        // thing and is refused the same way.
        return empty();
    }

    let mut reader = quick_xml::Reader::from_reader(bytes);
    let mut values: HashMap<String, String> = HashMap::new();
    let mut data_name: Option<String> = None;
    let mut data_typed = false;
    let mut value_buffer = String::new();
    // Tracks whether text belongs to a `<value>` element. Without it,
    // pretty-printed whitespace between elements — and `<comment>` text —
    // would be merged into every value (the parser corrupted all six
    // embedded resx files this way).
    let mut in_value = false;
    let mut problem: Option<String> = None;

    loop {
        let event = match reader.read_event() {
            Ok(event) => event,
            Err(error) => {
                problem = Some(format!("Cannot parse resx XML: {error}"));
                break;
            }
        };

        use quick_xml::events::Event;
        match event {
            Event::DocType(_) => {
                problem = Some(
                    "Cannot parse resx XML: DTD is not allowed (DtdProcessing.Prohibit)."
                        .to_string(),
                );
                break;
            }
            Event::Start(element) => {
                let name = local_name(&element);
                match name.as_str() {
                    "data" => {
                        data_name = attribute(&element, "name");
                        data_typed = attribute(&element, "type").is_some()
                            || attribute(&element, "mimetype").is_some();
                        value_buffer.clear();
                        in_value = false;
                    }
                    "value" if data_name.is_some() => {
                        in_value = true; // start collecting
                    }
                    _ => {}
                }
            }
            Event::Empty(element) => {
                let name = local_name(&element);
                if name == "data" {
                    // A self-closing data element has no value child: skipped, as an
                    // entry with an empty value is.
                    data_name = None;
                    data_typed = false;
                    value_buffer.clear();
                    in_value = false;
                } else if name == "value" && data_name.is_some() {
                    // `<value/>`: the value is empty, the entry is skipped at the end.
                    value_buffer.clear();
                    in_value = false;
                }
            }
            Event::Text(text) => {
                if in_value {
                    match text.decode() {
                        Ok(decoded) => value_buffer.push_str(&decoded),
                        Err(error) => {
                            problem = Some(format!("Cannot parse resx XML: {error}"));
                            break;
                        }
                    }
                }
            }
            Event::GeneralRef(reference) => {
                // The reader splits `&amp;`, `&#65;`, `&#x42;` … into their own
                // events; dropping them silently deleted `<`, `&`, `>` and
                // friends from every localized value that contained entities.
                if in_value {
                    match reference.decode() {
                        Ok(name) => match resolve_entity(&name) {
                            Some(resolved) => value_buffer.push_str(&resolved),
                            None => {
                                problem = Some(format!(
                                    "Cannot parse resx XML: unrecognized entity '&{name};'."
                                ));
                                break;
                            }
                        },
                        Err(error) => {
                            problem = Some(format!("Cannot parse resx XML: {error}"));
                            break;
                        }
                    }
                }
            }
            Event::CData(text) => {
                if in_value {
                    value_buffer.push_str(&String::from_utf8_lossy(text.as_ref()));
                }
            }
            Event::End(element) => {
                let name = String::from_utf8_lossy(element.name().as_ref()).to_string();
                if name == "value" && in_value {
                    in_value = false;
                } else if name == "data" {
                    if let Some(key) = data_name.take()
                        && !data_typed
                        && !key.is_empty()
                        && !value_buffer.is_empty()
                    {
                        // The last duplicate wins.
                        values.insert(key, value_buffer.clone());
                    }
                    data_typed = false;
                    value_buffer.clear();
                    in_value = false;
                }
            }
            Event::Eof => break,
            _ => {}
        }
    }

    match problem {
        Some(problem) => (HashMap::new(), Some(problem)),
        None => (values, None),
    }
}

/// The element name without a namespace prefix (`data`, not `x:data`).
fn local_name(element: &quick_xml::events::BytesStart<'_>) -> String {
    let name = String::from_utf8_lossy(element.name().as_ref()).to_string();
    match name.split_once(':') {
        Some((_, local)) => local.to_string(),
        None => name,
    }
}

fn attribute(element: &quick_xml::events::BytesStart<'_>, key: &str) -> Option<String> {
    element
        .attributes()
        .flatten()
        .find(|a| a.key.as_ref() == key.as_bytes())
        .and_then(|a| a.unescape_value().ok().map(|v| v.into_owned()))
}

// -------------------------------------------------------------------------------------------------------------
// ResxTextResolver
// -------------------------------------------------------------------------------------------------------------

/// Text for a culture code and a key or a Mono short key, read from a directory of .resx
/// files. Languages are read on first use and kept. Never panics and never returns an
/// empty string for a known key (Rust port of the C# `ResxTextResolver`).
///
/// Order for [`ResxTextResolver::resolve`], where "target" is the .resx key a short key
/// is an alias for ([`target_key`]), or the key itself when it is not an alias:
///   1. the culture's .resx under the key, then under the target;
///   2. the en_US .resx under the key, then under the target;
///   3. [`key_aliases::ENGLISH_TEXT`] under the target;
///   4. [`english_key_table::DEFINED_IN_EN_US`], then
///      [`english_key_table::CODE_FALLBACK_ONLY`], under the key, then the target;
///   5. the key as given.
///
/// The text is then passed through [`MessageTextSanitizer::to_plain_text`] (anchors
/// become "text (url)", other tags are dropped; text without a "<" is returned
/// unchanged). Use [`ResxTextResolver::resolve_raw`] for the raw text.
pub struct ResxTextResolver {
    directory: Option<String>,
    loaded: Mutex<HashMap<String, HashMap<String, String>>>,
    problems: Mutex<Vec<String>>,
}

impl ResxTextResolver {
    /// The directory is not touched until the first lookup. It may be `None` or
    /// missing; then only the built-in English is used.
    pub fn new(directory: Option<String>) -> Self {
        Self {
            directory,
            loaded: Mutex::new(HashMap::new()),
            problems: Mutex::new(Vec::new()),
        }
    }

    /// Why a language could not be read (one line per language, reported once). Empty
    /// when all went well so far.
    pub fn problems(&self) -> Vec<String> {
        self.problems.lock().unwrap().clone()
    }

    /// Plain text for the key in the culture. See the type docs.
    pub fn resolve(&self, culture: &str, key_or_alias: &str) -> String {
        self.resolve_raw(culture, key_or_alias, true)
    }

    /// As [`ResxTextResolver::resolve`]; `plain_text` false returns the text with its
    /// HTML and placeholders as stored.
    pub fn resolve_raw(&self, culture: &str, key_or_alias: &str, plain_text: bool) -> String {
        if key_or_alias.is_empty() {
            return String::new();
        }

        let text = match self.find_text(culture, key_or_alias) {
            Some(text) => text,
            None => key_or_alias.to_string(),
        };
        if plain_text {
            MessageTextSanitizer::to_plain_text(&text)
        } else {
            text
        }
    }

    /// True when the key (or its alias target) has text from a .resx or the built-in
    /// English, i.e. [`ResxTextResolver::resolve`] would not return the key itself.
    pub fn contains(&self, culture: &str, key_or_alias: &str) -> bool {
        !key_or_alias.is_empty() && self.find_text(culture, key_or_alias).is_some()
    }

    /// The language's .resx text laid over the en_US text, both under their .resx keys,
    /// ready for [`set_dictionary`]. Raw text, no sanitising. A new dictionary on every
    /// call.
    pub fn build_dictionary(&self, culture: &str) -> HashMap<String, String> {
        let mut result: HashMap<String, String> = HashMap::new();
        let name = normalize_culture(Some(culture));
        for (key, value) in self.get_language(DEFAULT_CULTURE) {
            result.insert(key.clone(), value.clone());
        }

        if name != DEFAULT_CULTURE {
            for (key, value) in self.get_language(&name) {
                result.insert(key.clone(), value.clone());
            }
        }

        result
    }

    fn find_text(&self, culture: &str, key: &str) -> Option<String> {
        let target = target_key(key);
        let name = normalize_culture(Some(culture));

        // 1. the culture's .resx, then (when it is not en_US) 2. the en_US .resx, each
        // under the key and then under the target.
        let mut lookups = vec![name.clone()];
        if name != DEFAULT_CULTURE {
            lookups.push(DEFAULT_CULTURE.to_string());
        }
        for lookup in lookups {
            let values = self.get_language(&lookup);
            let value = values
                .get(key)
                .filter(|value| !value.is_empty())
                .or_else(|| values.get(target).filter(|value| !value.is_empty()));
            if let Some(value) = value {
                return Some(value.clone());
            }
        }

        // 3. the built-in en_US text of the alias target.
        if let Some((_, text)) = ENGLISH_TEXT
            .iter()
            .find(|(alias_target, _)| *alias_target == target)
            && !text.is_empty()
        {
            return Some(text.to_string());
        }

        // 4. the generated English tables, under the key and then the target.
        if let Some(value) = table_lookup(DEFINED_IN_EN_US, key, target) {
            return Some(value.to_string());
        }
        if let Some(value) = table_lookup(CODE_FALLBACK_ONLY, key, target) {
            return Some(value.to_string());
        }

        // 5. no text anywhere: the caller gets the key back.
        None
    }

    fn get_language(&self, name: &str) -> HashMap<String, String> {
        let mut loaded = self.loaded.lock().unwrap();
        if let Some(values) = loaded.get(name) {
            return values.clone();
        }

        let (values, problem) = load_culture(self.directory.as_deref(), name);
        loaded.insert(name.to_string(), values);
        if let Some(problem) = problem {
            self.problems.lock().unwrap().push(problem);
        }
        loaded.get(name).cloned().unwrap_or_default()
    }
}

fn non_empty(value: &String) -> Option<&String> {
    if value.is_empty() { None } else { Some(value) }
}

fn table_lookup<'a>(source: &[(&'a str, &'a str)], key: &str, target: &str) -> Option<&'a str> {
    let found = |needle: &str| {
        source
            .iter()
            .find(|(name, _)| *name == needle)
            .map(|(_, value)| *value)
            .filter(|value| !value.is_empty())
    };
    found(key).or_else(|| found(target))
}

// -------------------------------------------------------------------------------------------------------------
// ResourceText
// -------------------------------------------------------------------------------------------------------------

/// The installed language dictionary (copy on write, as in C# `ResourceText`).
static DICTIONARY: LazyLock<Mutex<HashMap<String, String>>> =
    LazyLock::new(|| Mutex::new(HashMap::new()));

/// Install the text for the active language. Pass `None` or an empty dictionary to go
/// back to English only. The dictionary is copied, so later changes to the argument
/// have no effect (C# `ResourceText.SetDictionary`).
pub fn set_dictionary(values: Option<&HashMap<String, String>>) {
    let mut copy = HashMap::new();
    if let Some(values) = values {
        for (key, value) in values {
            if !value.is_empty() {
                copy.insert(key.clone(), value.clone());
            }
        }
    }
    *DICTIONARY.lock().unwrap() = copy;
}

/// Delegate for the pages' Localizer properties. Returns `None` when the installed
/// dictionary has no value, which is the "fall back to English" signal those pages
/// already understand (C# `ResourceText.Localizer`).
pub fn localizer(key: &str) -> Option<String> {
    if key.is_empty() {
        return None;
    }
    let dictionary = DICTIONARY.lock().unwrap();
    dictionary.get(key).and_then(non_empty).cloned()
}

/// Text for the key. Falls back to the generated English table, then to the key. The
/// lookup order (the C# `ResourceText.Get` class remarks): the dictionary the host
/// installed (non-empty value only), then the English fallback the caller passed (the
/// text the Mono code already carries), then [`english_key_table::DEFINED_IN_EN_US`] and
/// [`english_key_table::CODE_FALLBACK_ONLY`], then the key itself, so a missing key
/// shows up on screen instead of as a blank caption.
///
/// The caller's fallback deliberately wins over the generated table. The fallback is the
/// English the screen was written and read against; the table is for callers that pass
/// no fallback (C# `ResourceText.Get(string)`).
pub fn resource_get(key: &str, english_fallback: Option<&str>) -> String {
    if key.is_empty() {
        return english_fallback.unwrap_or("").to_string();
    }

    if let Some(value) = localizer(key) {
        return value;
    }

    if let Some(fallback) = english_fallback.filter(|text| !text.is_empty()) {
        return fallback.to_string();
    }

    for table in [DEFINED_IN_EN_US, CODE_FALLBACK_ONLY] {
        if let Some((_, value)) = table.iter().find(|(name, _)| *name == key)
            && !value.is_empty()
        {
            return value.to_string();
        }
    }

    key.to_string()
}

/// Plain-text version of HTML-flavoured resource text, for controls that show markup
/// literally (C# `ResourceText.ToPlainText`):
///   - `<a href="URL">text</a>` becomes "text (URL)", or just "URL" when the text is the
///     URL.
///   - `<br>` and `</p>` become a newline.
///   - Every other tag is removed; HTML entities (`&amp;` `&lt;` `&#39;` and so on) are
///     decoded.
///   - Text with no "<" is returned exactly as given (no entity decoding), so ordinary
///     captions such as "LEDs && Buzzer" (a WinForms mnemonic escape) are never touched.
///
/// Empty input becomes an empty string. Placeholders such as {0} pass through unchanged.
pub fn to_plain_text(text: &str) -> String {
    sanitize_plain(text, false, false, false)
}

// Shared scanner behind `ResourceText.ToPlainText` and `MessageTextSanitizer.ToPlainText`.
// `square_brackets` puts anchor URLs in [ ] instead of ( ); `escape_braces` doubles any
// { or } that comes from an anchor, so the result can go through a string formatter;
// `reencode_amp` re-encodes "&" in anchor pieces so the single whole-string decode at the
// end gives back the same "&" (MessageTextSanitizer does that, ResourceText does not).
fn sanitize_plain(
    text: &str,
    square_brackets: bool,
    escape_braces: bool,
    reencode_amp: bool,
) -> String {
    if text.is_empty() || !text.contains('<') {
        return text.to_string();
    }

    let open = if square_brackets { " [" } else { " (" };
    let close = if square_brackets { "]" } else { ")" };

    let chars: Vec<char> = text.chars().collect();
    let mut result = String::with_capacity(text.len());
    let mut index = 0;
    while index < chars.len() {
        // Anchor first: "<a" + whitespace.
        if chars[index] == '<'
            && index + 1 < chars.len()
            && (chars[index + 1] == 'a' || chars[index + 1] == 'A')
            && index + 2 < chars.len()
            && chars[index + 2].is_whitespace()
            && let Some((piece, after)) =
                anchor_replacement(&chars, index, open, close, escape_braces, reencode_amp)
        {
            result.push_str(&piece);
            index = after;
            continue;
        }

        result.push(chars[index]);
        index += 1;
    }

    // <br> and </p> become a newline, every other tag is dropped, entities are decoded.
    let result = replace_line_breaks(&result);
    let result = strip_tags(&result);
    decode_entities(&result)
}

/// Finds `<a ... href=URL ...>label</a>` starting at `index` and returns the plain-text
/// piece plus the index just after `</a>`. Mirrors the C# anchor regex
/// `<a\s[^>]*?href\s*=\s*("([^"]*)"|'([^']*)'|([^\s>]+))[^>]*>(.*?)</a\s*>`.
fn anchor_replacement(
    chars: &[char],
    index: usize,
    open: &str,
    close: &str,
    escape_braces: bool,
    reencode_amp: bool,
) -> Option<(String, usize)> {
    // End of the open tag.
    let open_tag_end = find_char(chars, index, '>')?;
    let head: String = chars[index..open_tag_end].iter().collect();

    // The matching </a> (case-insensitive, optional whitespace before '>').
    let close_start = find_tag(chars, open_tag_end + 1, "</a")?;
    let close_end = find_char(chars, close_start, '>')?;
    if !chars[close_start + 3..close_end]
        .iter()
        .all(|c| c.is_whitespace())
    {
        return None;
    }

    // href attribute value.
    let url = extract_href(&head)?;
    let url = decode_entities(url.trim());

    // The label is the inner content with its tags stripped.
    let inner: String = chars[open_tag_end + 1..close_start].iter().collect();
    let label = strip_tags(&inner);
    let label = decode_entities(label.trim());

    let mut piece = if label.is_empty() || label.eq_ignore_ascii_case(&url) {
        url
    } else {
        format!("{label}{open}{url}{close}")
    };
    if escape_braces {
        piece = piece.replace('{', "{{").replace('}', "}}");
    }

    // Encode "&" when asked, so the decode at the end of [`sanitize_plain`] gives back
    // the same "&" and nothing is decoded twice (C# MessageTextSanitizer does this;
    // ResourceText relies on its own final decode).
    if reencode_amp {
        piece = piece.replace('&', "&amp;");
    }
    Some((piece, close_end + 1))
}

fn find_char(chars: &[char], from: usize, needle: char) -> Option<usize> {
    chars[from..]
        .iter()
        .position(|c| *c == needle)
        .map(|at| from + at)
}

/// Case-insensitive search for a tag opening such as "</a" at or after `from`.
fn find_tag(chars: &[char], from: usize, tag: &str) -> Option<usize> {
    let tag_chars: Vec<char> = tag.chars().collect();
    if tag_chars.len() > chars.len() {
        return None;
    }
    for start in from..=chars.len() - tag_chars.len() {
        let matches = tag_chars
            .iter()
            .zip(&chars[start..])
            .all(|(a, b)| a.eq_ignore_ascii_case(b));
        if matches {
            return Some(start);
        }
    }
    None
}

/// Extracts the href value from the text of an open `<a ...>` tag.
fn extract_href(open_tag: &str) -> Option<String> {
    let lowered = open_tag.to_ascii_lowercase();
    let href = lowered.find("href")?;
    let after = &open_tag[href + 4..];
    let lowered_after = &lowered[href + 4..];
    let mut index = 0;
    let chars_after: Vec<char> = after.chars().collect();
    let chars_lowered: Vec<char> = lowered_after.chars().collect();
    // Skip whitespace, then '='.
    while index < chars_after.len() && chars_after[index].is_whitespace() {
        index += 1;
    }
    if index >= chars_after.len() || chars_after[index] != '=' {
        return None;
    }
    index += 1;
    while index < chars_after.len() && chars_after[index].is_whitespace() {
        index += 1;
    }
    if index >= chars_after.len() {
        return None;
    }
    let quote = chars_after[index];
    if quote == '"' || quote == '\'' {
        let start = index + 1;
        let end = chars_after[start..]
            .iter()
            .position(|c| *c == quote)
            .map(|at| start + at)?;
        Some(chars_after[start..end].iter().collect())
    } else {
        // A bare token runs to the next whitespace or '>'.
        let end = chars_lowered[index..]
            .iter()
            .position(|c| c.is_whitespace() || *c == '>')
            .map(|at| index + at)
            .unwrap_or(chars_after.len());
        Some(chars_after[index..end].iter().collect())
    }
}

/// C# regex `<br\s*/?>`: `<br>`, `<br/>`, `<br />` and so on become a newline.
fn replace_line_breaks(text: &str) -> String {
    let chars: Vec<char> = text.chars().collect();
    let mut out = String::with_capacity(text.len());
    let mut index = 0;
    while index < chars.len() {
        let next = |offset: usize, expected: char| {
            index + offset < chars.len() && chars[index + offset].eq_ignore_ascii_case(&expected)
        };
        let is_br = chars[index] == '<'
            && next(1, 'b')
            && next(2, 'r')
            && index + 3 < chars.len()
            && (chars[index + 3].is_whitespace() || chars[index + 3] == '/')
            && find_char(&chars, index, '>').is_some_and(|end| {
                chars[index + 3..end]
                    .iter()
                    .all(|c| c.is_whitespace() || *c == '/')
            });
        let is_paragraph_end = chars[index] == '<'
            && next(1, '/')
            && next(2, 'p')
            && index + 3 < chars.len()
            && chars[index + 3].is_whitespace()
            && find_char(&chars, index, '>')
                .is_some_and(|end| chars[index + 3..end].iter().all(|c| c.is_whitespace()));
        if is_br || is_paragraph_end {
            let end = find_char(&chars, index, '>').unwrap();
            out.push('\n');
            index = end + 1;
        } else {
            out.push(chars[index]);
            index += 1;
        }
    }
    out
}

/// C# regex `</?[A-Za-z][^>]*>`: every tag is removed.
fn strip_tags(text: &str) -> String {
    let chars: Vec<char> = text.chars().collect();
    let mut out = String::with_capacity(text.len());
    let mut index = 0;
    while index < chars.len() {
        if chars[index] == '<' {
            let is_tag = index + 1 < chars.len()
                && (chars[index + 1] == '/' || chars[index + 1].is_ascii_alphabetic())
                && find_char(&chars, index, '>').is_some();
            if is_tag {
                index = find_char(&chars, index, '>').unwrap() + 1;
                continue;
            }
        }
        out.push(chars[index]);
        index += 1;
    }
    out
}

/// A small `WebUtility.HtmlDecode` equivalent: named entities (`amp`, `lt`, `gt`,
/// `quot`, `apos`, `nbsp`) and numeric (`&#NN;`, `&#xHH;`) references.
fn decode_entities(text: &str) -> String {
    if !text.contains('&') {
        return text.to_string();
    }
    let chars: Vec<char> = text.chars().collect();
    let mut out = String::with_capacity(text.len());
    let mut index = 0;
    while index < chars.len() {
        if chars[index] != '&' {
            out.push(chars[index]);
            index += 1;
            continue;
        }
        // Find the ';' that ends the reference.
        let end = chars[index + 1..]
            .iter()
            .take_while(|c| **c != ';' && (c.is_ascii_alphanumeric() || **c == '#'))
            .count();
        if index + 1 + end < chars.len() && chars[index + 1 + end] == ';' && end > 0 {
            let reference: String = chars[index + 1..index + 1 + end].iter().collect();
            if let Some(decoded) = decode_reference(&reference) {
                out.push_str(&decoded);
                index += end + 2;
                continue;
            }
        }
        out.push(chars[index]);
        index += 1;
    }
    out
}

fn decode_reference(reference: &str) -> Option<String> {
    match reference {
        "amp" => return Some("&".to_string()),
        "lt" => return Some("<".to_string()),
        "gt" => return Some(">".to_string()),
        "quot" => return Some("\"".to_string()),
        "apos" => return Some("'".to_string()),
        "nbsp" => return Some("\u{00a0}".to_string()),
        _ => {}
    }
    if let Some(decimal) = reference.strip_prefix('#') {
        let code = if let Some(hex) = decimal
            .strip_prefix('x')
            .or_else(|| decimal.strip_prefix('X'))
        {
            u32::from_str_radix(hex, 16).ok()
        } else {
            decimal.parse::<u32>().ok()
        };
        return code.and_then(char::from_u32).map(|c| c.to_string());
    }
    None
}

// -------------------------------------------------------------------------------------------------------------
// KeyAliases / AliasedText
// -------------------------------------------------------------------------------------------------------------

/// True when the key is a Mono short key with a known .resx target
/// (C# `AliasedText.IsAlias`).
pub fn is_alias(key: &str) -> bool {
    TARGETS.iter().any(|(alias, _)| *alias == key)
}

/// The .resx key for a short key, or the key unchanged when it is not an alias
/// (C# `AliasedText.TargetKey`).
pub fn target_key(key: &str) -> &str {
    TARGETS
        .iter()
        .find(|(alias, _)| *alias == key)
        .map(|(_, target)| *target)
        .unwrap_or(key)
}

/// Resx language names whose .resx lacks the target of this short key (C#
/// `AliasedText.LanguagesMissing`). Empty for a non-alias or a fully covered alias.
pub fn languages_missing(key: &str) -> &'static [&'static str] {
    MISSING_IN
        .iter()
        .find(|(alias, _)| *alias == key)
        .map(|(_, languages)| *languages)
        .unwrap_or(&[])
}

/// Text for the key through the alias table (C# `AliasedText.Get(key, englishFallback)`):
///   1. The installed dictionary under the short key, in case a host supplies it.
///   2. The installed dictionary under the alias target key (the normal case).
///   3. The en_US text of the target ([`key_aliases::ENGLISH_TEXT`], verbatim).
///   4. For a key that is not an alias, or an alias with no table text:
///      [`resource_get`] (the caller's English, then the generated English table, then
///      the key).
///
/// Never panics; empty input gives the fallback (or "").
pub fn aliased_get(key: &str, english_fallback: Option<&str>) -> String {
    if key.is_empty() {
        return english_fallback.unwrap_or("").to_string();
    }

    // Non-alias keys (ERROR_OCCURRED, CONNECTING_TO_CONSOLE, ...) are stripped of HTML
    // tags so raw markup never reaches a stock label or message box. Alias texts are
    // plain already (C# Q-007).
    if let Some(value) = localizer(key) {
        return if is_alias(key) {
            value
        } else {
            MessageTextSanitizer::to_plain_text(&value)
        };
    }

    if let Some((_, target)) = TARGETS.iter().find(|(alias, _)| *alias == key) {
        if let Some(value) = localizer(target) {
            return value;
        }

        if let Some((_, english)) = ENGLISH_TEXT.iter().find(|(name, _)| name == target)
            && !english.is_empty()
        {
            return english.to_string();
        }
    }

    MessageTextSanitizer::to_plain_text(&resource_get(key, english_fallback))
}

/// Delegate for the pages' `Localizer` properties (C# `AliasedText.Localizer`). Returns
/// the installed language's text for a key or its alias; for an alias whose target the
/// language lacks it returns the en_US text (so never `None` for an alias). Returns
/// `None` for any other unknown key, which is the page's signal to use its own English.
pub fn aliased_localizer(key: &str) -> Option<String> {
    if key.is_empty() {
        return None;
    }

    if let Some(value) = localizer(key) {
        return Some(value);
    }

    let target = TARGETS.iter().find(|(alias, _)| *alias == key)?.1;

    if let Some(value) = localizer(target) {
        return Some(value);
    }

    ENGLISH_TEXT
        .iter()
        .find(|(name, _)| *name == target)
        .map(|(_, text)| text.to_string())
        .filter(|text| !text.is_empty())
}

// -------------------------------------------------------------------------------------------------------------
// DialogText
// -------------------------------------------------------------------------------------------------------------

/// What a legacy resource manager answered for one key (the C# code calls
/// `ResourceManager.GetString`, which throws `MissingManifestResourceException` when the
/// assembly has no manifest and returns null for a missing key).
#[derive(Debug, Clone, PartialEq, Eq)]
pub enum LegacyLookup {
    /// The manager had a value for the key.
    Value(String),
    /// The manager had no value for the key (the C# null return).
    NoValue,
    /// The manager has no manifest at all (the C# `MissingManifestResourceException`).
    NoManifest,
}

/// The form's old-style resource manager, canned in tests
/// (the C# `ResourceManager` the dialog was given).
pub trait LegacyResources {
    fn get_string(&self, name: &str) -> LegacyLookup;
}

/// The one caption and message lookup for the dialogs and tool forms (Rust port of the
/// C# `DialogText.Get`). The order is:
///   1. The saved language installed in [`set_dictionary`] (by [`LanguageStartup`]). A
///      Mono short key (CATEGORY, NAME, ...) also resolves through its .resx target
///      (LABEL_CATEGORY, ...) in the saved language, using the alias table. Only the
///      installed dictionary is read here; the en_US text that the table falls back to
///      is NOT used, so the English fallback the screen was written against is kept when
///      no language is installed.
///   2. The legacy manager, when it is not `None` and has a value.
///   3. The English fallback the caller passes.
///
/// Missing-key rule: a key with no value in steps 1 or 2 gives the English fallback. A
/// legacy manager with [`LegacyLookup::NoManifest`] counts as having no value. Nothing
/// here panics for a missing key. A null or empty key returns the fallback.
pub fn dialog_text_get(
    legacy: Option<&dyn LegacyResources>,
    key: &str,
    english_fallback: Option<&str>,
) -> Option<String> {
    if key.is_empty() {
        return english_fallback.map(str::to_string);
    }

    if let Some(installed) = installed_text(key) {
        return Some(installed);
    }

    if let Some(legacy) = legacy
        && let LegacyLookup::Value(value) = legacy.get_string(key)
        && !value.is_empty()
    {
        return Some(value);
    }

    english_fallback.map(str::to_string)
}

/// The installed language's text for the key, or for the .resx target of a Mono short
/// key. `None` when the installed dictionary has no value (including when no language is
/// installed at all).
fn installed_text(key: &str) -> Option<String> {
    let value = localizer(key);
    if value.is_none() && is_alias(key) {
        localizer(target_key(key))
    } else {
        value
    }
}

// -------------------------------------------------------------------------------------------------------------
// MessageTextSanitizer
// -------------------------------------------------------------------------------------------------------------

/// Plain-text versions of the two resource strings that cannot be shown as they are in a
/// stock message box or status bar (Rust port of the C# `MessageTextSanitizer`):
///   - ERROR_OCCURRED holds an HTML anchor (the old app rendered it; a stock message box
///     prints the tag).
///   - CONNECTING_TO_CONSOLE holds a {0} placeholder in every .resx, but the call site
///     passes no argument.
pub struct MessageTextSanitizer;

impl MessageTextSanitizer {
    /// Resource key of the error text.
    pub const ERROR_OCCURRED_KEY: &'static str = "ERROR_OCCURRED";
    /// English used when no language text exists. No anchor, as in the Mono code.
    pub const ERROR_OCCURRED_FALLBACK: &'static str = "An error occurred: {0}";
    /// Resource key of the connecting text.
    pub const CONNECTING_TO_CONSOLE_KEY: &'static str = "CONNECTING_TO_CONSOLE";

    /// The ERROR_OCCURRED text as plain text with the exception message in place of {0}.
    /// The template is converted first and the message inserted afterwards, so a message
    /// containing "<" is never altered.
    pub fn error_occurred(message: Option<&str>) -> String {
        Self::error_occurred_square(message, false)
    }

    /// See [`MessageTextSanitizer::error_occurred`]; `square_brackets` puts the URL in
    /// `[ ]` instead of `( )`.
    pub fn error_occurred_square(message: Option<&str>, square_brackets: bool) -> String {
        let template = sanitize_plain(
            &resource_get(
                Self::ERROR_OCCURRED_KEY,
                Some(Self::ERROR_OCCURRED_FALLBACK),
            ),
            square_brackets,
            true,
            true,
        );
        format_one(&template, message.unwrap_or(""))
    }

    /// The CONNECTING_TO_CONSOLE text for a status line. With an address, the language
    /// text is formatted with it ("Connecting to: 192.168.1.5"). Without one, the {0}
    /// (and the colon before it) is removed and "..." added ("Connecting to..."), so the
    /// status bar never shows a literal "{0}". When the installed language has no text,
    /// the English "Connecting to console..." (no address) or "Connecting to: {0}"
    /// (address) is used.
    pub fn connecting_to_console(console_address: Option<&str>) -> String {
        let has_address = console_address.is_some_and(|a| !a.trim().is_empty());
        let fallback = if has_address {
            "Connecting to: {0}"
        } else {
            "Connecting to console..."
        };
        let template = sanitize_plain(
            &resource_get(Self::CONNECTING_TO_CONSOLE_KEY, Some(fallback)),
            false,
            true,
            true,
        );

        if has_address {
            format_one(&template, console_address.unwrap_or("").trim())
        } else {
            Self::remove_placeholders(&template)
        }
    }

    /// Plain text for HTML-flavoured text. Anchor becomes "text (url)".
    pub fn to_plain_text(text: &str) -> String {
        sanitize_plain(text, false, false, true)
    }

    /// As [`MessageTextSanitizer::to_plain_text`], with the URL in `[ ]` when
    /// `square_brackets` is true.
    pub fn to_plain_text_square(text: &str, square_brackets: bool) -> String {
        sanitize_plain(text, square_brackets, false, true)
    }

    /// Remove {0}-style placeholders and the ":" or space before them. Ends the result
    /// with "..." unless it already ends with a full stop. Used when a text is shown
    /// without its arguments.
    pub fn remove_placeholders(text: &str) -> String {
        if text.is_empty() {
            return String::new();
        }

        let chars: Vec<char> = text.chars().collect();
        if !contains_placeholder(&chars) {
            return text.to_string();
        }

        let mut result = remove_placeholders_scanner(&chars).trim_end().to_string();
        if !result.ends_with('.') {
            result.push_str("...");
        }
        result
    }
}

/// `string.Format` with one argument, hand-rolled: `{{` and `}}` are escapes, `{0}`
/// (with or without a format specifier) is the argument. Anything else a real formatter
/// would reject (`{1}` with one argument, unbalanced braces) falls back to replacing the
/// literal `{0}`, as the C# `FormatException` handler did.
fn format_one(template: &str, argument: &str) -> String {
    if template.contains("{1}") || template.contains("{2}") {
        return template.replace("{0}", argument);
    }

    let chars: Vec<char> = template.chars().collect();
    let mut out = String::with_capacity(template.len());
    let mut index = 0;
    while index < chars.len() {
        if chars[index] == '{' {
            if index + 1 < chars.len() && chars[index + 1] == '{' {
                out.push('{');
                index += 2;
                continue;
            }
            // {0}, {0:x}, {0:N0} and so on.
            if let Some(end) = find_char(&chars, index, '}') {
                let inner: String = chars[index + 1..end].iter().collect();
                let number = inner.split([',', ':']).next().unwrap_or("");
                if number.trim() == "0" {
                    out.push_str(argument);
                    index = end + 1;
                    continue;
                }
            }
        }
        if chars[index] == '}' && index + 1 < chars.len() && chars[index + 1] == '}' {
            out.push('}');
            index += 2;
            continue;
        }
        out.push(chars[index]);
        index += 1;
    }
    out
}

/// `\s*:?\s*\{\d+(?:[,:][^}]*)?\}`: is there a placeholder anywhere?
fn contains_placeholder(chars: &[char]) -> bool {
    (0..chars.len()).any(|index| placeholder_end(chars, index).is_some())
}

/// The index just past a placeholder starting at `index`, if there is one.
fn placeholder_end(chars: &[char], index: usize) -> Option<usize> {
    let mut at = index;
    while at < chars.len() && chars[at].is_whitespace() {
        at += 1;
    }
    if at < chars.len() && chars[at] == ':' {
        at += 1;
        while at < chars.len() && chars[at].is_whitespace() {
            at += 1;
        }
    }
    if at >= chars.len() || chars[at] != '{' {
        return None;
    }
    at += 1;
    let digits_start = at;
    while at < chars.len() && chars[at].is_ascii_digit() {
        at += 1;
    }
    if at == digits_start {
        return None;
    }
    if at < chars.len() && (chars[at] == ',' || chars[at] == ':') {
        at += 1;
        while at < chars.len() && chars[at] != '}' {
            at += 1;
        }
    }
    if at < chars.len() && chars[at] == '}' {
        Some(at + 1)
    } else {
        None
    }
}

fn remove_placeholders_scanner(chars: &[char]) -> String {
    let mut out = String::with_capacity(chars.len());
    let mut index = 0;
    while index < chars.len() {
        if let Some(end) = placeholder_end(chars, index) {
            index = end;
            continue;
        }
        out.push(chars[index]);
        index += 1;
    }
    out
}

// -------------------------------------------------------------------------------------------------------------
// LanguageStartup
// -------------------------------------------------------------------------------------------------------------

/// Where a language's resx bytes come from (the C# `Func<string, Stream>` opener). Tests
/// pass canned openers; production uses [`open_embedded`] through
/// [`EmbeddedLanguages::default`].
pub trait ResourceOpener {
    /// `Ok(Some(bytes))` is the resx stream; `Ok(None)` means the resource is missing
    /// (the C# null stream); `Err(message)` means the open or read failed (the C#
    /// `IOException` and friends).
    fn open(&mut self, culture: &str) -> Result<Option<Vec<u8>>, String>;
}

impl<F> ResourceOpener for F
where
    F: FnMut(&str) -> Result<Option<Vec<u8>>, String>,
{
    fn open(&mut self, culture: &str) -> Result<Option<Vec<u8>>, String> {
        self(culture)
    }
}

/// Manifest name prefix of the embedded resx files: ModDeck.Languages.en_US.resx.
pub const RESOURCE_PREFIX: &str = "ModDeck.Languages.";

/// Manifest name suffix of the embedded resx files.
pub const RESOURCE_SUFFIX: &str = ".resx";

/// The languages resx folder inside `crates/moddeck-core/languages`.
pub const LANGUAGES_SOURCE_DIRECTORY: &str = concat!(env!("CARGO_MANIFEST_DIR"), "/languages");

/// The embedded resx bytes for a culture, or `None` when it is not embedded
/// (C# `LanguageStartup.OpenEmbedded`). Missing file: `Ok(None)`; unreadable file:
/// `Err`.
pub fn open_embedded(culture: &str) -> Result<Option<Vec<u8>>, String> {
    let path = format!("{LANGUAGES_SOURCE_DIRECTORY}/{culture}{RESOURCE_SUFFIX}");
    match std::fs::read(&path) {
        Ok(bytes) => Ok(Some(bytes)),
        Err(error) if error.kind() == std::io::ErrorKind::NotFound => Ok(None),
        Err(error) => Err(format!("Cannot read resx file {path}: {error}")),
    }
}

/// [`open_embedded`] as a [`ResourceOpener`], the production opener.
#[derive(Default)]
pub struct EmbeddedLanguages;

impl ResourceOpener for EmbeddedLanguages {
    fn open(&mut self, culture: &str) -> Result<Option<Vec<u8>>, String> {
        open_embedded(culture)
    }
}

/// What [`LanguageStartup`] did (C# `LanguageLoadResult`). Read-only for callers; the
/// checks and the log use it.
#[derive(Debug, Clone, Default)]
pub struct LanguageLoadResult {
    /// The resx culture that was asked for (en_US when the saved value was empty or
    /// unknown).
    pub requested: String,
    /// True when the requested culture's own file loaded (for English: en_US).
    pub requested_loaded: bool,
    /// True when the dictionary was replaced. False when nothing was installed (English
    /// fallbacks stay).
    pub installed: bool,
    /// The number of entries in the installed dictionary (0 for English fallbacks only).
    pub entry_count: usize,
    /// One line per file or step that failed. Empty when everything loaded.
    pub problems: Vec<String>,
}

/// Applies the saved UI language to the global [`ResourceText`] dictionary (Rust port of
/// the C# `LanguageStartup`).
///
/// What gets installed: en_US first, then the chosen culture on top. A key the chosen
/// language lacks shows its en_US text. For the English choice only en_US is installed.
/// A key in neither file keeps the caller's English fallback (the order of
/// [`resource_get`]).
///
/// Never panics. A missing or unreadable file is reported through the log callback and
/// the English text stays in use. No network, no process, no file write.
pub struct LanguageStartup;

impl LanguageStartup {
    /// True when the saved language may be applied at start-up. Smoke mode never applies
    /// it. In normal mode it is applied only when the internet check passed: the old app
    /// applied the saved language on the online branch after the database load
    /// (Forms/Windows/MainWindow.cs:387-392), and the offline box ran before that with
    /// en_US (DEV-q090-b107). Keeping the gate keeps that order.
    pub fn should_apply(smoke_mode: bool, internet_connected: bool) -> bool {
        !smoke_mode && internet_connected
    }

    /// Installs the saved language once at start-up. `saved_name` is the saved settings
    /// language (a display name such as "Español"; `None` or an unknown value means
    /// English). `log` may be `None`.
    pub fn apply(
        saved_name: Option<&str>,
        log: Option<&mut dyn FnMut(&str)>,
    ) -> LanguageLoadResult {
        let culture = culture_for(saved_name);
        let mut opener = EmbeddedLanguages;
        Self::install(&culture, true, Some(&mut opener), log)
    }

    /// The Settings page changed the language (ShellServices.SwitchLanguage). Returns
    /// true when the chosen language's own file loaded and the dictionary was replaced.
    /// On false the previous dictionary stays, and the controller puts the old language
    /// back in the combo.
    pub fn switch(
        name: &str,
        open: Option<&mut dyn ResourceOpener>,
        log: Option<&mut dyn FnMut(&str)>,
    ) -> bool {
        let Some(culture) = culture_for_name(Some(name)) else {
            let mut log = log;
            Self::report(&mut log, &format!("Language not supported: {name}"));
            return false;
        };

        Self::install(culture, false, open, log).requested_loaded
    }

    /// Reads the en_US file, then the chosen culture's file over it, and installs the
    /// merged dictionary with [`set_dictionary`]. With `fallback_to_english` false and
    /// the chosen culture not loaded, the dictionary is left as it was.
    pub fn install(
        culture: &str,
        fallback_to_english: bool,
        open: Option<&mut dyn ResourceOpener>,
        log: Option<&mut dyn FnMut(&str)>,
    ) -> LanguageLoadResult {
        let wanted = if culture.is_empty() {
            DEFAULT_CULTURE.to_string()
        } else {
            culture.to_string()
        };
        let mut result = LanguageLoadResult {
            requested: wanted.clone(),
            ..LanguageLoadResult::default()
        };
        let mut open = open;
        let mut log = log;

        let mut merged: HashMap<String, String> = HashMap::new();
        let english_loaded = Self::overlay(
            &mut merged,
            DEFAULT_CULTURE,
            &mut open,
            &mut result,
            &mut log,
        );

        if wanted == DEFAULT_CULTURE {
            result.requested_loaded = english_loaded;
        } else {
            result.requested_loaded =
                Self::overlay(&mut merged, &wanted, &mut open, &mut result, &mut log);
        }

        if result.requested_loaded || fallback_to_english {
            set_dictionary(Some(&merged));
            result.installed = true;
            result.entry_count = merged.len();
        }

        result
    }

    /// Adds one culture's entries to the merged dictionary. Returns false (and records
    /// why) when the file is missing or broken.
    fn overlay(
        merged: &mut HashMap<String, String>,
        culture: &str,
        open: &mut Option<&mut dyn ResourceOpener>,
        result: &mut LanguageLoadResult,
        log: &mut Option<&mut dyn FnMut(&str)>,
    ) -> bool {
        let outcome = match open {
            Some(opener) => opener.open(culture),
            None => Ok(None),
        };

        let mut problem: Option<String> = None;
        let mut values: Option<HashMap<String, String>> = None;
        match outcome {
            Err(message) => problem = Some(message),
            Ok(None) => {
                problem = Some(format!(
                    "no resx embedded for {culture} (check the csproj EmbeddedResource entry)"
                ));
            }
            Ok(Some(bytes)) => {
                let (loaded, load_problem) = load_stream(&bytes);
                match load_problem {
                    Some(text) => problem = Some(text),
                    None => values = Some(loaded),
                }
            }
        }

        if let Some(problem) = problem {
            let text = format!("{culture}: {problem}");
            result.problems.push(text.clone());
            Self::report(log, &format!("Saved language: {text}"));
            return false;
        }
        let Some(values) = values else {
            let text = format!("{culture}: no entries");
            result.problems.push(text.clone());
            Self::report(log, &format!("Saved language: {text}"));
            return false;
        };

        for (key, value) in values {
            merged.insert(key, value);
        }
        true
    }

    fn report(log: &mut Option<&mut dyn FnMut(&str)>, message: &str) {
        if let Some(log) = log {
            // A failing logger must not stop start-up; Rust closures cannot fail this
            // way, so the C# try/catch needs no port.
            log(message);
        }
    }
}

/// Embedded `.resx` resource opener containing all 6 ModDeck language files
/// compiled directly into the binary.
pub struct EmbeddedResxOpener;

impl EmbeddedResxOpener {
    pub fn bytes_for_culture(culture: &str) -> Option<&'static [u8]> {
        match culture {
            "en_US" => Some(include_bytes!("../languages/en_US.resx")),
            "es_ES" => Some(include_bytes!("../languages/es_ES.resx")),
            "pt_BR" => Some(include_bytes!("../languages/pt_BR.resx")),
            "ro_RO" => Some(include_bytes!("../languages/ro_RO.resx")),
            "sv_SE" => Some(include_bytes!("../languages/sv_SE.resx")),
            "tr_TR" => Some(include_bytes!("../languages/tr_TR.resx")),
            _ => None,
        }
    }
}

impl ResourceOpener for EmbeddedResxOpener {
    fn open(&mut self, culture: &str) -> Result<Option<Vec<u8>>, String> {
        Ok(Self::bytes_for_culture(culture).map(|b| b.to_vec()))
    }
}

/// Installs one of the 6 embedded languages (e.g. `"English"`, `"Español"`,
/// `"es_ES"`) into the global `ResourceText` dictionary.
pub fn install_embedded_language(saved_language: Option<&str>) -> LanguageLoadResult {
    let culture = culture_for(saved_language);
    let mut opener = EmbeddedResxOpener;
    LanguageStartup::install(&culture, true, Some(&mut opener), None)
}

/// Per-culture localization audit report (PLAN.md §11 audit gate).
#[derive(Debug, Clone, PartialEq, Eq)]
pub struct LanguageAuditEntry {
    pub culture: &'static str,
    pub display_name: &'static str,
    pub entry_count: usize,
    pub missing_from_english: usize,
    pub problem: Option<String>,
}

/// Parses every embedded `.resx` catalog and checks coverage against `en_US`.
pub fn audit_embedded_languages() -> Vec<LanguageAuditEntry> {
    let (en_map, _) = load_stream(EmbeddedResxOpener::bytes_for_culture("en_US").unwrap_or(&[]));
    SUPPORTED_CULTURES
        .iter()
        .map(|&culture| {
            let bytes = EmbeddedResxOpener::bytes_for_culture(culture).unwrap_or(&[]);
            let (map, problem) = load_stream(bytes);
            let missing_from_english = en_map.keys().filter(|k| !map.contains_key(*k)).count();
            LanguageAuditEntry {
                culture,
                display_name: name_for_culture(culture),
                entry_count: map.len(),
                missing_from_english,
                problem,
            }
        })
        .collect()
}

#[cfg(test)]
mod embedded_l10n_tests {
    use super::*;

    #[test]
    fn all_six_embedded_cultures_parse_without_error() {
        let audit = audit_embedded_languages();
        assert_eq!(audit.len(), 6);
        for row in &audit {
            assert!(
                row.problem.is_none(),
                "culture {} had parse problem: {:?}",
                row.culture,
                row.problem
            );
            assert!(
                row.entry_count > 100,
                "culture {} has unexpectedly few entries: {}",
                row.culture,
                row.entry_count
            );
        }
    }

    #[test]
    fn install_embedded_language_loads_spanish_with_english_fallback() {
        let res = install_embedded_language(Some("Espa\u{00f1}ol"));
        assert!(res.installed);
        assert!(res.requested_loaded);
        assert_eq!(res.requested, "es_ES");
        assert!(res.entry_count > 100);
        // Reset back to English so global tests remain deterministic.
        let en = install_embedded_language(Some("English"));
        assert!(en.installed);
        assert_eq!(en.requested, "en_US");
    }

    /// Regression: pretty-printed resx (indentation, `<comment>` elements) and
    /// entity-escaped text must parse to the exact value text — no merged
    /// whitespace, no comment leakage, entities decoded (`&&` stays a literal
    /// double ampersand, the WinForms mnemonic form).
    #[test]
    fn resx_parser_ignores_comments_and_whitespace_and_unescapes_entities() {
        let xml = br#"<?xml version="1.0" encoding="utf-8"?>
<root>
  <data name="LABEL_BACK">
    <value>Back</value>
    <comment>Example: Go "Back" to previous page</comment>
  </data>
  <data name="ERROR_OCCURRED">
    <value>&lt;a href="https://example.com/issue"&gt;opening a new issue&lt;/a&gt; failed</value>
  </data>
  <data name="LABEL_SAVE_AND_UPDATE">
    <value>Save &amp;&amp; Update</value>
  </data>
  <data name="CDATA_KEY">
    <value><![CDATA[raw <b>bold</b> text]]></value>
  </data>
  <data name="NUMERIC_KEY">
    <value>&amp;#65 = A, hex &#x42; works</value>
  </data>
</root>"#;
        let (values, problem) = load_stream(xml);
        assert!(problem.is_none(), "parse problem: {problem:?}");
        assert_eq!(values.get("LABEL_BACK").map(String::as_str), Some("Back"));
        assert_eq!(
            values
                .get("ERROR_OCCURRED")
                .map(String::as_str),
            Some("<a href=\"https://example.com/issue\">opening a new issue</a> failed")
        );
        assert_eq!(
            values.get("LABEL_SAVE_AND_UPDATE").map(String::as_str),
            Some("Save && Update")
        );
        assert_eq!(
            values.get("CDATA_KEY").map(String::as_str),
            Some("raw <b>bold</b> text")
        );
        assert_eq!(
            values.get("NUMERIC_KEY").map(String::as_str),
            Some("&#65 = A, hex B works")
        );
    }
}
