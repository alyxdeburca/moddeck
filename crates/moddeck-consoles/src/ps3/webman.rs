//! PS3 webMAN MOD + PS3MAPI HTTP client (PLAN.md §9.1).
//!
//! Covers both parity features (`WebManPs3ConsoleControl`, `WebManGamesPage`,
//! `WebManMountUrls`) AND the previously blocked TODO.MD §3 features:
//! - PS3MAPI IDPS & PSID **get and set** (`/setidps.ps3mapi`)
//! - PS3MAPI process memory **getmem / setmem** (`/getmem.ps3mapi`, `/setmem.ps3mapi`)
//!   for applying game cheats and memory patches live.

use std::io::Read;
use std::time::Duration;

use anyhow::{Context, Result, anyhow, bail};
use moddeck_core::console_service::{
    BuzzerMode, ConsoleGameEntry, ConsoleInfo, ConsolePowerAction, ConsoleTemps, LedColor, LedMode,
};
use moddeck_core::enums::Platform;

/// Cap on webMAN text/HTML response bodies (game lists can be a few MiB).
const MAX_TEXT_BYTES: usize = 8 * 1024 * 1024;
/// Cap on binary webMAN responses (screenshots).
const MAX_BINARY_BYTES: usize = 32 * 1024 * 1024;

/// Reads a response body with a hard byte cap: a small gzip-compressed response
/// can decompress far beyond its `Content-Length`, so the cap is enforced while
/// accumulating chunks, not just against the declared length.
fn read_body_capped(resp: reqwest::blocking::Response, max: usize, what: &str) -> Result<Vec<u8>> {
    if let Some(len) = resp.content_length()
        && len as usize > max
    {
        bail!("{what} body too large: {len} bytes (cap {max})");
    }
    let mut out = Vec::new();
    // cap + 1 so an exactly-at-cap body is accepted but anything beyond is
    // detectable after the bounded read.
    resp.take(max as u64 + 1).read_to_end(&mut out)?;
    if out.len() > max {
        bail!("{what} body exceeds the {max}-byte cap");
    }
    Ok(out)
}

/// Blocking HTTP client talking to a PS3 running webMAN MOD (port 80 default).
#[derive(Clone)]
pub struct WebManClient {
    base_url: String,
    http: reqwest::blocking::Client,
}

impl WebManClient {
    pub fn new(host: &str, port: u16) -> Result<Self> {
        let host = host.trim();
        if host.is_empty() {
            bail!("PS3 host address is empty");
        }
        let base_url = if host.starts_with("http://") || host.starts_with("https://") {
            let candidate = host.trim_end_matches('/');
            // Must be a bare scheme://host[:port] — paths, queries, fragments
            // and userinfo would silently redirect every request off-endpoint.
            let parsed = reqwest::Url::parse(candidate)
                .map_err(|e| anyhow!("invalid webMAN host URL {host:?}: {e}"))?;
            if parsed.path() != "/"
                || parsed.query().is_some()
                || parsed.fragment().is_some()
                || !parsed.username().is_empty()
                || parsed.password().is_some()
            {
                bail!("webMAN host URL must be a bare scheme://host[:port] (got {host:?})");
            }
            candidate.to_string()
        } else {
            if host.contains(['?', '#', '@', '/', '\\', ' '])
                || host.chars().any(|c| c.is_control())
            {
                bail!("webMAN host must be a bare host or IP address (got {host:?})");
            }
            if port == 0 || port == 80 {
                format!("http://{host}")
            } else {
                format!("http://{host}:{port}")
            }
        };
        let http = reqwest::blocking::Client::builder()
            .timeout(Duration::from_secs(12))
            .user_agent("ModDeck-WebMan")
            .build()
            .context("building webMAN HTTP client")?;
        Ok(Self { base_url, http })
    }

    pub fn base_url(&self) -> &str {
        &self.base_url
    }

    fn get_text(&self, path_and_query: &str) -> Result<String> {
        let url = format!("{}{}", self.base_url, path_and_query);
        // Error contexts strip the query string: set_idps/set_psid/set_memory
        // embed console identity and memory-patch payloads in it.
        let display = url.split(['?', '#']).next().unwrap_or(&url);
        let resp = self
            .http
            .get(&url)
            .send()
            .with_context(|| format!("GET {display}"))?
            .error_for_status()
            .with_context(|| format!("HTTP error from {display}"))?;
        let bytes = read_body_capped(resp, MAX_TEXT_BYTES, "webMAN response")?;
        Ok(String::from_utf8_lossy(&bytes).into_owned())
    }

    fn get_bytes(&self, path_and_query: &str) -> Result<Vec<u8>> {
        let url = format!("{}{}", self.base_url, path_and_query);
        let display = url.split(['?', '#']).next().unwrap_or(&url);
        let resp = self
            .http
            .get(&url)
            .send()
            .with_context(|| format!("GET {display}"))?
            .error_for_status()
            .with_context(|| format!("HTTP error from {display}"))?;
        read_body_capped(resp, MAX_BINARY_BYTES, "webMAN response")
    }

    /// Queries `/cpursx.ps3` for CPU/RSX temps, fan speed, and currently running title.
    pub fn fetch_temps_and_status(&self) -> Result<ConsoleTemps> {
        let html = self.get_text("/cpursx.ps3")?;
        Ok(parse_cpursx_html(&html))
    }

    /// Queries `/ps3mapi.ps3` and `/cpursx.ps3` for full console info.
    pub fn fetch_console_info(&self) -> Result<ConsoleInfo> {
        let temps = self.fetch_temps_and_status().unwrap_or_default();
        let mapi_html = self.get_text("/ps3mapi.ps3").unwrap_or_default();
        let (firmware, idps, psid) = parse_ps3mapi_info(&mapi_html);
        Ok(ConsoleInfo {
            platform: Some(Platform::Ps3),
            name: self.base_url.clone(),
            firmware,
            title_id: None,
            current_game: None,
            idps,
            psid,
            cpu_key: None,
            temps,
        })
    }

    /// Triggers a buzzer pattern (`/buzzer.ps3mapi?mode=N`).
    pub fn ring_buzzer(&self, mode: BuzzerMode) -> Result<()> {
        let _ = self.get_text(&format!("/buzzer.ps3mapi?mode={}", mode as u8))?;
        Ok(())
    }

    /// Sets the console LED color and mode (`/led.ps3mapi?color=C&mode=M`).
    pub fn set_led(&self, color: LedColor, mode: LedMode) -> Result<()> {
        let _ = self.get_text(&format!(
            "/led.ps3mapi?color={}&mode={}",
            color as u8, mode as u8
        ))?;
        Ok(())
    }

    /// Displays an on-screen XMB notification popup (`/notify.ps3mapi?msg=...`).
    pub fn notify(&self, message: &str) -> Result<()> {
        let encoded = percent_encode_query(message);
        let _ = self.get_text(&format!("/notify.ps3mapi?msg={encoded}"))?;
        Ok(())
    }

    /// Sends a power action (soft reboot, hard reboot, shutdown).
    pub fn power(&self, action: ConsolePowerAction) -> Result<()> {
        let path = match action {
            ConsolePowerAction::SoftReboot => "/reboot.ps3?soft",
            ConsolePowerAction::HardReboot => "/reboot.ps3?hard",
            ConsolePowerAction::Shutdown => "/shutdown.ps3",
        };
        let _ = self.get_text(path)?;
        Ok(())
    }

    /// Lists mountable games from `/games.ps3` (HTML anchor scraping).
    pub fn list_games(&self) -> Result<Vec<ConsoleGameEntry>> {
        let html = self.get_text("/games.ps3")?;
        Ok(parse_games_html(&self.base_url, &html))
    }

    /// Mounts a game path via `/mount.ps3<path>`.
    pub fn mount_game(&self, remote_path: &str) -> Result<()> {
        let normalized = if remote_path.starts_with('/') {
            remote_path.to_string()
        } else {
            format!("/{remote_path}")
        };
        // `.` segments survive percent-encoding and are dot-normalized by the
        // URL parser, letting a crafted path escape `/mount.ps3` to other
        // destructive webMAN endpoints (reboot/shutdown).
        if normalized.split('/').any(|seg| seg == "..") {
            bail!("mount_game path contains `..` traversal segments: {remote_path}");
        }
        let encoded = percent_encode_path(&normalized);
        let _ = self.get_text(&format!("/mount.ps3{encoded}"))?;
        Ok(())
    }

    /// Unmounts the currently mounted game (`/mount.ps3/unmount`).
    pub fn unmount_game(&self) -> Result<()> {
        let _ = self.get_text("/mount.ps3/unmount")?;
        Ok(())
    }

    /// Sets IDPS (32 hex chars) via PS3MAPI (`/setidps.ps3mapi?idps1=...&idps2=...`).
    /// Unlocks TODO.MD §3 item 3.
    pub fn set_idps(&self, idps_hex: &str) -> Result<()> {
        let clean = validate_hex_32("IDPS", idps_hex)?;
        let (p1, p2) = clean.split_at(16);
        let _ = self.get_text(&format!("/setidps.ps3mapi?idps1={p1}&idps2={p2}"))?;
        Ok(())
    }

    /// Sets PSID (32 hex chars) via PS3MAPI (`/setidps.ps3mapi?psid1=...&psid2=...`).
    /// Unlocks TODO.MD §3 item 3.
    pub fn set_psid(&self, psid_hex: &str) -> Result<()> {
        let clean = validate_hex_32("PSID", psid_hex)?;
        let (p1, p2) = clean.split_at(16);
        let _ = self.get_text(&format!("/setidps.ps3mapi?psid1={p1}&psid2={p2}"))?;
        Ok(())
    }

    /// Reads `length` bytes from process memory via PS3MAPI (`/getmem.ps3mapi`).
    /// Unlocks TODO.MD §3 items 1–2.
    pub fn get_memory(&self, pid: u32, address: u64, length: usize) -> Result<Vec<u8>> {
        if length == 0 || length > 64 * 1024 {
            bail!("PS3MAPI get_memory length out of bounds (1..=65536): {length}");
        }
        let html = self.get_text(&format!(
            "/getmem.ps3mapi?proc={pid}&addr={address:X}&len={length}"
        ))?;
        parse_ps3mapi_hex_dump(&html, length)
    }

    /// Writes raw bytes to process memory via PS3MAPI (`/setmem.ps3mapi`).
    /// Unlocks TODO.MD §3 items 1–2 (live game cheats & memory patches).
    pub fn set_memory(&self, pid: u32, address: u64, data: &[u8]) -> Result<()> {
        if data.is_empty() {
            bail!("PS3MAPI set_memory payload is empty");
        }
        // Mirror the get_memory bound: hex encoding doubles the payload and it
        // is placed in the GET query string.
        if data.len() > 64 * 1024 {
            bail!(
                "PS3MAPI set_memory payload too large (max 65536 bytes): {}",
                data.len()
            );
        }
        let mut hex = String::with_capacity(data.len() * 2);
        for b in data {
            hex.push_str(&format!("{b:02X}"));
        }
        let _ = self.get_text(&format!(
            "/setmem.ps3mapi?proc={pid}&addr={address:X}&val={hex}"
        ))?;
        Ok(())
    }

    /// Captures a BMP/PNG screenshot from XMB via `/xmb.ps3$screenshot_xmb` or `/screenshot.ps3`.
    pub fn capture_screenshot(&self) -> Result<Vec<u8>> {
        self.get_bytes("/screenshot.ps3")
    }

    /// Queries `/ps3mapi.ps3` for currently running PS3 process IDs (for live memory cheats).
    pub fn list_processes(&self) -> Result<Vec<Ps3Process>> {
        let html = self.get_text("/ps3mapi.ps3")?;
        Ok(parse_ps3mapi_processes(&html))
    }
}

/// One running PS3 process reported by `/ps3mapi.ps3`.
#[derive(Debug, Clone, PartialEq, Eq)]
pub struct Ps3Process {
    pub pid: u32,
    pub name: String,
}

/// Parses `<option value="16908544">01020100_main_EBOOT.BIN</option>` entries from `/ps3mapi.ps3`.
pub fn parse_ps3mapi_processes(html: &str) -> Vec<Ps3Process> {
    let mut out = Vec::new();
    let mut cursor = 0usize;
    while let Some(rel) = html[cursor..].find("<option value=\"") {
        let start = cursor + rel + 15;
        let Some(end_q) = html[start..].find('"') else {
            break;
        };
        let val_str = &html[start..start + end_q];
        let after = start + end_q + 1;
        let name = if let Some(gt) = html[after..].find('>') {
            let ns = after + gt + 1;
            let ne = html[ns..].find("</option>").map(|i| ns + i).unwrap_or(ns);
            strip_html_tags(&html[ns..ne]).trim().to_string()
        } else {
            String::new()
        };
        if let Ok(pid) = val_str.trim().parse::<u32>()
            && pid > 0
            && !name.is_empty()
        {
            out.push(Ps3Process { pid, name });
        }
        cursor = after;
    }
    out
}

/// One parsed cheat entry from `db.modco.ie/data/ps3/cheats/game-cheats/<file>`.
#[derive(Debug, Clone, PartialEq, Eq)]
pub struct Ps3CheatEntry {
    pub name: String,
    pub writes: Vec<(u64, Vec<u8>)>,
}

/// Fetches a PS3 per-game cheat JSON file and extracts `(address, bytes)` writes.
pub fn fetch_ps3_game_cheats(cheat_file: &str) -> Result<Vec<Ps3CheatEntry>> {
    let clean = cheat_file.trim().trim_start_matches('/');
    if clean.is_empty() || clean.contains("..") {
        bail!("invalid cheat file name: {cheat_file}");
    }
    let url = moddeck_core::urls::ps3_game_cheat_url(clean);
    let client = reqwest::blocking::Client::builder()
        .timeout(Duration::from_secs(20))
        .user_agent(concat!("ModDeck/", env!("CARGO_PKG_VERSION")))
        .build()?;
    let resp = client.get(&url).send()?.error_for_status()?;
    let bytes = read_body_capped(resp, MAX_TEXT_BYTES, "PS3 cheat JSON response")?;
    let text = String::from_utf8_lossy(&bytes).into_owned();
    let val: serde_json::Value = serde_json::from_str(text.trim_start_matches('\u{feff}'))?;
    let mut out = Vec::new();
    let arr = val
        .get("Cheats")
        .or_else(|| val.get("cheats"))
        .and_then(|v| v.as_array())
        .or_else(|| val.as_array());
    if let Some(items) = arr {
        for item in items {
            let name = item
                .get("Name")
                .or_else(|| item.get("name"))
                .and_then(|v| v.as_str())
                .unwrap_or("Cheat")
                .to_string();
            let mut writes = Vec::new();
            if let Some(offsets) = item
                .get("Offsets")
                .or_else(|| item.get("offsets"))
                .and_then(|v| v.as_array())
            {
                for off in offsets {
                    let addr_s = off
                        .get("Offset")
                        .or_else(|| off.get("address"))
                        .and_then(|v| v.as_str())
                        .unwrap_or("");
                    let val_s = off
                        .get("Value")
                        .or_else(|| off.get("value"))
                        .and_then(|v| v.as_str())
                        .unwrap_or("");
                    if let Ok(addr) =
                        u64::from_str_radix(addr_s.trim().trim_start_matches("0x"), 16)
                    {
                        let hex: String = val_s.chars().filter(|c| c.is_ascii_hexdigit()).collect();
                        let bytes: Vec<u8> = hex
                            .as_bytes()
                            .as_chunks::<2>()
                            .0
                            .iter()
                            .filter_map(|p| {
                                u8::from_str_radix(std::str::from_utf8(p).ok()?, 16).ok()
                            })
                            .collect();
                        if !bytes.is_empty() {
                            writes.push((addr, bytes));
                        }
                    }
                }
            }
            out.push(Ps3CheatEntry { name, writes });
        }
    }
    Ok(out)
}

/// Queries Sony CDN XML for official PS3 title update `.pkg` links using
/// `moddeck_core::game_updates::parse_title_patch_xml`.
pub fn fetch_ps3_game_updates(title_id: &str) -> Result<Vec<(String, String, String)>> {
    let tid = title_id.trim().to_ascii_uppercase();
    if tid.len() != 9 || !tid.chars().all(|c| c.is_ascii_alphanumeric()) {
        bail!("PS3 Title ID must be 9 alphanumeric chars (e.g. BLUS30377), got {title_id:?}");
    }
    let url = format!("https://a0.ww.np.dl.playstation.net/tpl/np/{tid}/{tid}-ver.xml");
    // Sony's PS3 update CDN uses a legacy internal CA, matching C# `TlsStrictChecks`.
    let client = reqwest::blocking::Client::builder()
        .timeout(Duration::from_secs(15))
        .danger_accept_invalid_certs(true)
        .user_agent("ModDeck-Updates")
        .build()?;
    let resp = client.get(&url).send()?.error_for_status()?;
    let bytes = read_body_capped(resp, MAX_TEXT_BYTES, "Sony CDN title-update response")?;
    let xml = String::from_utf8_lossy(&bytes).into_owned();
    let patch = moddeck_core::game_updates::try_parse(&xml)
        .ok_or_else(|| anyhow::anyhow!("Sony CDN returned no valid titlepatch XML for {tid}"))?;
    let mut out = Vec::new();
    if let Some(tag) = patch.tag {
        for pkg in tag.package {
            let ver = pkg.version.unwrap_or_else(|| "?".into());
            let size = pkg.size.unwrap_or_else(|| "?".into());
            let pkg_url = pkg.url.unwrap_or_default();
            out.push((ver, size, pkg_url));
        }
    }
    Ok(out)
}

fn validate_hex_32(label: &str, raw: &str) -> Result<String> {
    let clean: String = raw
        .chars()
        .filter(|c| !c.is_whitespace() && *c != '-' && *c != ':')
        .collect();
    if clean.len() != 32 || !clean.chars().all(|c| c.is_ascii_hexdigit()) {
        bail!(
            "{label} must be exactly 32 hexadecimal characters (got {} chars)",
            clean.len()
        );
    }
    Ok(clean.to_ascii_uppercase())
}

pub fn parse_cpursx_html(html: &str) -> ConsoleTemps {
    let plain = strip_html_tags(html);
    let cpu_c = extract_temp_after(&plain, "CPU:");
    let gpu_c = extract_temp_after(&plain, "RSX:");
    let fan_percent = extract_percent_after(&plain, "FAN:");
    let summary = plain
        .split_whitespace()
        .collect::<Vec<_>>()
        .join(" ")
        .chars()
        .take(160)
        .collect();
    ConsoleTemps {
        cpu_c,
        gpu_c,
        fan_percent,
        raw_summary: summary,
    }
}

pub fn parse_ps3mapi_info(html: &str) -> (String, Option<String>, Option<String>) {
    let plain = strip_html_tags(html);
    let firmware = extract_line_token(&plain, "Firmware:")
        .or_else(|| extract_line_token(&plain, "CFW:"))
        .unwrap_or_else(|| "PS3 webMAN MOD".to_string());
    let idps = extract_hex_token(&plain, "IDPS:");
    let psid = extract_hex_token(&plain, "PSID:");
    (firmware, idps, psid)
}

pub fn parse_games_html(base_url: &str, html: &str) -> Vec<ConsoleGameEntry> {
    let mut out = Vec::new();
    let lower = html.to_ascii_lowercase();
    let mut cursor = 0usize;
    while let Some(rel_idx) = lower[cursor..].find("href=\"/mount.ps3") {
        let start = cursor + rel_idx + 6; // after href="
        let Some(end_rel) = html[start..].find('"') else {
            break;
        };
        let href = &html[start..start + end_rel];
        let path = href.strip_prefix("/mount.ps3").unwrap_or(href).to_string();

        // Try to pull the anchor inner text as the game title.
        let after_quote = start + end_rel + 1;
        let title = if let Some(gt) = html[after_quote..].find('>') {
            let text_start = after_quote + gt + 1;
            let text_end = html[text_start..]
                .find("</a>")
                .map(|i| text_start + i)
                .unwrap_or(text_start);
            let stripped = strip_html_tags(&html[text_start..text_end])
                .trim()
                .to_string();
            if stripped.is_empty() {
                path.rsplit('/').next().unwrap_or(&path).to_string()
            } else {
                stripped
            }
        } else {
            path.rsplit('/').next().unwrap_or(&path).to_string()
        };

        let title_id = extract_title_id(&path).unwrap_or_default();
        out.push(ConsoleGameEntry {
            title,
            title_id,
            path,
            mount_url: Some(format!("{base_url}{href}")),
            cover_url: None,
        });
        cursor = after_quote;
    }
    out
}

fn parse_ps3mapi_hex_dump(html: &str, expected_len: usize) -> Result<Vec<u8>> {
    // webMAN `/getmem.ps3mapi` returns a textarea or plain hex bytes. Scope the
    // scan to the textarea payload when present, so surrounding labels/error
    // pages containing `a-f`/digits cannot inject nibbles into the payload.
    let lower = html.to_ascii_lowercase();
    let payload: &str = if let Some(tag) = lower.find("<textarea") {
        let content_start = lower[tag..]
            .find('>')
            .map(|i| tag + i + 1)
            .unwrap_or(html.len());
        let content_end = lower[content_start.min(html.len())..]
            .find("</textarea>")
            .map(|i| content_start + i)
            .unwrap_or(html.len());
        &html[content_start.min(html.len())..content_end]
    } else {
        html
    };
    let plain = strip_html_tags(payload);
    let hex_only: String = plain.chars().filter(|c| c.is_ascii_hexdigit()).collect();
    if hex_only.len() != expected_len * 2 {
        bail!(
            "PS3MAPI returned {} hex digits, expected {} for a {}-byte read",
            hex_only.len(),
            expected_len * 2,
            expected_len
        );
    }
    let mut bytes = Vec::with_capacity(expected_len);
    for chunk in hex_only.as_bytes().as_chunks::<2>().0 {
        let s = std::str::from_utf8(chunk)?;
        bytes.push(u8::from_str_radix(s, 16)?);
    }
    Ok(bytes)
}

fn strip_html_tags(input: &str) -> String {
    let mut out = String::with_capacity(input.len());
    let mut in_tag = false;
    for ch in input.chars() {
        match ch {
            '<' => {
                in_tag = true;
                out.push(' ');
            }
            '>' => in_tag = false,
            _ if !in_tag => out.push(ch),
            _ => {}
        }
    }
    out
}

fn extract_temp_after(text: &str, label: &str) -> Option<u32> {
    let idx = text.find(label)?;
    let rest = text[idx + label.len()..].trim_start();
    let digits: String = rest.chars().take_while(|c| c.is_ascii_digit()).collect();
    let value = digits.parse::<u32>().ok()?;
    // Plausible console temperature range; anything else is a parsing artifact.
    (value <= 150).then_some(value)
}

fn extract_percent_after(text: &str, label: &str) -> Option<u32> {
    let idx = text.find(label)?;
    let rest = text[idx + label.len()..].trim_start();
    let digits: String = rest.chars().take_while(|c| c.is_ascii_digit()).collect();
    let value = digits.parse::<u32>().ok()?;
    (value <= 100).then_some(value)
}

fn extract_line_token(text: &str, label: &str) -> Option<String> {
    let idx = text.find(label)?;
    let rest = text[idx + label.len()..].trim_start();
    let token = rest
        .split_whitespace()
        .take(3)
        .collect::<Vec<_>>()
        .join(" ");
    if token.is_empty() { None } else { Some(token) }
}

fn extract_hex_token(text: &str, label: &str) -> Option<String> {
    let idx = text.find(label)?;
    let rest = text[idx + label.len()..].trim_start();
    let hex: String = rest
        .chars()
        .take_while(|c| c.is_ascii_hexdigit() || *c == ' ' || *c == '-')
        .filter(|c| c.is_ascii_hexdigit())
        .take(32)
        .collect();
    if hex.len() >= 16 { Some(hex) } else { None }
}

fn extract_title_id(path: &str) -> Option<String> {
    for part in path.split(['/', '[', ']', ' ', '_', '-']) {
        // Byte-based ASCII checks: `part.len()` is a byte length, so slicing
        // `part[..4]` on a non-ASCII 9-byte segment would panic.
        let b = part.as_bytes();
        if b.len() == 9
            && b[..4].iter().all(|c| c.is_ascii_uppercase())
            && b[4..].iter().all(|c| c.is_ascii_digit())
        {
            return Some(part.to_string());
        }
    }
    None
}

fn percent_encode_query(input: &str) -> String {
    let mut out = String::with_capacity(input.len());
    for b in input.bytes() {
        match b {
            b'A'..=b'Z' | b'a'..=b'z' | b'0'..=b'9' | b'-' | b'_' | b'.' | b'~' => {
                out.push(b as char);
            }
            b' ' => out.push_str("%20"),
            _ => out.push_str(&format!("%{b:02X}")),
        }
    }
    out
}

fn percent_encode_path(input: &str) -> String {
    let mut out = String::with_capacity(input.len());
    for b in input.bytes() {
        match b {
            b'A'..=b'Z' | b'a'..=b'z' | b'0'..=b'9' | b'-' | b'_' | b'.' | b'~' | b'/' => {
                out.push(b as char);
            }
            _ => out.push_str(&format!("%{b:02X}")),
        }
    }
    out
}

#[cfg(test)]
mod tests {
    use super::*;

    #[test]
    fn extract_title_id_is_byte_safe_on_non_ascii() {
        assert_eq!(
            extract_title_id("/dev_hdd0/GAMES/BLUS30377-[MW2]"),
            Some("BLUS30377".to_string())
        );
        // 9 bytes whose char boundaries do not fall at byte 4 (would panic on
        // the old `&str[..4]` slice).
        assert_eq!(extract_title_id("€€€"), None);
        assert_eq!(extract_title_id("/games/BLéS30377"), None);
    }

    #[test]
    fn ps3mapi_hex_dump_scopes_to_textarea_and_enforces_length() {
        assert_eq!(
            parse_ps3mapi_hex_dump("<textarea>DEADBEEF</textarea>", 4).unwrap(),
            vec![0xDE, 0xAD, 0xBE, 0xEF]
        );
        // Labels outside the textarea must not inject nibbles.
        let html = "<div>Firmware: 4.91 ABCDEF0123</div><textarea>DEADBEEF</textarea>";
        assert_eq!(parse_ps3mapi_hex_dump(html, 4).unwrap().len(), 4);
        // Plain (non-textarea) responses still parse.
        assert_eq!(
            parse_ps3mapi_hex_dump("DEADBEEF", 4).unwrap(),
            vec![0xDE, 0xAD, 0xBE, 0xEF]
        );
        // Short payloads error instead of silently truncating.
        assert!(parse_ps3mapi_hex_dump("<textarea>DEAD</textarea>", 4).is_err());
    }

    #[test]
    fn set_memory_rejects_empty_and_oversized_payloads() {
        let wm = WebManClient::new("127.0.0.1", 1).unwrap();
        assert!(wm.set_memory(1, 0x1000, &[]).is_err());
        let big = vec![0u8; 64 * 1024 + 1];
        assert!(wm.set_memory(1, 0x1000, &big).is_err());
    }

    #[test]
    fn mount_game_rejects_traversal_segments() {
        let wm = WebManClient::new("127.0.0.1", 1).unwrap();
        assert!(wm.mount_game("/dev_hdd0/../../reboot.ps3").is_err());
        assert!(wm.mount_game("../../shutdown.ps3").is_err());
    }

    #[test]
    fn new_rejects_host_injection() {
        assert!(WebManClient::new("10.0.0.5?x", 80).is_err());
        assert!(WebManClient::new("http://10.0.0.5/foo/bar", 80).is_err());
        assert!(WebManClient::new("http://user:pw@10.0.0.5", 80).is_err());
        assert!(WebManClient::new("", 80).is_err());
        assert!(WebManClient::new("127.0.0.1", 8080).is_ok());
        assert!(WebManClient::new("http://127.0.0.1", 0).is_ok());
    }
}
