//! Headless ModDeck driver (PLAN.md §8).
//!
//! `fetch <key>`   — fetch a database endpoint and print the parsed DTO as
//!                   pretty JSON (proves the Rust DTOs parse the live payload).
//! `dump-fixtures <dir>` — fetch every FETCHABLE endpoint into <dir>/<key>.json
//!                   for the fixture-based parity tests.
//! `fetchable`     — list the fetch keys.

use std::process::ExitCode;

use moddeck_core::{database::DatabaseClient, urls};

fn client() -> DatabaseClient {
    DatabaseClient::new()
}

/// Parse a fetch key into its DTO as `serde_json::Value` (typed first, then
/// re-serialized, so the output proves a full parse → DTO → JSON cycle).
fn fetch_value(key: &str) -> anyhow::Result<serde_json::Value> {
    let c = client();
    use moddeck_core::database::PackagesKind;
    let value = match key {
        "categories" => serde_json::to_value(c.fetch_categories()?)?,
        "favorite-games" => serde_json::to_value(c.fetch_favorite_games()?)?,
        "favorite-mods" => serde_json::to_value(c.fetch_favorite_mods()?)?,
        "ps3/game-mods" => serde_json::to_value(c.fetch_game_mods_ps3()?)?,
        "ps3/homebrew" => serde_json::to_value(c.fetch_homebrew_ps3()?)?,
        "ps3/resources" => serde_json::to_value(c.fetch_resources_ps3()?)?,
        "ps3/packages/games" => serde_json::to_value(c.fetch_packages_ps3(PackagesKind::Games)?)?,
        "ps3/packages/avatars" => {
            serde_json::to_value(c.fetch_packages_ps3(PackagesKind::Avatars)?)?
        }
        "ps3/packages/demos" => serde_json::to_value(c.fetch_packages_ps3(PackagesKind::Demos)?)?,
        "ps3/packages/dlcs" => serde_json::to_value(c.fetch_packages_ps3(PackagesKind::Dlcs)?)?,
        "ps3/packages/themes" => serde_json::to_value(c.fetch_packages_ps3(PackagesKind::Themes)?)?,
        "ps3/cheats/games" => serde_json::to_value(c.fetch_games_data_ps3()?)?,
        "ps4/homebrew" => serde_json::to_value(c.fetch_homebrew_ps4()?)?,
        "xbox360/game-mods" => serde_json::to_value(c.fetch_game_mods_x360()?)?,
        "xbox360/homebrew" => serde_json::to_value(c.fetch_homebrew_x360()?)?,
        "xbox360/trainers" => serde_json::to_value(c.fetch_trainers_x360()?)?,
        "stats" => serde_json::to_value(c.fetch_stats()?)?,
        other => anyhow::bail!("unknown fetch key: {other} (see `fetchable`)"),
    };
    Ok(value)
}

fn run() -> anyhow::Result<ExitCode> {
    let mut args = std::env::args().skip(1);
    let cmd = args.next().unwrap_or_default();

    match cmd.as_str() {
        "fetch" => {
            let key = args.next().ok_or_else(|| {
                anyhow::anyhow!("usage: moddeck-cli fetch <key> (see `fetchable`)")
            })?;
            let value = fetch_value(&key)?;
            println!("{}", serde_json::to_string_pretty(&value)?);
        }
        "fetchable" => {
            for (key, url) in urls::FETCHABLE {
                println!("{key:24} {url}");
            }
        }
        "dump-fixtures" => {
            let dir = args
                .next()
                .unwrap_or_else(|| "tests/fixtures/db".to_string());
            std::fs::create_dir_all(&dir)?;
            for (key, url) in urls::FETCHABLE {
                let path = format!("{dir}/{key}.json");
                if let Some(parent) = std::path::Path::new(&path).parent() {
                    std::fs::create_dir_all(parent)?;
                }
                let text = reqwest::blocking::get((*url).to_string())?
                    .error_for_status()?
                    .text()?;
                std::fs::write(&path, &text)?;
                println!("wrote {path} ({} bytes)", text.len());
            }
        }
        other => {
            eprintln!(
                "moddeck-cli v{} ({})",
                env!("CARGO_PKG_VERSION"),
                moddeck_core::APP_NAME
            );
            eprintln!("usage: moddeck-cli <fetch|fetchable|dump-fixtures> [args]");
            if !other.is_empty() {
                anyhow::bail!("unknown command: {other}");
            }
            return Ok(ExitCode::from(2));
        }
    }
    Ok(ExitCode::SUCCESS)
}

fn main() -> ExitCode {
    match run() {
        Ok(code) => code,
        Err(err) => {
            eprintln!("error: {err:#}");
            ExitCode::FAILURE
        }
    }
}
