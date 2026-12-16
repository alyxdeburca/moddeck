//! Headless ModDeck driver.
//!
//! `fetch <key>`   — fetch a database endpoint and print the parsed DTO as
//!                   pretty JSON (proves the Rust DTOs parse the live payload).
//! `dump-fixtures <dir>` — fetch every FETCHABLE endpoint into <dir>/<key>.json
//!                   for the fixture-based parity tests.
//! `fetchable`     — list the fetch keys.
//!
//! Run `moddeck-cli --help` for the full subcommand list.

use std::io::Write as _;
use std::path::Path;
use std::process::ExitCode;
use std::time::Duration;

use anyhow::Context;
use moddeck_core::{database::DatabaseClient, urls};

/// Prints a line to stdout. A closed stdout (e.g. the output is piped into
/// `head` and the pipe breaks early) is treated as a clean exit instead of
/// panicking.
macro_rules! outln {
    ($($arg:tt)*) => {
        if writeln!(std::io::stdout(), $($arg)*).is_err() {
            std::process::exit(0);
        }
    };
}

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

/// Full usage text listing every implemented subcommand.
fn usage() -> String {
    format!(
        "moddeck-cli v{version} ({app})\n\
         \n\
         usage: moddeck-cli <COMMAND> [args]\n\
         \n\
         Commands:\n\
         \x20 fetch <key>          fetch a database endpoint and print the parsed DTO as pretty JSON (see `fetchable`)\n\
         \x20 fetchable            list the fetchable database keys\n\
         \x20 dump-fixtures [dir]  fetch every FETCHABLE endpoint into <dir>/<key>.json (default: tests/fixtures/db)\n\
         \x20 l10n-audit           audit the embedded localizations (exits non-zero when a catalog has problems)\n\
         \x20 ps3-sfo <PARAM.SFO>  dump the entries of a PlayStation 3 PARAM.SFO\n\
         \x20 ps3-ls <host> [remote_dir] [port]\n\
         \x20                      list a directory over PS3 FTP (default dir /dev_hdd0, port 21)\n\
         \x20 ps3-webman <host> [port]\n\
         \x20                      print PS3 console info via webMAN (default port 80)\n\
         \x20 xbox-ls <host> [remote_dir] [port]\n\
         \x20                      list a directory over Xbox 360 XBDM (default dir HDD:\\, port {xbdm_port})\n\
         \x20 xbox-resign <save_file> <profile_id_hex> [console_id_hex] [device_id_hex]\n\
         \x20                      re-sign an Xbox 360 STFS save in place (atomic write)\n\
         \x20 scan [prefix]        scan an IPv4 /24 subnet for consoles (default: auto-detected LAN prefix)\n\
         \x20 ps4-install <ps4_host> <url_or_local_pkg>\n\
         \x20                      install a package via the PS4 Remote Package Installer\n\
         \x20 -h, --help           print this help\n\
         \x20 -V, --version        print version\n",
        version = env!("CARGO_PKG_VERSION"),
        app = moddeck_core::APP_NAME,
        xbdm_port = moddeck_consoles::xbox360::DEFAULT_XBDM_PORT,
    )
}

/// Parses an optional trailing port argument. An absent argument yields
/// `default`; present values must be a non-zero `u16` (errors otherwise).
fn parse_port(value: Option<String>, default: u16) -> anyhow::Result<u16> {
    match value {
        None => Ok(default),
        Some(raw) => {
            let port: u16 = raw
                .trim()
                .parse()
                .map_err(|_| anyhow::anyhow!("invalid port '{raw}': expected 1-65535"))?;
            if port == 0 {
                anyhow::bail!("port must be non-zero");
            }
            Ok(port)
        }
    }
}

/// Rejects leftover positional arguments with the command's usage string.
fn reject_extra_args(
    args: &mut impl Iterator<Item = String>,
    usage_line: &str,
) -> anyhow::Result<()> {
    if let Some(extra) = args.next() {
        anyhow::bail!("unexpected extra argument '{extra}'\n{usage_line}");
    }
    Ok(())
}

/// Validates a dotted IPv4 `/24` prefix (three octets, e.g. `192.168.1`).
fn validate_lan_prefix(prefix: &str) -> anyhow::Result<()> {
    let octets = prefix.split('.').collect::<Vec<_>>();
    if octets.len() != 3
        || octets
            .iter()
            .any(|o| o.is_empty() || o.parse::<u8>().is_err())
    {
        anyhow::bail!(
            "invalid subnet prefix '{prefix}': expected a dotted IPv4 /24 prefix like '192.168.1'"
        );
    }
    Ok(())
}

/// Writes `bytes` to `dest` atomically via a sibling temp file + rename, so a
/// crash or I/O failure mid-write cannot corrupt the original file.
fn atomic_write(dest: &Path, bytes: &[u8]) -> anyhow::Result<()> {
    use std::sync::atomic::{AtomicU64, Ordering};
    static SEQ: AtomicU64 = AtomicU64::new(0);
    let name = dest.file_name().and_then(|n| n.to_str()).ok_or_else(|| {
        anyhow::anyhow!("target file name is not valid UTF-8: {}", dest.display())
    })?;
    let tmp = dest.with_file_name(format!(
        ".{name}.{}.tmp",
        SEQ.fetch_add(1, Ordering::Relaxed)
    ));
    std::fs::write(&tmp, bytes).with_context(|| format!("writing {}", tmp.display()))?;
    std::fs::rename(&tmp, dest).with_context(|| format!("replacing {}", dest.display()))?;
    Ok(())
}

/// Polls the PS4 Remote Package Installer until the task reports `success`,
/// `fail`, or an error code, streaming progress to stderr. Returns the final
/// status string and fails with a clear error on failure/unreachable host.
fn wait_for_install_task(
    rpi: &moddeck_consoles::ps4::Ps4RemotePkgClient,
    task_id: i64,
) -> anyhow::Result<String> {
    if task_id == 0 {
        anyhow::bail!("PS4 installer returned no task id; cannot track install progress");
    }
    const MAX_CONSECUTIVE_ERRORS: u32 = 30;
    let mut consecutive_errors: u32 = 0;
    loop {
        match rpi.get_task_progress(task_id) {
            Ok(progress) => {
                consecutive_errors = 0;
                if progress.error != 0 {
                    anyhow::bail!(
                        "PS4 install task {task_id} failed with error code {}",
                        progress.error
                    );
                }
                let status = progress.status.to_ascii_lowercase();
                if status == "success" || status == "fail" {
                    return Ok(progress.status);
                }
                eprintln!(
                    "install task {task_id}: {} ({}/{})",
                    progress.status, progress.transferred_total, progress.length_total
                );
            }
            Err(err) => {
                consecutive_errors += 1;
                if consecutive_errors >= MAX_CONSECUTIVE_ERRORS {
                    return Err(err.context(format!(
                        "PS4 install task {task_id} became unreachable while polling progress"
                    )));
                }
            }
        }
        std::thread::sleep(Duration::from_secs(2));
    }
}

fn run() -> anyhow::Result<ExitCode> {
    // args_os + explicit UTF-8 conversion instead of `args()` so a non-UTF-8
    // argument (e.g. a raw-byte file path) produces a clean error, not a panic.
    let argv: Vec<String> = std::env::args_os()
        .skip(1)
        .map(|a| {
            a.into_string()
                .map_err(|_| anyhow::anyhow!("command-line argument is not valid UTF-8"))
        })
        .collect::<anyhow::Result<_>>()?;
    let mut args = argv.into_iter();
    let cmd = args.next().unwrap_or_default();

    match cmd.as_str() {
        "fetch" => {
            let key = args.next().ok_or_else(|| {
                anyhow::anyhow!("usage: moddeck-cli fetch <key> (see `fetchable`)")
            })?;
            reject_extra_args(&mut args, "usage: moddeck-cli fetch <key>")?;
            let value = fetch_value(&key)?;
            outln!("{}", serde_json::to_string_pretty(&value)?);
        }
        "fetchable" => {
            reject_extra_args(&mut args, "usage: moddeck-cli fetchable")?;
            for (key, url) in urls::FETCHABLE {
                outln!("{key:24} {url}");
            }
        }
        "l10n-audit" => {
            reject_extra_args(&mut args, "usage: moddeck-cli l10n-audit")?;
            let rows = moddeck_core::l10n::audit_embedded_languages();
            let total = rows.len();
            let mut failures = 0usize;
            for row in rows {
                if row.problem.is_some() || row.missing_from_english > 0 {
                    failures += 1;
                }
                outln!(
                    "{:6} {:22} entries={:4} missing_from_en={:4} problem={}",
                    row.culture,
                    row.display_name,
                    row.entry_count,
                    row.missing_from_english,
                    row.problem.as_deref().unwrap_or("none")
                );
            }
            if failures > 0 {
                anyhow::bail!(
                    "{failures} of {total} embedded language catalog(s) failed the l10n audit (see missing_from_en/problem above)"
                );
            }
        }
        "ps3-sfo" => {
            let path = args
                .next()
                .ok_or_else(|| anyhow::anyhow!("usage: moddeck-cli ps3-sfo <PARAM.SFO>"))?;
            reject_extra_args(&mut args, "usage: moddeck-cli ps3-sfo <PARAM.SFO>")?;
            let sfo = moddeck_consoles::ps3::ParamSfo::from_file(std::path::Path::new(&path))?;
            for (k, v) in &sfo.entries {
                outln!("{k} = {v:?}");
            }
        }
        "ps3-ls" => {
            let host = args.next().ok_or_else(|| {
                anyhow::anyhow!("usage: moddeck-cli ps3-ls <host> [remote_dir] [port]")
            })?;
            let dir = args.next().unwrap_or_else(|| "/dev_hdd0".to_string());
            let port = parse_port(args.next(), 21)?;
            reject_extra_args(
                &mut args,
                "usage: moddeck-cli ps3-ls <host> [remote_dir] [port]",
            )?;
            use moddeck_core::console_service::ConsoleFileService;
            let mut ftp = moddeck_consoles::ps3::ConsoleFtpSession::connect(
                moddeck_consoles::ps3::FtpConfig::ps3(&host, port, "anonymous", "anonymous"),
            )?;
            let listed = match ftp.list_dir(&dir) {
                Ok(entries) => entries,
                Err(err) => {
                    // Always close the control connection, even on error.
                    ftp.quit();
                    return Err(err);
                }
            };
            for entry in &listed {
                let kind = if entry.is_dir { "DIR " } else { "FILE" };
                outln!("{kind} {:>10}  {}", entry.size, entry.full_path);
            }
            ftp.quit();
        }
        "ps3-webman" => {
            let host = args
                .next()
                .ok_or_else(|| anyhow::anyhow!("usage: moddeck-cli ps3-webman <host> [port]"))?;
            let port = parse_port(args.next(), 80)?;
            reject_extra_args(&mut args, "usage: moddeck-cli ps3-webman <host> [port]")?;
            let wm = moddeck_consoles::ps3::WebManClient::new(&host, port)?;
            // A dead console yields the client's best-effort default info (C#
            // parity), so reachability is checked explicitly: a failure here
            // exits non-zero instead of printing empty defaults.
            std::net::TcpStream::connect((host.as_str(), port))
                .map_err(|e| anyhow::anyhow!("cannot reach {host}:{port}: {e}"))?;
            let info = wm.fetch_console_info()?;
            outln!("{}", serde_json::to_string_pretty(&info)?);
        }
        "xbox-ls" => {
            let host = args.next().ok_or_else(|| {
                anyhow::anyhow!("usage: moddeck-cli xbox-ls <host> [remote_dir] [port]")
            })?;
            let dir = args.next().unwrap_or_else(|| r"HDD:\".to_string());
            let port = parse_port(args.next(), moddeck_consoles::xbox360::DEFAULT_XBDM_PORT)?;
            reject_extra_args(
                &mut args,
                "usage: moddeck-cli xbox-ls <host> [remote_dir] [port]",
            )?;
            use moddeck_core::console_service::ConsoleFileService;
            let mut xbdm = moddeck_consoles::xbox360::XbdmClient::connect(
                moddeck_consoles::xbox360::XbdmConfig::new(host, port),
            )?;
            let listed = match xbdm.list_dir(&dir) {
                Ok(entries) => entries,
                Err(err) => {
                    xbdm.bye();
                    return Err(err);
                }
            };
            for entry in &listed {
                let kind = if entry.is_dir { "DIR " } else { "FILE" };
                outln!("{kind} {:>10}  {}", entry.size, entry.full_path);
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
            reject_extra_args(
                &mut args,
                "usage: moddeck-cli xbox-resign <save_file> <profile_id_hex> [console_id_hex] [device_id_hex]",
            )?;
            let ids = moddeck_consoles::xbox360::StfsResignIds::from_hex(
                &profile,
                console.as_deref(),
                device.as_deref(),
            )?;
            let (mut bytes, before) =
                moddeck_consoles::xbox360::stfs::read_stfs_file(std::path::Path::new(&path))?;
            let after = moddeck_consoles::xbox360::resign_stfs_in_place(&mut bytes, &ids)?;
            // Atomic temp-file + rename so a failed write cannot destroy the
            // user's original save.
            atomic_write(std::path::Path::new(&path), &bytes)?;
            outln!(
                "Resigned {} ({}) profile {} -> {} (hash valid: {})",
                before.title_name,
                before.title_id_hex(),
                before.profile_id_hex(),
                after.profile_id_hex(),
                after.header_hash_valid()
            );
        }
        "scan" => {
            let prefix = match args.next() {
                Some(p) => {
                    validate_lan_prefix(&p)?;
                    p
                }
                None => moddeck_consoles::discovery::detect_lan_prefix(),
            };
            reject_extra_args(&mut args, "usage: moddeck-cli scan [prefix]")?;
            eprintln!("Scanning {prefix}.1..254 for PS3, PS4, and Xbox 360 consoles...");
            let found = moddeck_consoles::discovery::scan_lan_subnet(
                &prefix,
                moddeck_consoles::discovery::ScanTarget::All,
            );
            outln!("{}", serde_json::to_string_pretty(&found)?);
        }
        "ps4-install" => {
            let host = args.next().ok_or_else(|| {
                anyhow::anyhow!("usage: moddeck-cli ps4-install <ps4_host> <url_or_local_pkg>")
            })?;
            let pkg = args
                .next()
                .ok_or_else(|| anyhow::anyhow!("missing package URL or local .pkg path"))?;
            reject_extra_args(
                &mut args,
                "usage: moddeck-cli ps4-install <ps4_host> <url_or_local_pkg>",
            )?;
            let rpi = moddeck_consoles::ps4::Ps4RemotePkgClient::new(
                &host,
                moddeck_consoles::ps4::DEFAULT_PS4_RPI_PORT,
            )?;
            // `_server` is bound here so the ephemeral local package server
            // stays alive until the PS4 has finished downloading (it is
            // dropped when this arm's scope ends, after `wait_for_install_task`).
            let pkg_lc = pkg.to_ascii_lowercase();
            let (resp, _server) = if pkg_lc.starts_with("http://") || pkg_lc.starts_with("https://")
            {
                (
                    rpi.install_from_urls(std::slice::from_ref(&pkg))?,
                    None::<moddeck_consoles::ps4::LocalPkgServer>,
                )
            } else {
                let (resp, server) = rpi.install_local_pkg(std::path::Path::new(&pkg), None)?;
                (resp, Some(server))
            };
            outln!("{}", serde_json::to_string_pretty(&resp)?);
            // Poll the install task to completion before the process exits so
            // the ephemeral local package server (kept alive by `_server`)
            // remains up until the PS4 has finished downloading.
            let status = wait_for_install_task(&rpi, resp.task_id)?;
            outln!("install task finished: {status}");
        }
        "dump-fixtures" => {
            let dir = args
                .next()
                .unwrap_or_else(|| "tests/fixtures/db".to_string());
            reject_extra_args(&mut args, "usage: moddeck-cli dump-fixtures [dir]")?;
            std::fs::create_dir_all(&dir)?;
            // One shared client with a timeout so a stalled endpoint cannot
            // hang fixture generation indefinitely.
            let http = reqwest::blocking::Client::builder()
                .timeout(Duration::from_secs(30))
                .build()?;
            for (key, url) in urls::FETCHABLE {
                let path = format!("{dir}/{key}.json");
                if let Some(parent) = std::path::Path::new(&path).parent() {
                    std::fs::create_dir_all(parent)?;
                }
                let text = http
                    .get((*url).to_string())
                    .send()?
                    .error_for_status()?
                    .text()?;
                std::fs::write(&path, &text)?;
                outln!("wrote {path} ({} bytes)", text.len());
            }
        }
        "help" | "--help" | "-h" => {
            outln!("{}", usage());
        }
        "version" | "--version" | "-V" => {
            outln!(
                "moddeck-cli v{} ({})",
                env!("CARGO_PKG_VERSION"),
                moddeck_core::APP_NAME
            );
        }
        other => {
            // Usage errors exit 2 (no-args and unknown command alike); print
            // usage once without a duplicate error line for the no-args case.
            eprintln!("{}", usage());
            if !other.is_empty() {
                eprintln!("error: unknown command: {other}");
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

#[cfg(test)]
mod tests {
    use super::*;

    #[test]
    fn parse_port_accepts_valid_values() {
        assert_eq!(parse_port(None, 21).unwrap(), 21);
        assert_eq!(parse_port(Some("730".into()), 21).unwrap(), 730);
        assert_eq!(parse_port(Some(" 2121 ".into()), 21).unwrap(), 2121);
    }

    #[test]
    fn parse_port_rejects_invalid_values() {
        assert!(parse_port(Some("abc".into()), 21).is_err());
        assert!(parse_port(Some("70000".into()), 21).is_err());
        assert!(parse_port(Some("0".into()), 21).is_err());
        assert!(parse_port(Some("-1".into()), 21).is_err());
        assert!(parse_port(Some("21x".into()), 21).is_err());
    }

    #[test]
    fn validate_lan_prefix_accepts_three_octets() {
        assert!(validate_lan_prefix("192.168.1").is_ok());
        assert!(validate_lan_prefix("10.0.0").is_ok());
    }

    #[test]
    fn validate_lan_prefix_rejects_bad_input() {
        assert!(validate_lan_prefix("garbage").is_err());
        assert!(validate_lan_prefix("192.168.1.1").is_err());
        assert!(validate_lan_prefix("192.168").is_err());
        assert!(validate_lan_prefix("192.168.-1").is_err());
        assert!(validate_lan_prefix("192.168.300").is_err());
        assert!(validate_lan_prefix("").is_err());
    }

    #[test]
    fn atomic_write_replaces_destination() {
        // Use target/ (disk-backed, git-ignored) instead of the system temp
        // dir, which can be a small tmpfs filled by concurrent processes.
        let dir = std::env::current_dir()
            .unwrap()
            .join("target")
            .join(format!("moddeck-cli-test-{}", std::process::id()));
        std::fs::create_dir_all(&dir).unwrap();
        let dest = dir.join("atomic-write.txt");
        std::fs::write(&dest, b"old").unwrap();
        atomic_write(&dest, b"new").unwrap();
        assert_eq!(std::fs::read(&dest).unwrap(), b"new");
        // No temp leftovers in the directory.
        let leftovers: Vec<_> = std::fs::read_dir(&dir)
            .unwrap()
            .map(|e| e.unwrap().file_name())
            .filter(|n| n.to_string_lossy().ends_with(".tmp"))
            .collect();
        assert!(leftovers.is_empty(), "leftover temp files: {leftovers:?}");
        let _ = std::fs::remove_dir_all(&dir);
    }

    #[test]
    fn usage_lists_every_subcommand() {
        let usage = usage();
        for cmd in [
            "fetch",
            "fetchable",
            "dump-fixtures",
            "l10n-audit",
            "ps3-sfo",
            "ps3-ls",
            "ps3-webman",
            "xbox-ls",
            "xbox-resign",
            "scan",
            "ps4-install",
            "--help",
            "--version",
        ] {
            assert!(usage.contains(cmd), "usage text is missing '{cmd}'");
        }
    }
}
