//! Reads the webMAN games listing (Rust port of
//! `src/ModDeck Mono/Services/Adapters/WebManGamesPage.cs`, class
//! `WebManGamesPage`). No I/O and no network: the caller fetches the page
//! text.
//!
//! The old launcher showed the page in a WebView2 control and hid its search
//! box and menu (ids "search", "iwrap", "menu-icon"). The port reads the same
//! page: every link whose address is a mount command (`mount.ps3` or
//! `mount_ps3`) is a game. The parser is tolerant: broken markup is read as
//! far as it goes, and a page with no game links gives an empty list. It
//! never panics and does no I/O. The C# uses regexes; the port's dependency
//! list has no regex crate, so the same matching is hand-rolled.

/// One game of the webMAN games listing (games.ps3). `url` is the absolute
/// mount address on the console (the address the old embedded page navigated
/// to when a game link was clicked); `title` is the text of the link.
#[derive(Debug, Clone, PartialEq, Eq)]
pub struct WebManGameEntry {
    pub title: Option<String>,
    pub url: String,
    /// The image address of the game, when the listing has one; otherwise
    /// `None`. Not fetched.
    pub icon_url: Option<String>,
}

/// The games in the listing, in page order, without duplicate mount
/// addresses. `console_address` is the console's address (host or
/// host:port); relative links are resolved against it, and an absolute link
/// to another host is refused (it is left out).
pub fn parse(html: Option<&str>, console_address: Option<&str>) -> Vec<WebManGameEntry> {
    let Some(html) = html.filter(|h| !h.is_empty()) else {
        return Vec::new();
    };
    let Some(console_address) = console_address.filter(|a| !a.is_empty()) else {
        return Vec::new();
    };

    let mut games = Vec::new();
    let mut seen: Vec<String> = Vec::new();

    for (attributes, inner) in anchors(html) {
        let Some(href) = href_attribute(attributes) else {
            continue;
        };

        // Trim first, then decode, as the C# does.
        let Some(url) = try_resolve_mount_url(console_address, &html_decode(href.trim())) else {
            continue;
        };

        if seen.iter().any(|s| s.eq_ignore_ascii_case(&url)) {
            continue;
        }
        seen.push(url.clone());

        let mut title = clean_text(inner);
        if title.is_none() {
            title = title_attribute(attributes).and_then(|t| clean_text(&t));
        }
        if title.is_none() {
            title = Some(last_segment(&url));
        }

        let icon_url = img_src_in_inner(inner).map(|src| html_decode(src.trim()));

        games.push(WebManGameEntry {
            title,
            url,
            icon_url,
        });
    }

    games
}

/// The webMAN games listing address for a console (games.ps3 with the old "?"
/// suffix).
pub fn games_list_url(console_address: &str) -> String {
    format!("http://{}/games.ps3?", root(console_address))
}

/// The webMAN address that starts the mounted game (the old page navigated to
/// play.ps3 after mount.ps3).
pub fn play_url(console_address: &str) -> String {
    format!("http://{}/play.ps3?", root(console_address))
}

/// Builds the absolute mount address from a link. Relative links (the usual
/// webMAN form) are resolved against the console address. Refused (`None`):
/// an empty link, a link with a ".." segment, a link with a line break or a
/// quote or angle bracket, a link that is not a mount command, and an
/// absolute link whose host is not the console.
pub fn try_resolve_mount_url(console_address: &str, href: &str) -> Option<String> {
    if console_address.is_empty() || href.trim().is_empty() {
        return None;
    }

    let mut candidate = href.trim();

    if candidate.contains("..") || candidate.contains(['\r', '\n', '"', '\'', '<', '>']) {
        return None;
    }

    let host = host_of(console_address);

    let lower = candidate.to_ascii_lowercase();
    let scheme_len = if lower.starts_with("https://") {
        8
    } else if lower.starts_with("http://") {
        7
    } else {
        0
    };

    if scheme_len > 0 {
        // Uri.TryCreate(Absolute): everything after "://" up to the first "/"
        // is the authority; its host part (before the port) must equal the
        // console host, or the link is refused.
        let rest = &candidate[scheme_len..];
        let authority = match rest.find('/') {
            Some(slash) => &rest[..slash],
            None => rest,
        };
        if authority.is_empty() {
            return None;
        }
        let absolute_host = authority.split(':').next().unwrap_or(authority);
        if !absolute_host.eq_ignore_ascii_case(&host) {
            return None;
        }
        // PathAndQuery, then TrimStart('/').
        candidate = match rest.find('/') {
            Some(slash) => rest[slash..].trim_start_matches('/'),
            None => "",
        };
    }

    let candidate = candidate.trim_start_matches('/');

    if !is_mount_command(candidate) {
        return None;
    }

    Some(format!("http://{}/{candidate}", root(console_address)))
}

fn is_mount_command(path: &str) -> bool {
    let lower = path.to_ascii_lowercase();
    lower.starts_with("mount.ps3") || lower.starts_with("mount_ps3")
}

fn root(console_address: &str) -> String {
    console_address.trim().trim_end_matches('/').to_string()
}

fn host_of(console_address: &str) -> String {
    let mut value = console_address.trim().trim_end_matches('/').to_string();
    if let Some(slash) = value.find('/') {
        value.truncate(slash);
    }

    if let Some(colon) = value.rfind(':')
        && colon > 0
        && value.find(':') == Some(colon)
    {
        value.truncate(colon);
    }

    value
}

/// The last path segment of `url`, percent-decoded. A trailing slash keeps
/// the whole path, as the C# check `slash < length - 1` does.
fn last_segment(url: &str) -> String {
    let mut path = url;
    if let Some(slash) = url.rfind('/')
        && slash < url.len() - 1
    {
        path = &url[slash + 1..];
    }

    percent_decode(path)
}

// ---- hand-rolled HTML helpers (no regex crate in the port) -----------------

/// Matches `<a\b([^>]*)>(.*?)</a\s*>` (IgnoreCase, Singleline): every anchor
/// gives its attributes (up to the first `>`) and its inner markup (up to the
/// first closing `</a…>`), non-overlapping, scanning left to right.
fn anchors(html: &str) -> Vec<(&str, &str)> {
    let bytes = html.as_bytes();
    let mut matches = Vec::new();
    let mut i = 0;

    while i < bytes.len() {
        let is_anchor_open = bytes[i] == b'<'
            && bytes
                .get(i + 1)
                .is_some_and(|c| c.eq_ignore_ascii_case(&b'a'))
            && anchor_boundary(bytes, i + 2);

        if !is_anchor_open {
            i += 1;
            continue;
        }

        let Some(gt) = html[i..].find('>') else {
            break; // no '>' left anywhere: no further anchor can match
        };
        let attributes = &html[i + 2..i + gt];
        let inner_start = i + gt + 1;

        match close_anchor(html, inner_start) {
            Some((inner_end, match_end)) => {
                matches.push((attributes, &html[inner_start..inner_end]));
                i = match_end;
            }
            // The regex fails at this start and moves one character on.
            None => i += 1,
        }
    }

    matches
}

/// `\b` after "a" in `<a\b`: the next character must not be a word character.
fn anchor_boundary(bytes: &[u8], index: usize) -> bool {
    match bytes.get(index) {
        None => true,
        Some(&c) => !is_word_byte(c),
    }
}

/// Finds `</a\s*>` (IgnoreCase) from `from`: `(index of '<' in "</a", index
/// after '>')`.
fn close_anchor(html: &str, from: usize) -> Option<(usize, usize)> {
    let rest = &html[from..];
    let mut search_from = 0;
    while let Some(found) = rest[search_from..].to_ascii_lowercase().find("</a") {
        let at = search_from + found;
        let after = &rest[at + 3..];
        let ws = after.len() - after.trim_start().len();
        if after[ws..].starts_with('>') {
            return Some((from + at, from + at + 3 + ws + 1));
        }
        search_from = at + 1;
    }
    None
}

/// Matches `\bhref\s*=\s*(?:"([^"]*)"|'([^']*)'|([^\s>]+))` (IgnoreCase) in an
/// attribute string; the first complete match wins.
pub(crate) fn href_attribute(attributes: &str) -> Option<String> {
    name_attribute(attributes, "href")
}

/// Matches `\btitle\s*=\s*(?:"([^"]*)"|'([^']*)')` (IgnoreCase).
fn title_attribute(attributes: &str) -> Option<String> {
    name_attribute(attributes, "title")
}

fn name_attribute(attributes: &str, name: &str) -> Option<String> {
    let lower = attributes.to_ascii_lowercase();
    let mut from = 0;
    while let Some(found) = lower[from..].find(name) {
        let at = from + found;
        let boundary_before = at == 0 || !is_word_byte(attributes.as_bytes()[at - 1]);
        if boundary_before && let Some(value) = attribute_value(attributes, at + name.len()) {
            return Some(value);
        }
        from = at + 1;
    }
    None
}

/// After a name at `at`: `\s*=\s*` then a quoted or bare value.
fn attribute_value(attributes: &str, at: usize) -> Option<String> {
    let bytes = attributes.as_bytes();
    let mut i = at;
    while i < bytes.len() && bytes[i].is_ascii_whitespace() {
        i += 1;
    }
    if bytes.get(i) != Some(&b'=') {
        return None;
    }
    i += 1;
    while i < bytes.len() && bytes[i].is_ascii_whitespace() {
        i += 1;
    }

    let rest = &attributes[i..];
    for quote in *b"\"'" {
        if rest.as_bytes().first() == Some(&quote) {
            let end = rest[1..].find(quote as char)?;
            return Some(rest[1..1 + end].to_string());
        }
    }

    // Bare value: run of non-space, non-'>' characters.
    let end = rest
        .find(|c: char| c.is_whitespace() || c == '>')
        .unwrap_or(rest.len());
    if end == 0 {
        return None;
    }
    Some(rest[..end].to_string())
}

fn is_word_byte(c: u8) -> bool {
    c.is_ascii_alphanumeric() || c == b'_'
}

/// Matches `<img\b[^>]*\bsrc\s*=\s*(?:"([^"]*)"|'([^']*)'|([^\s>]+))`
/// (IgnoreCase, Singleline) inside the link markup; the first `<img>` that
/// carries a `src` wins.
fn img_src_in_inner(inner: &str) -> Option<String> {
    let lower = inner.to_ascii_lowercase();
    let mut from = 0;
    while let Some(found) = lower[from..].find("<img") {
        let at = from + found;
        let boundary_after = {
            let bytes = inner.as_bytes();
            match bytes.get(at + 4) {
                None => true,
                Some(&c) => !is_word_byte(c),
            }
        };
        if boundary_after
            && let Some(gt) = lower[at..].find('>')
            && let Some(src) = src_in_tag(inner, at, at + gt)
        {
            return Some(src);
        }
        from = at + 1;
    }
    None
}

/// `\bsrc\s*=\s*(…)` within one `<img …>` tag body.
fn src_in_tag(inner: &str, tag_start: usize, tag_end: usize) -> Option<String> {
    let tag = &inner[tag_start..tag_end];
    let lower = tag.to_ascii_lowercase();
    let mut from = 0;
    while let Some(found) = lower[from..].find("src") {
        let at = from + found;
        let boundary_before = at == 0 || !is_word_byte(tag.as_bytes()[at - 1]);
        if boundary_before && let Some(value) = attribute_value(tag, at + 3) {
            return Some(value);
        }
        from = at + 1;
    }
    None
}

/// `Regex.Replace(markup, "<[^>]*>", " ")` then `WebUtility.HtmlDecode`, then
/// `\s+` → " " and a trim. Empty text gives `None`.
pub(crate) fn clean_text(markup: &str) -> Option<String> {
    if markup.is_empty() {
        return None;
    }

    let mut text = String::with_capacity(markup.len());
    let mut rest = markup;
    while let Some(lt) = rest.find('<') {
        text.push_str(&rest[..lt]);
        match rest[lt..].find('>') {
            Some(gt) => {
                text.push(' ');
                rest = &rest[lt + gt + 1..];
            }
            // A '<' with no '>' is not a tag: the regex would not match it.
            None => {
                text.push_str(&rest[lt..]);
                rest = "";
            }
        }
    }
    text.push_str(rest);

    let decoded = html_decode(&text);

    let mut collapsed = String::with_capacity(decoded.len());
    let mut pending_space = false;
    for c in decoded.chars() {
        if c.is_whitespace() {
            pending_space = true;
        } else {
            if pending_space && !collapsed.is_empty() {
                collapsed.push(' ');
            }
            pending_space = false;
            collapsed.push(c);
        }
    }
    let collapsed = collapsed.trim().to_string();

    if collapsed.is_empty() {
        None
    } else {
        Some(collapsed)
    }
}

/// `WebUtility.HtmlDecode` for the entities the pages carry: the common named
/// entities and numeric (decimal and hex) references. Unknown entities are
/// kept as written.
pub(crate) fn html_decode(text: &str) -> String {
    let mut out = String::with_capacity(text.len());
    let mut rest = text;
    while let Some(amp) = rest.find('&') {
        out.push_str(&rest[..amp]);
        rest = &rest[amp..];

        let Some(semi) = rest.find(';') else {
            out.push('&');
            rest = &rest[1..];
            continue;
        };
        let entity = &rest[..semi + 1];
        let body = &entity[1..semi];

        let decoded = match entity {
            "&amp;" | "&AMP;" => Some('&'),
            "&lt;" | "&LT;" => Some('<'),
            "&gt;" | "&GT;" => Some('>'),
            "&quot;" | "&QUOT;" => Some('"'),
            "&apos;" => Some('\''),
            "&nbsp;" => Some('\u{A0}'),
            _ if body.len() > 1 && body.starts_with('#') => {
                let number = &body[1..];
                let code = if let Some(hex) = number
                    .strip_prefix('x')
                    .or_else(|| number.strip_prefix('X'))
                {
                    u32::from_str_radix(hex, 16).ok()
                } else {
                    number.parse::<u32>().ok()
                };
                code.and_then(char::from_u32)
            }
            _ => None,
        };

        match decoded {
            Some(c) => {
                out.push(c);
                rest = &rest[entity.len()..];
            }
            None => {
                out.push('&');
                rest = &rest[1..];
            }
        }
    }
    out.push_str(rest);
    out
}

/// `Uri.UnescapeDataString`: percent-decodes; on malformed input (bad hex or
/// invalid UTF-8) the original text is returned, as the C# catches
/// `FormatException`.
pub(crate) fn percent_decode(text: &str) -> String {
    let bytes = text.as_bytes();
    let mut decoded: Vec<u8> = Vec::with_capacity(bytes.len());
    let mut i = 0;
    while i < bytes.len() {
        if bytes[i] == b'%'
            && i + 2 < bytes.len()
            && bytes[i + 1].is_ascii_hexdigit()
            && bytes[i + 2].is_ascii_hexdigit()
        {
            let hex = std::str::from_utf8(&bytes[i + 1..i + 3]).unwrap_or("");
            if let Ok(value) = u8::from_str_radix(hex, 16) {
                decoded.push(value);
                i += 3;
                continue;
            }
        }
        decoded.push(bytes[i]);
        i += 1;
    }
    String::from_utf8(decoded).unwrap_or_else(|_| text.to_string())
}
