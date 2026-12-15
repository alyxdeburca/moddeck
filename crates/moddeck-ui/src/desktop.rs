//! Cross-platform desktop integration (Linux XDG `.desktop`, macOS `.app` launcher,
//! Windows Start Menu shortcut), external URL/folder launching, and GitHub/Gitea
//! Releases auto-updater execution (PLAN.md §14 / Phase 8).

use std::fs;
use std::path::{Path, PathBuf};
use std::process::Command;

use anyhow::{Context, Result, bail};
use moddeck_core::runtime_rules::updater;

#[cfg(target_os = "linux")]
const MARK_SVG: &[u8] = include_bytes!("../../../assets/moddeck-mark.svg");
#[cfg(target_os = "linux")]
const MARK_PNG: &[u8] = include_bytes!("../../../assets/moddeck-mark.png");

/// Resolves the persistent executable path to record in desktop shortcuts / `.desktop` entries.
///
/// Inside a Linux AppImage, `std::env::current_exe()` returns the ephemeral FUSE mount
/// (`/tmp/.mount_ModDec.../usr/bin/moddeck`); the AppImage runtime exposes the real host
/// path in `$APPIMAGE`, which must be used so the launcher stays valid after exit.
pub fn resolve_install_exec_path() -> PathBuf {
    if let Some(appimage) = std::env::var_os("APPIMAGE").filter(|v| !v.is_empty()) {
        return PathBuf::from(appimage);
    }
    std::env::current_exe().unwrap_or_else(|_| PathBuf::from("moddeck"))
}

/// Installs platform desktop / launcher integration:
/// - **Linux**: XDG `.desktop` entry + hicolor SVG/PNG icons
/// - **macOS**: `~/Applications/ModDeck.app` bundle launching `exec_path`
/// - **Windows**: Start Menu shortcut (`%APPDATA%\Microsoft\Windows\Start Menu\Programs\ModDeck.lnk`)
pub fn install_desktop_integration(exec_path: &Path) -> Result<PathBuf> {
    #[cfg(target_os = "linux")]
    {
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
             Comment=Native console mod manager for PlayStation 3, PS4, and Xbox 360\n\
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

    #[cfg(target_os = "macos")]
    {
        use std::os::unix::fs::PermissionsExt;

        let home = std::env::var("HOME").context("HOME not set")?;
        let app_dir = PathBuf::from(&home).join("Applications/ModDeck.app");
        let macos_dir = app_dir.join("Contents/MacOS");
        fs::create_dir_all(&macos_dir)?;

        let plist = format!(
            "<?xml version=\"1.0\" encoding=\"UTF-8\"?>\n\
             <!DOCTYPE plist PUBLIC \"-//Apple//DTD PLIST 1.0//EN\" \"http://www.apple.com/DTDs/PropertyList-1.0.dtd\">\n\
             <plist version=\"1.0\"><dict>\n\
               <key>CFBundleName</key><string>ModDeck</string>\n\
               <key>CFBundleDisplayName</key><string>ModDeck</string>\n\
               <key>CFBundleIdentifier</key><string>dev.moddeck.app</string>\n\
               <key>CFBundleVersion</key><string>{}</string>\n\
               <key>CFBundleExecutable</key><string>moddeck-launcher</string>\n\
               <key>CFBundlePackageType</key><string>APPL</string>\n\
             </dict></plist>\n",
            env!("CARGO_PKG_VERSION")
        );
        fs::write(app_dir.join("Contents/Info.plist"), plist)?;

        let launcher = macos_dir.join("moddeck-launcher");
        let script = format!(
            "#!/bin/sh\nexec {} \"$@\"\n",
            updater::shell_quote(Some(&exec_path.to_string_lossy()))
        );
        fs::write(&launcher, script)?;
        let _ = fs::set_permissions(&launcher, fs::Permissions::from_mode(0o755));
        Ok(app_dir)
    }

    #[cfg(target_os = "windows")]
    {
        let appdata = std::env::var("APPDATA").context("APPDATA not set")?;
        let programs_dir = PathBuf::from(appdata).join(r"Microsoft\Windows\Start Menu\Programs");
        fs::create_dir_all(&programs_dir)?;
        let lnk_path = programs_dir.join("ModDeck.lnk");
        let esc = |p: &Path| p.to_string_lossy().replace('\'', "''");
        let ps_cmd = format!(
            "$s=(New-Object -COM WScript.Shell).CreateShortcut('{}');$s.TargetPath='{}';$s.Save()",
            esc(&lnk_path),
            esc(exec_path),
        );
        let status = Command::new("powershell")
            .args(["-NoProfile", "-NonInteractive", "-Command", &ps_cmd])
            .status()
            .context("invoking PowerShell to create Start Menu shortcut")?;
        if !status.success() {
            bail!("failed to create Start Menu shortcut (exit status {status})");
        }
        Ok(lnk_path)
    }

    #[cfg(not(any(target_os = "linux", target_os = "macos", target_os = "windows")))]
    {
        Ok(exec_path.to_path_buf())
    }
}

/// Opens a URL in the user's external browser (explicit policy from PLAN.md §7/R10).
pub fn open_external_url(url: &str) {
    if !(url.starts_with("https://") || url.starts_with("http://")) {
        return;
    }
    #[cfg(target_os = "macos")]
    {
        let _ = Command::new("open").arg(url).spawn();
    }
    #[cfg(target_os = "windows")]
    {
        let _ = Command::new("cmd").args(["/C", "start", "", url]).spawn();
    }
    #[cfg(all(unix, not(target_os = "macos")))]
    {
        let _ = Command::new("xdg-open").arg(url).spawn();
    }
}

/// Opens a local folder in the user's file manager.
pub fn open_local_folder(path: &Path) {
    #[cfg(target_os = "macos")]
    {
        let _ = Command::new("open").arg(path).spawn();
    }
    #[cfg(target_os = "windows")]
    {
        let _ = Command::new("explorer").arg(path).spawn();
    }
    #[cfg(all(unix, not(target_os = "macos")))]
    {
        let _ = Command::new("xdg-open").arg(path).spawn();
    }
}

/// Checks GitHub Releases for a newer ModDeck version, verifying host allowlist
/// and selecting the archive matching the current OS & CPU architecture.
pub fn check_for_moddeck_update(
    running_version: &str,
) -> Result<Option<updater::ModDeckReleaseInfo>> {
    let db = moddeck_core::database::DatabaseClient::new();
    let json = db.fetch_latest_moddeck_release_json()?;
    let Some(info) = updater::parse_latest_release_json_for_target(
        Some(&json),
        std::env::consts::OS,
        std::env::consts::ARCH,
    ) else {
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
/// available, safely stages it with zip-slip protection, and builds the platform
/// swap-and-relaunch script (`.sh` on Unix, `.cmd` on Windows).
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

    let asset_lc = asset_name.to_ascii_lowercase();
    if asset_lc.ends_with(".dmg") || asset_lc.ends_with(".exe") {
        // Single-file native installer (.dmg on macOS, setup .exe on Windows):
        // return the verified downloaded file so `launch_detached_update_script` opens/executes it.
        return Ok(archive_path);
    }

    let payload_dir = stage_root.join("payload");
    fs::create_dir_all(&payload_dir)?;
    if asset_lc.ends_with(".appimage") {
        // Running inside an AppImage exposes `$APPIMAGE`; replace it in-place when set,
        // otherwise place the executable into `install_dir`.
        let target_name = std::env::var("APPIMAGE")
            .ok()
            .and_then(|p| PathBuf::from(p).file_name().map(|n| n.to_os_string()))
            .unwrap_or_else(|| std::ffi::OsString::from(asset_name));
        let staged_img = payload_dir.join(target_name);
        fs::copy(&archive_path, &staged_img)?;
        #[cfg(unix)]
        {
            use std::os::unix::fs::PermissionsExt;
            let _ = fs::set_permissions(&staged_img, fs::Permissions::from_mode(0o755));
        }
    } else {
        moddeck_core::archives::extract_zip_safely(
            &archive_path,
            &payload_dir,
            moddeck_core::archives::ExtractLimits::default(),
        )?;
    }

    let effective_install_dir = std::env::var("APPIMAGE")
        .ok()
        .and_then(|p| PathBuf::from(p).parent().map(PathBuf::from))
        .unwrap_or_else(|| install_dir.to_path_buf());

    #[cfg(windows)]
    let script_path = {
        let script = updater::build_windows_swap_and_relaunch_script(
            std::process::id() as i32,
            &stage_root.to_string_lossy(),
            &payload_dir.to_string_lossy(),
            &effective_install_dir.to_string_lossy(),
        );
        let p = stage_root.join("apply-update.cmd");
        fs::write(&p, script)?;
        p
    };

    #[cfg(not(windows))]
    let script_path = {
        let script = updater::build_swap_and_relaunch_script(
            std::process::id() as i32,
            &stage_root.to_string_lossy(),
            &payload_dir.to_string_lossy(),
            &effective_install_dir.to_string_lossy(),
        );
        let p = stage_root.join("apply-update.sh");
        fs::write(&p, script)?;
        #[cfg(unix)]
        {
            use std::os::unix::fs::PermissionsExt;
            let _ = fs::set_permissions(&p, fs::Permissions::from_mode(0o755));
        }
        p
    };

    Ok(script_path)
}

/// Spawns the staged swap-and-relaunch script (or native `.dmg`/`.exe` installer)
/// detached from this process so ModDeck can exit immediately and update cleanly.
pub fn launch_detached_update_script(script_path: &Path) -> Result<()> {
    if !script_path.is_file() {
        bail!("staged update file not found: {}", script_path.display());
    }
    let ext = script_path
        .extension()
        .and_then(|s| s.to_str())
        .unwrap_or("")
        .to_ascii_lowercase();

    if ext == "dmg" {
        #[cfg(target_os = "macos")]
        {
            Command::new("open").arg(script_path).spawn()?;
            return Ok(());
        }
    }
    if ext == "exe" {
        #[cfg(windows)]
        {
            Command::new(script_path).spawn()?;
            return Ok(());
        }
    }

    #[cfg(windows)]
    let mut cmd = {
        let mut c = Command::new("cmd");
        c.args(["/C"]).arg(script_path);
        c
    };
    #[cfg(not(windows))]
    let mut cmd = {
        let mut c = Command::new("sh");
        c.arg(script_path);
        c
    };
    cmd.stdin(std::process::Stdio::null())
        .stdout(std::process::Stdio::null())
        .stderr(std::process::Stdio::null());
    cmd.spawn()
        .with_context(|| format!("spawning detached updater {}", script_path.display()))?;
    Ok(())
}
