//! Linux desktop integration (`FullShellIntegration` parity) and GitHub
//! Releases auto-updater execution (PLAN.md §14 / Phase 8).

use std::fs;
use std::path::{Path, PathBuf};
use std::process::Command;

use anyhow::{Context, Result, bail};
use moddeck_core::runtime_rules::updater;

const MARK_SVG: &[u8] = include_bytes!("../../../assets/moddeck-mark.svg");
const MARK_PNG: &[u8] = include_bytes!("../../../assets/moddeck-mark.png");

/// Installs XDG desktop entry (`~/.local/share/applications/moddeck.desktop`)
/// and hicolor icons (`scalable/apps/moddeck.svg`, `256x256/apps/moddeck.png`).
pub fn install_desktop_integration(exec_path: &Path) -> Result<PathBuf> {
    let home = std::env::var("HOME").context("HOME not set")?;
    let share = PathBuf::from(&home).join(".local/share");
    let apps_dir = share.join("applications");
    let svg_dir = share.join("icons/hicolor/scalable/apps");
    let png_dir = share.join("icons/hicolor/256x256/apps");

    fs::create_dir_all(&apps_dir)?;
    fs::create_dir_all(&svg_dir)?;
    fs::create_dir_all(&png_dir)?;

    fs::write(svg_dir.join("moddeck.svg"), MARK_SVG)?;
    fs::write(png_dir.join("moddeck.png"), MARK_PNG)?;

    let desktop_path = apps_dir.join("moddeck.desktop");
    let desktop_content = format!(
        "[Desktop Entry]\n\
         Type=Application\n\
         Name=ModDeck\n\
         GenericName=Console Mod Manager\n\
         Comment=Linux native console mod manager for PlayStation 3, PS4, and Xbox 360\n\
         Exec=\"{}\" %U\n\
         Icon=moddeck\n\
         Terminal=false\n\
         Categories=Game;Utility;\n\
         StartupWMClass=moddeck\n",
        exec_path.display()
    );
    fs::write(&desktop_path, desktop_content)?;

    // Best-effort refresh of XDG caches.
    let _ = Command::new("update-desktop-database")
        .arg(&apps_dir)
        .status();
    let _ = Command::new("gtk-update-icon-cache")
        .args(["-f", "-t"])
        .arg(share.join("icons/hicolor"))
        .status();

    Ok(desktop_path)
}

/// Opens a URL in the user's external browser (explicit policy from PLAN.md §7/R10).
pub fn open_external_url(url: &str) {
    if !(url.starts_with("https://") || url.starts_with("http://")) {
        return;
    }
    let _ = Command::new("xdg-open").arg(url).spawn();
}

/// Opens a local folder in the user's file manager.
pub fn open_local_folder(path: &Path) {
    let _ = Command::new("xdg-open").arg(path).spawn();
}

/// Checks GitHub Releases for a newer ModDeck version, verifying host allowlist
/// and release JSON with `moddeck_core::runtime_rules::updater`.
pub fn check_for_moddeck_update(
    running_version: &str,
) -> Result<Option<updater::ModDeckReleaseInfo>> {
    let db = moddeck_core::database::DatabaseClient::new();
    let json = db.fetch_latest_moddeck_release_json()?;
    let Some(info) = updater::parse_latest_release_json(Some(&json)) else {
        return Ok(None);
    };
    if let Some(url) = info.asset_download_url.as_deref()
        && !updater::is_allowed_download_uri(Some(url))
    {
        bail!("release asset host is not on the GitHub allowlist: {url}");
    }
    let rel = moddeck_core::runtime_rules::update_feed::compare(
        Some(running_version),
        Some(&info.version),
    );
    if rel == moddeck_core::runtime_rules::update_feed::VersionRelation::Newer {
        Ok(Some(info))
    } else {
        Ok(None)
    }
}

/// Downloads a verified release zip, checks SHA-256 against `SHA256SUMS.txt` when
/// available, safely stages it with zip-slip protection, and spawns the detached
/// swap-and-relaunch script (`ModDeckUpdater` parity).
pub fn download_verify_and_stage_update(
    info: &updater::ModDeckReleaseInfo,
    install_dir: &Path,
) -> Result<PathBuf> {
    let download_url = info
        .asset_download_url
        .as_deref()
        .ok_or_else(|| anyhow::anyhow!("release has no downloadable archive asset"))?;
    let asset_name = info.asset_name.as_deref().unwrap_or("moddeck-update.zip");
    if !updater::is_allowed_download_uri(Some(download_url)) {
        bail!("disallowed update download URL");
    }
    let client = reqwest::blocking::Client::builder()
        .timeout(std::time::Duration::from_secs(300))
        .user_agent("ModDeck-Updater")
        .build()?;

    let stage_root = std::env::temp_dir().join(format!("moddeck-update-{}", info.version));
    let _ = fs::remove_dir_all(&stage_root);
    fs::create_dir_all(&stage_root)?;

    let archive_path = stage_root.join(asset_name);
    let bytes = client
        .get(download_url)
        .send()?
        .error_for_status()?
        .bytes()?;
    fs::write(&archive_path, &bytes)?;

    if let Some(checksums_url) = info.checksums_asset_url.as_deref()
        && !checksums_url.is_empty()
        && updater::is_allowed_download_uri(Some(checksums_url))
        && let Ok(resp) = client.get(checksums_url).send()
        && let Ok(text) = resp.text()
        && let Some(expected) = updater::parse_sha256_sums(Some(&text), Some(asset_name))
    {
        let actual = updater::compute_sha256_hex(&archive_path.to_string_lossy())?;
        if !actual.eq_ignore_ascii_case(&expected) {
            bail!("SHA-256 mismatch: expected {expected}, got {actual}");
        }
    }

    let payload_dir = stage_root.join("payload");
    moddeck_core::archives::extract_zip_safely(
        &archive_path,
        &payload_dir,
        moddeck_core::archives::ExtractLimits::default(),
    )?;

    // Generate detached swap-and-relaunch script.
    let script = updater::build_swap_and_relaunch_script(
        std::process::id() as i32,
        &stage_root.to_string_lossy(),
        &payload_dir.to_string_lossy(),
        &install_dir.to_string_lossy(),
    );
    let script_path = stage_root.join("apply-update.sh");
    fs::write(&script_path, script)?;
    #[cfg(unix)]
    {
        use std::os::unix::fs::PermissionsExt;
        let _ = fs::set_permissions(&script_path, fs::Permissions::from_mode(0o755));
    }

    Ok(script_path)
}

/// Spawns the staged POSIX swap-and-relaunch script detached from this process
/// so ModDeck can exit immediately and be replaced cleanly.
pub fn launch_detached_update_script(script_path: &Path) -> Result<()> {
    if !script_path.is_file() {
        bail!("staged update script not found: {}", script_path.display());
    }
    let mut cmd = Command::new("sh");
    cmd.arg(script_path)
        .stdin(std::process::Stdio::null())
        .stdout(std::process::Stdio::null())
        .stderr(std::process::Stdio::null());
    cmd.spawn()
        .with_context(|| format!("spawning detached updater {}", script_path.display()))?;
    Ok(())
}
