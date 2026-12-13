//! PS3 webMAN MOD + PS3MAPI HTTP client (PLAN.md §9.1).
//!
//! Covers both parity features (`WebManPs3ConsoleControl`, `WebManGamesPage`,
//! `WebManMountUrls`) AND the previously blocked TODO.MD §3 features:
//! - PS3MAPI IDPS & PSID **get and set** (`/setidps.ps3mapi`)
//! - PS3MAPI process memory **getmem / setmem** (`/getmem.ps3mapi`, `/setmem.ps3mapi`)
//!   for applying game cheats and memory patches live.

use std::time::Duration;

use anyhow::{Context, Result, bail};
use moddeck_core::console_service::{
    BuzzerMode, ConsoleGameEntry, ConsoleInfo, ConsolePowerAction, ConsoleTemps, LedColor, LedMode,
};
use moddeck_core::enums::Platform;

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
            host.trim_end_matches('/').to_string()
        } else if port == 0 || port == 80 {
            format!("http://{host}")
        } else {
            format!("http://{host}:{port}")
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
        let resp = self
            .http
            .get(&url)
            .send()
            .with_context(|| format!("GET {url}"))?
            .error_for_status()
            .with_context(|| format!("HTTP error from {url}"))?;
        Ok(resp.text()?)
    }

    fn get_bytes(&self, path_and_query: &str) -> Result<Vec<u8>> {
        let url = format!("{}{}", self.base_url, path_and_query);
        let resp = self
            .http
            .get(&url)
            .send()
            .with_context(|| format!("GET {url}"))?
            .error_for_status()
            .with_context(|| format!("HTTP error from {url}"))?;
        Ok(resp.bytes()?.to_vec())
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
        let hex: String = data.iter().map(|b| format!("{b:02X}")).collect();
        let _ = self.get_text(&format!(
            "/setmem.ps3mapi?proc={pid}&addr={address:X}&val={hex}"
        ))?;
        Ok(())
    }

    /// Captures a BMP/PNG screenshot from XMB via `/xmb.ps3$screenshot_xmb` or `/screenshot.ps3`.
    pub fn capture_screenshot(&self) -> Result<Vec<u8>> {
        self.get_bytes("/screenshot.ps3")
    }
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
    // webMAN `/getmem.ps3mapi` returns a textarea or plain hex bytes; extract contiguous hex pairs.
    let plain = strip_html_tags(html);
    let hex_only: String = plain.chars().filter(|c| c.is_ascii_hexdigit()).collect();
    let mut bytes = Vec::with_capacity(expected_len);
    for chunk in hex_only.as_bytes().as_chunks::<2>().0 {
        if bytes.len() >= expected_len {
            break;
        }
        let s = std::str::from_utf8(chunk)?;
        bytes.push(u8::from_str_radix(s, 16)?);
    }
    if bytes.is_empty() {
        bail!("no memory bytes returned by PS3MAPI");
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
    digits.parse::<u32>().ok()
}

fn extract_percent_after(text: &str, label: &str) -> Option<u32> {
    let idx = text.find(label)?;
    let rest = text[idx + label.len()..].trim_start();
    let digits: String = rest.chars().take_while(|c| c.is_ascii_digit()).collect();
    digits.parse::<u32>().ok()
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
        if part.len() == 9
            && part[..4].chars().all(|c| c.is_ascii_uppercase())
            && part[4..].chars().all(|c| c.is_ascii_digit())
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
