//! Transfer pipeline state machine (PLAN.md §9.4 — parity with `TransferDialog`,
//! `Ps3TransferConsoleOperations`, and `TransferDialogRulesChecks`).
//!
//! Drives:
//! 1. Optional HTTP download (or existing local archive/file)
//! 2. Optional safe zip extraction (`moddeck_core::archives::extract_zip_safely`)
//! 3. Optional pre-install remote backup (`ConsoleFileService::download_file`)
//! 4. Upload of every resolved file to its console target path (`ConsoleFileService::upload_file`)
//! 5. Streaming [`TransferEvent`] notifications over a callback / channel with atomic cancellation.

use std::fs::{self, File};
use std::io::{Read, Write};
use std::path::{Path, PathBuf};
use std::sync::atomic::{AtomicBool, Ordering};
use std::sync::mpsc::Sender;
use std::time::Duration;

use anyhow::{Context, Result, bail};
use moddeck_core::archives::{ExtractLimits, extract_zip_safely};
use moddeck_core::console_service::{ConsoleFileService, TransferEvent, TransferStage};

/// Runtime placeholder values substituted into database `InstallPaths` templates
/// (`{REGION}`, `{USERID}`, `{USBDEV}`).
#[derive(Debug, Clone, Default, PartialEq, Eq)]
pub struct TransferPlaceholders {
    pub region: Option<String>,
    pub user_id: Option<String>,
    pub usb_dev: Option<String>,
}

/// Resolves `{REGION}`, `{USERID}`, and `{USBDEV}` tokens inside a console install path.
pub fn resolve_install_path(template: &str, p: &TransferPlaceholders) -> Result<String> {
    let mut out = template.to_string();
    if out.contains("{REGION}") {
        let reg = p
            .region
            .as_deref()
            .filter(|s| !s.trim().is_empty())
            .ok_or_else(|| {
                anyhow::anyhow!("install path requires a PS3 game region ({template})")
            })?;
        out = out.replace("{REGION}", reg.trim());
    }
    if out.contains("{USERID}") {
        let uid = p
            .user_id
            .as_deref()
            .filter(|s| !s.trim().is_empty())
            .unwrap_or("00000001");
        out = out.replace("{USERID}", uid.trim());
    }
    if out.contains("{USBDEV}") {
        let usb = p
            .usb_dev
            .as_deref()
            .filter(|s| !s.trim().is_empty())
            .unwrap_or("dev_usb000");
        out = out.replace("{USBDEV}", usb.trim());
    }
    Ok(out)
}

/// Lists installed PS3 game region directories under `/dev_hdd0/game/` via FTP.
pub fn detect_ps3_game_regions(service: &mut dyn ConsoleFileService) -> Vec<String> {
    service
        .list_dir("/dev_hdd0/game")
        .unwrap_or_default()
        .into_iter()
        .filter(|e| e.is_dir && e.name.len() == 9)
        .map(|e| e.name)
        .collect()
}

/// Lists PS3 local user ID directories under `/dev_hdd0/home/` via FTP (e.g. `00000001`).
pub fn detect_ps3_user_ids(service: &mut dyn ConsoleFileService) -> Vec<String> {
    service
        .list_dir("/dev_hdd0/home")
        .unwrap_or_default()
        .into_iter()
        .filter(|e| e.is_dir && e.name.chars().all(|c| c.is_ascii_digit()))
        .map(|e| e.name)
        .collect()
}

/// Reads a UTF-8 text file from a connected console (e.g., `/dev_hdd0/boot_plugins.txt`).
pub fn read_remote_text(service: &mut dyn ConsoleFileService, remote_path: &str) -> Result<String> {
    let tmp = std::env::temp_dir().join(format!(
        "moddeck-remote-read-{}-{}.txt",
        std::process::id(),
        std::time::SystemTime::now()
            .duration_since(std::time::UNIX_EPOCH)
            .unwrap_or_default()
            .as_nanos()
    ));
    let cancel = AtomicBool::new(false);
    service.download_file(remote_path, &tmp, &cancel, &mut |_| {})?;
    let text = fs::read_to_string(&tmp)?;
    let _ = fs::remove_file(&tmp);
    Ok(text)
}

/// Writes a UTF-8 text file to a connected console (e.g., `/dev_hdd0/boot_plugins.txt`).
pub fn write_remote_text(
    service: &mut dyn ConsoleFileService,
    remote_path: &str,
    content: &str,
) -> Result<()> {
    let tmp = std::env::temp_dir().join(format!(
        "moddeck-remote-write-{}-{}.txt",
        std::process::id(),
        std::time::SystemTime::now()
            .duration_since(std::time::UNIX_EPOCH)
            .unwrap_or_default()
            .as_nanos()
    ));
    fs::write(&tmp, content)?;
    let cancel = AtomicBool::new(false);
    let res = service.upload_file(&tmp, remote_path, &cancel, &mut |_| {});
    let _ = fs::remove_file(&tmp);
    res.map(|_| ())
}

/// Executes a [`TransferJob`] and streams every [`TransferEvent`] over `tx`
/// for real-time UI updates.
pub fn execute_transfer_streaming(
    job: &TransferJob,
    service: &mut dyn ConsoleFileService,
    cancel: &AtomicBool,
    tx: &Sender<TransferEvent>,
) -> Result<TransferOutcome> {
    execute_transfer(job, service, cancel, &mut |ev| {
        let _ = tx.send(ev);
    })
}

/// A single local-file -> remote-console-path transfer item.
#[derive(Debug, Clone, PartialEq, Eq)]
pub struct PlannedFileTransfer {
    pub local_path: PathBuf,
    pub remote_path: String,
    pub backup_local_path: Option<PathBuf>,
}

/// Complete transfer job specification.
#[derive(Debug, Clone)]
pub struct TransferJob {
    pub title: String,
    pub download_url: Option<String>,
    pub local_archive_path: Option<PathBuf>,
    pub extract_dir: Option<PathBuf>,
    pub remote_base_dir: Option<String>,
    pub explicit_files: Vec<PlannedFileTransfer>,
    pub backup_existing: bool,
    pub backup_root: Option<PathBuf>,
}

/// Outcome of running a [`TransferJob`].
#[derive(Debug, Clone, PartialEq, Eq)]
pub struct TransferOutcome {
    pub files_installed: Vec<String>,
    pub files_backed_up: Vec<PathBuf>,
    pub total_bytes_uploaded: u64,
}

/// Executes a [`TransferJob`] synchronously on a background thread while emitting
/// [`TransferEvent`] updates and respecting `cancel`.
pub fn execute_transfer(
    job: &TransferJob,
    service: &mut dyn ConsoleFileService,
    cancel: &AtomicBool,
    on_event: &mut dyn FnMut(TransferEvent),
) -> Result<TransferOutcome> {
    let mut emit = |stage: TransferStage,
                    message: String,
                    current_file: Option<String>,
                    files_done: usize,
                    files_total: usize,
                    bytes_done: u64,
                    bytes_total: Option<u64>| {
        on_event(TransferEvent {
            stage,
            message,
            current_file,
            files_done,
            files_total,
            bytes_done,
            bytes_total,
        });
    };

    if cancel.load(Ordering::Relaxed) {
        emit(
            TransferStage::Cancelled,
            "Transfer cancelled before starting.".into(),
            None,
            0,
            0,
            0,
            None,
        );
        bail!("transfer cancelled");
    }

    // 1. Optional download.
    let mut local_artifact = job.local_archive_path.clone();
    if let Some(url) = &job.download_url {
        let dest = local_artifact
            .clone()
            .ok_or_else(|| anyhow::anyhow!("download_url set without local_archive_path"))?;
        emit(
            TransferStage::Downloading,
            format!("Downloading {}...", job.title),
            Some(url.clone()),
            0,
            1,
            0,
            None,
        );
        download_url_to_file(url, &dest, cancel, &mut |done, total| {
            emit(
                TransferStage::Downloading,
                format!("Downloading {}...", job.title),
                Some(url.clone()),
                0,
                1,
                done,
                total,
            );
        })?;
        local_artifact = Some(dest);
    }

    // 2. Build the list of files to upload (either explicit or extracted from archive).
    let mut planned = job.explicit_files.clone();
    if planned.is_empty()
        && let Some(artifact) = &local_artifact
    {
        let remote_base = job
            .remote_base_dir
            .as_deref()
            .unwrap_or("/dev_hdd0/tmp")
            .trim_end_matches('/');
        let is_zip = artifact
            .extension()
            .and_then(|e| e.to_str())
            .map(|e| e.eq_ignore_ascii_case("zip"))
            .unwrap_or(false);
        if is_zip {
            let extract_dir = job
                .extract_dir
                .clone()
                .unwrap_or_else(|| artifact.with_extension("extracted"));
            emit(
                TransferStage::Extracting,
                format!("Extracting {}...", artifact.display()),
                Some(artifact.display().to_string()),
                0,
                1,
                0,
                None,
            );
            let report = extract_zip_safely(artifact, &extract_dir, ExtractLimits::default())?;
            let canon_extract = fs::canonicalize(&extract_dir)?;
            for extracted in report.files {
                let rel = extracted
                    .strip_prefix(&canon_extract)
                    .unwrap_or(&extracted)
                    .to_string_lossy()
                    .replace('\\', "/");
                let remote_path = format!("{remote_base}/{rel}");
                let backup_local_path = if job.backup_existing {
                    job.backup_root.as_ref().map(|root| root.join(&rel))
                } else {
                    None
                };
                planned.push(PlannedFileTransfer {
                    local_path: extracted,
                    remote_path,
                    backup_local_path,
                });
            }
        } else {
            let fname = artifact
                .file_name()
                .and_then(|n| n.to_str())
                .unwrap_or("file.bin");
            planned.push(PlannedFileTransfer {
                local_path: artifact.clone(),
                remote_path: format!("{remote_base}/{fname}"),
                backup_local_path: if job.backup_existing {
                    job.backup_root.as_ref().map(|root| root.join(fname))
                } else {
                    None
                },
            });
        }
    }

    let total_files = planned.len();
    let mut backed_up = Vec::new();
    let mut installed = Vec::new();
    let mut total_bytes_uploaded = 0u64;

    // 3. Backup existing remote files when requested.
    if job.backup_existing {
        for (idx, item) in planned.iter().enumerate() {
            if cancel.load(Ordering::Relaxed) {
                emit(
                    TransferStage::Cancelled,
                    "Transfer cancelled during backup.".into(),
                    Some(item.remote_path.clone()),
                    idx,
                    total_files,
                    0,
                    None,
                );
                bail!("transfer cancelled");
            }
            if let Some(backup_dest) = &item.backup_local_path
                && service.file_exists(&item.remote_path).unwrap_or(false)
            {
                emit(
                    TransferStage::BackingUp,
                    format!("Backing up {}...", item.remote_path),
                    Some(item.remote_path.clone()),
                    idx,
                    total_files,
                    0,
                    None,
                );
                let _ =
                    service.download_file(&item.remote_path, backup_dest, cancel, &mut |p| {
                        emit(
                            TransferStage::BackingUp,
                            format!("Backing up {}...", item.remote_path),
                            Some(item.remote_path.clone()),
                            idx,
                            total_files,
                            p.bytes_done,
                            p.bytes_total,
                        );
                    })?;
                backed_up.push(backup_dest.clone());
            }
        }
    }

    // 4. Upload every planned file.
    for (idx, item) in planned.iter().enumerate() {
        if cancel.load(Ordering::Relaxed) {
            emit(
                TransferStage::Cancelled,
                "Transfer cancelled during install.".into(),
                Some(item.remote_path.clone()),
                idx,
                total_files,
                0,
                None,
            );
            bail!("transfer cancelled");
        }
        emit(
            TransferStage::Installing,
            format!(
                "Installing {} ({}/{})...",
                item.remote_path,
                idx + 1,
                total_files
            ),
            Some(item.remote_path.clone()),
            idx,
            total_files,
            0,
            None,
        );
        let uploaded =
            service.upload_file(&item.local_path, &item.remote_path, cancel, &mut |p| {
                emit(
                    TransferStage::Installing,
                    format!("Installing {}...", item.remote_path),
                    Some(item.remote_path.clone()),
                    idx,
                    total_files,
                    p.bytes_done,
                    p.bytes_total,
                );
            })?;
        total_bytes_uploaded += uploaded;
        installed.push(item.remote_path.clone());
    }

    emit(
        TransferStage::Completed,
        format!("Installed {} file(s) successfully.", installed.len()),
        None,
        total_files,
        total_files,
        total_bytes_uploaded,
        Some(total_bytes_uploaded),
    );

    Ok(TransferOutcome {
        files_installed: installed,
        files_backed_up: backed_up,
        total_bytes_uploaded,
    })
}

/// Uninstalls a list of remote files from the console, emitting progress events.
pub fn execute_uninstall(
    remote_paths: &[String],
    service: &mut dyn ConsoleFileService,
    cancel: &AtomicBool,
    on_event: &mut dyn FnMut(TransferEvent),
) -> Result<usize> {
    let total = remote_paths.len();
    let mut removed = 0usize;
    for (idx, path) in remote_paths.iter().enumerate() {
        if cancel.load(Ordering::Relaxed) {
            on_event(TransferEvent {
                stage: TransferStage::Cancelled,
                message: "Uninstall cancelled.".into(),
                current_file: Some(path.clone()),
                files_done: removed,
                files_total: total,
                bytes_done: 0,
                bytes_total: None,
            });
            bail!("uninstall cancelled");
        }
        on_event(TransferEvent {
            stage: TransferStage::Uninstalling,
            message: format!("Removing {path}..."),
            current_file: Some(path.clone()),
            files_done: idx,
            files_total: total,
            bytes_done: 0,
            bytes_total: None,
        });
        service.delete_file(path)?;
        removed += 1;
    }
    on_event(TransferEvent {
        stage: TransferStage::Completed,
        message: format!("Removed {removed} file(s)."),
        current_file: None,
        files_done: removed,
        files_total: total,
        bytes_done: 0,
        bytes_total: None,
    });
    Ok(removed)
}

fn download_url_to_file(
    url: &str,
    dest: &Path,
    cancel: &AtomicBool,
    on_progress: &mut dyn FnMut(u64, Option<u64>),
) -> Result<u64> {
    if let Some(parent) = dest.parent() {
        fs::create_dir_all(parent)?;
    }
    let client = reqwest::blocking::Client::builder()
        .timeout(Duration::from_secs(300))
        .user_agent("ModDeck")
        .build()?;
    let mut resp = client
        .get(url)
        .send()
        .with_context(|| format!("downloading {url}"))?
        .error_for_status()
        .with_context(|| format!("HTTP error downloading {url}"))?;
    let total = resp.content_length();

    let mut out = File::create(dest)
        .with_context(|| format!("creating download destination {}", dest.display()))?;
    let mut buf = [0u8; 32 * 1024];
    let mut done = 0u64;
    loop {
        if cancel.load(Ordering::Relaxed) {
            drop(out);
            let _ = fs::remove_file(dest);
            bail!("download cancelled");
        }
        let n = resp.read(&mut buf)?;
        if n == 0 {
            break;
        }
        out.write_all(&buf[..n])?;
        done += n as u64;
        on_progress(done, total);
    }
    out.flush()?;
    Ok(done)
}
