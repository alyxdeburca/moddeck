//! Database client (Rust port of `src/ModDeck Mono/Database/Client/DatabaseClient.cs`).
//!
//! Parity notes:
//! - Strict TLS + 30 s per-request timeout (C# `HttpExtensions.CreateStrictHttpClient`).
//! - Same `User-Agent` (`ArisenStudio-Database`) so the host sees identical traffic.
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
    /// Port of the C# constructor: strict client, 30 s timeout, fixed UA.
    pub fn new() -> Self {
        let http = reqwest::blocking::Client::builder()
            .timeout(std::time::Duration::from_secs(30))
            .user_agent("ArisenStudio-Database")
            .build()
            .expect("reqwest client builds with rustls");
        Self { http }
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
        serde_json::from_str(&text).with_context(|| {
            format!(
                "parsing {url} (first bytes: {:?})",
                &text[..text.len().min(120)]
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
