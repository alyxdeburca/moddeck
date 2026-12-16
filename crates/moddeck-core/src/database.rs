//! Database client (Rust port of `src/ModDeck Mono/Database/Client/DatabaseClient.cs`).
//!
//! Parity notes:
//! - Strict TLS + 30 s per-request timeout (C# `HttpExtensions.CreateStrictHttpClient`).
//! - `User-Agent: ModDeck/<version>` targeting `https://db.modco.ie`.
//! - `fetch_*` methods mirror the C# fetchers 1:1, returning typed DTOs.

use crate::models::*;
use crate::urls;
use anyhow::{Context, Result};

/// Blocking HTTP client (the CLI and tests drive the domain synchronously;
/// the GPUI app wraps calls in background tasks, PLAN.md §7).
pub struct DatabaseClient {
    http: reqwest::blocking::Client,
}

impl Default for DatabaseClient {
    fn default() -> Self {
        Self::new()
    }
}

impl DatabaseClient {
    /// Creates a strict TLS client with a 30 s timeout and ModDeck User-Agent.
    pub fn new() -> Self {
        let http = reqwest::blocking::Client::builder()
            .timeout(std::time::Duration::from_secs(30))
            .user_agent(concat!("ModDeck/", env!("CARGO_PKG_VERSION")))
            .build()
            .expect("reqwest client builds with rustls");
        Self { http }
    }

    /// The error context for a parse failure: at most 120 characters, cut on
    /// a character boundary (a non-JSON error page may carry multi-byte
    /// characters, and a byte-index slice would panic).
    fn context_head(text: &str) -> String {
        text.chars().take(120).collect()
    }

    fn fetch<T: serde::de::DeserializeOwned>(&self, url: &str) -> Result<T> {
        let text = self
            .http
            .get(url)
            .send()
            .with_context(|| format!("GET {url} failed"))?
            .error_for_status()
            .with_context(|| format!("GET {url} returned an error status"))?
            .text()
            .with_context(|| format!("reading body of {url}"))?;
        let trimmed = text.trim_start_matches('\u{feff}');
        serde_json::from_str(trimmed).with_context(|| {
            format!(
                "parsing {url} (first bytes: {:?})",
                Self::context_head(trimmed)
            )
        })
    }

    /// `GET status.txt` (plain text status marker).
    pub fn fetch_status_text(&self) -> Result<String> {
        Ok(self
            .http
            .get(urls::STATUS_CHECK)
            .send()?
            .error_for_status()?
            .text()?)
    }

    pub fn fetch_categories(&self) -> Result<CategoriesData> {
        self.fetch(urls::CATEGORIES_DATA)
    }

    pub fn fetch_favorite_games(&self) -> Result<FavoriteGamesData> {
        self.fetch(urls::FAVORITE_GAMES_DATA)
    }

    pub fn fetch_favorite_mods(&self) -> Result<FavoriteModsData> {
        self.fetch(urls::FAVORITE_MODS_DATA)
    }

    pub fn fetch_game_mods_ps3(&self) -> Result<ModsData> {
        self.fetch(urls::GAME_MODS_DATA_PS3)
    }

    pub fn fetch_homebrew_ps3(&self) -> Result<ModsData> {
        self.fetch(urls::HOMEBREW_DATA_PS3)
    }

    pub fn fetch_resources_ps3(&self) -> Result<ModsData> {
        self.fetch(urls::RESOURCES_DATA_PS3)
    }

    pub fn fetch_packages_ps3(&self, which: PackagesKind) -> Result<PackagesData> {
        let url = match which {
            PackagesKind::Avatars => urls::PACKAGES_AVATARS_DATA_PS3,
            PackagesKind::Demos => urls::PACKAGES_DEMOS_DATA_PS3,
            PackagesKind::Dlcs => urls::PACKAGES_DLCS_DATA_PS3,
            PackagesKind::Games => urls::PACKAGES_GAMES_DATA_PS3,
            PackagesKind::Themes => urls::PACKAGES_THEMES_DATA_PS3,
        };
        self.fetch(url)
    }

    pub fn fetch_games_data_ps3(&self) -> Result<GamesDataPs3> {
        self.fetch(urls::GAMES_DATA_PS3)
    }

    pub fn fetch_homebrew_ps4(&self) -> Result<AppsData> {
        self.fetch(urls::HOMEBREW_DATA_PS4)
    }

    pub fn fetch_game_mods_x360(&self) -> Result<ModsData> {
        self.fetch(urls::GAME_MODS_DATA_XBOX)
    }

    pub fn fetch_homebrew_x360(&self) -> Result<ModsData> {
        self.fetch(urls::HOMEBREW_DATA_XBOX)
    }

    pub fn fetch_trainers_x360(&self) -> Result<TrainersData> {
        self.fetch(urls::TRAINERS_DATA_XBOX)
    }

    pub fn fetch_game_saves(&self) -> Result<GameSavesData> {
        self.fetch(urls::GAME_SAVES_DATA)
    }

    pub fn fetch_stats(&self) -> Result<StatsData> {
        self.fetch(urls::STATS_DATA)
    }

    /// Fetches ModDeck's own GitHub Releases for the Dashboard Change Log panel
    /// (`https://api.github.com/repos/alyxdeburca/moddeck/releases`).
    pub fn fetch_moddeck_releases(&self) -> Result<Vec<ModDeckGitHubRelease>> {
        let text = self
            .http
            .get(urls::MODDECK_GITHUB_RELEASES)
            .header("Accept", "application/vnd.github+json")
            .header("User-Agent", "ModDeck")
            .send()
            .context("GET ModDeck GitHub releases failed")?
            .error_for_status()
            .context("ModDeck GitHub releases returned error status")?
            .text()
            .context("reading ModDeck GitHub releases body")?;
        let releases: Vec<ModDeckGitHubRelease> =
            serde_json::from_str(&text).context("parsing ModDeck GitHub releases JSON")?;
        Ok(releases.into_iter().filter(|r| !r.draft).collect())
    }

    /// Fetches the latest ModDeck GitHub Release JSON raw body (for `ModDeckUpdater`).
    pub fn fetch_latest_moddeck_release_json(&self) -> Result<String> {
        let text = self
            .http
            .get(urls::MODDECK_LATEST_RELEASE_API)
            .header("Accept", "application/vnd.github+json")
            .header("User-Agent", "ModDeck-Updater")
            .send()
            .context("GET latest ModDeck release failed")?
            .error_for_status()
            .context("latest ModDeck release returned error status")?
            .text()
            .context("reading latest ModDeck release body")?;
        Ok(text)
    }

    /// Fetches raw Xbox 360 Title IDs JSON map.
    pub fn fetch_title_ids_x360(&self) -> Result<serde_json::Value> {
        self.fetch(urls::GAME_TITLE_IDS_XBOX)
    }
}

/// GitHub Release item used by the Dashboard Change Log panel.
#[derive(Debug, Clone, Default, serde::Serialize, serde::Deserialize)]
pub struct ModDeckGitHubRelease {
    #[serde(default)]
    pub tag_name: String,
    #[serde(default)]
    pub name: Option<String>,
    #[serde(default)]
    pub body: Option<String>,
    #[serde(default)]
    pub html_url: String,
    #[serde(default)]
    pub published_at: Option<String>,
    #[serde(default)]
    pub draft: bool,
    #[serde(default)]
    pub prerelease: bool,
}

/// Cleans GitHub release Markdown into plain readable bullets for the Change Log card.
pub fn clean_release_markdown(body: &str) -> String {
    let mut lines = Vec::new();
    for raw in body.lines() {
        let line = raw.trim();
        if line.is_empty() {
            if !lines.is_empty() && lines.last().map(String::as_str) != Some("") {
                lines.push(String::new());
            }
            continue;
        }
        let cleaned = line
            .trim_start_matches('#')
            .trim()
            .replace("**", "")
            .replace('`', "");
        if let Some(rest) = cleaned
            .strip_prefix("- ")
            .or_else(|| cleaned.strip_prefix("* "))
        {
            lines.push(format!("• {rest}"));
        } else {
            lines.push(cleaned);
        }
    }
    while lines.last().map(String::as_str) == Some("") {
        lines.pop();
    }
    lines.join("\n")
}

/// Which PS3 package store to fetch.
#[derive(Debug, Clone, Copy)]
pub enum PackagesKind {
    Avatars,
    Demos,
    Dlcs,
    Games,
    Themes,
}

#[cfg(test)]
mod context_head_tests {
    use super::*;

    #[test]
    fn truncates_on_a_char_boundary() {
        assert_eq!(DatabaseClient::context_head(""), "");
        assert_eq!(DatabaseClient::context_head("abc"), "abc");
        // 130 'é' characters: a byte-index slice at 120 used to panic here.
        let body = "é".repeat(130);
        let head = DatabaseClient::context_head(&body);
        assert_eq!(head.chars().count(), 120);
        assert_eq!(head, "é".repeat(120));
    }
}
