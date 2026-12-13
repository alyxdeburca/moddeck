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
        "game-saves" => serde_json::to_value(c.fetch_game_saves()?)?,
        "moddeck-releases" => serde_json::to_value(c.fetch_moddeck_releases()?)?,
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
        "l10n-audit" => {
            let rows = moddeck_core::l10n::audit_embedded_languages();
            for row in rows {
                println!(
                    "{:6} {:22} entries={:4} missing_from_en={:4} problem={}",
                    row.culture,
                    row.display_name,
                    row.entry_count,
                    row.missing_from_english,
                    row.problem.as_deref().unwrap_or("none")
                );
            }
        }
        "ps3-sfo" => {
            let path = args
                .next()
                .ok_or_else(|| anyhow::anyhow!("usage: moddeck-cli ps3-sfo <PARAM.SFO>"))?;
            let sfo = moddeck_consoles::ps3::ParamSfo::from_file(std::path::Path::new(&path))?;
            for (k, v) in &sfo.entries {
                println!("{k} = {v:?}");
            }
        }
        "ps3-ls" => {
            let host = args.next().ok_or_else(|| {
                anyhow::anyhow!("usage: moddeck-cli ps3-ls <host> [remote_dir] [port]")
            })?;
            let dir = args.next().unwrap_or_else(|| "/dev_hdd0".to_string());
            let port = args
                .next()
                .and_then(|s| s.parse::<u16>().ok())
                .unwrap_or(21);
            use moddeck_core::console_service::ConsoleFileService;
            let mut ftp = moddeck_consoles::ps3::ConsoleFtpSession::connect(
                moddeck_consoles::ps3::FtpConfig::ps3(host, port, "anonymous", "anonymous"),
            )?;
            for entry in ftp.list_dir(&dir)? {
                let kind = if entry.is_dir { "DIR " } else { "FILE" };
                println!("{kind} {:>10}  {}", entry.size, entry.full_path);
            }
            ftp.quit();
        }
        "ps3-webman" => {
            let host = args
                .next()
                .ok_or_else(|| anyhow::anyhow!("usage: moddeck-cli ps3-webman <host> [port]"))?;
            let port = args
                .next()
                .and_then(|s| s.parse::<u16>().ok())
                .unwrap_or(80);
            let wm = moddeck_consoles::ps3::WebManClient::new(&host, port)?;
            let info = wm.fetch_console_info()?;
            println!("{}", serde_json::to_string_pretty(&info)?);
        }
        "xbox-ls" => {
            let host = args.next().ok_or_else(|| {
                anyhow::anyhow!("usage: moddeck-cli xbox-ls <host> [remote_dir] [port]")
            })?;
            let dir = args.next().unwrap_or_else(|| r"Hdd1:\".to_string());
            let port = args
                .next()
                .and_then(|s| s.parse::<u16>().ok())
                .unwrap_or(moddeck_consoles::xbox360::DEFAULT_XBDM_PORT);
            use moddeck_core::console_service::ConsoleFileService;
            let mut xbdm = moddeck_consoles::xbox360::XbdmClient::connect(
                moddeck_consoles::xbox360::XbdmConfig::new(host, port),
            )?;
            for entry in xbdm.list_dir(&dir)? {
                let kind = if entry.is_dir { "DIR " } else { "FILE" };
                println!("{kind} {:>10}  {}", entry.size, entry.full_path);
            }
            xbdm.bye();
        }
        "xbox-resign" => {
            let path = args.next().ok_or_else(|| {
                anyhow::anyhow!(
                    "usage: moddeck-cli xbox-resign <save_file> <profile_id_hex> [console_id_hex] [device_id_hex]"
                )
            })?;
            let profile = args
                .next()
                .ok_or_else(|| anyhow::anyhow!("missing profile_id_hex (16 hex chars)"))?;
            let console = args.next();
            let device = args.next();
            let ids = moddeck_consoles::xbox360::StfsResignIds::from_hex(
                &profile,
                console.as_deref(),
                device.as_deref(),
            )?;
            let (mut bytes, before) =
                moddeck_consoles::xbox360::stfs::read_stfs_file(std::path::Path::new(&path))?;
            let after = moddeck_consoles::xbox360::resign_stfs_in_place(&mut bytes, &ids)?;
            std::fs::write(&path, &bytes)?;
            println!(
                "Resigned {} ({}) profile {} -> {} (hash valid: {})",
                before.title_name,
                before.title_id_hex(),
                before.profile_id_hex(),
                after.profile_id_hex(),
                after.header_hash_valid()
            );
        }
        "scan" => {
            let prefix = args
                .next()
                .unwrap_or_else(moddeck_consoles::discovery::detect_lan_prefix);
            eprintln!("Scanning {prefix}.1..254 for PS3, PS4, and Xbox 360 consoles...");
            let found = moddeck_consoles::discovery::scan_lan_subnet(
                &prefix,
                moddeck_consoles::discovery::ScanTarget::All,
            );
            println!("{}", serde_json::to_string_pretty(&found)?);
        }
        "ps4-install" => {
            let host = args.next().ok_or_else(|| {
                anyhow::anyhow!("usage: moddeck-cli ps4-install <ps4_host> <url_or_local_pkg>")
            })?;
            let pkg = args
                .next()
                .ok_or_else(|| anyhow::anyhow!("missing package URL or local .pkg path"))?;
            let rpi = moddeck_consoles::ps4::Ps4RemotePkgClient::new(
                &host,
                moddeck_consoles::ps4::DEFAULT_PS4_RPI_PORT,
            )?;
            if pkg.starts_with("http://") || pkg.starts_with("https://") {
                let resp = rpi.install_from_urls(&[pkg])?;
                println!("{}", serde_json::to_string_pretty(&resp)?);
            } else {
                let (resp, _srv) = rpi.install_local_pkg(std::path::Path::new(&pkg), None)?;
                println!("{}", serde_json::to_string_pretty(&resp)?);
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
