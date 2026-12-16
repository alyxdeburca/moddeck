//! Main GPUI application shell (`ModDeckShell` — PLAN.md §10.1–§10.2 / Phases 3–8 + Milestones 2–4).
//!
//! Geometry matches the redesigned ModDeck WinForms layout 1:1:
//! - 3px Signal Vermilion top rail
//! - 44px `#141518` brand bar (SVG mark, `Home | Tools` switcher, single-line profile pill, Support)
//! - 38px `#111215` command deck (`Home` actions or `Tools` PS3/Xbox launcher strip)
//! - 216px `#141518` sidebar (`GENERAL` + `LIBRARY`, 34px rows, 3px vermilion active rail)
//! - 1px `#26292e` vertical splitter + `PageHost`
//! - 30px `#141518` status bar with semantic connection indicator dot + active game indicator
//! - Full-window modal overlay host (`dialogs::render_active_dialog`)
//! - Global keyboard shortcuts (`Escape` closes modal, `F5` refreshes active page, `Ctrl+F` focuses search)

use std::path::{Path, PathBuf};
use std::sync::atomic::Ordering;
use std::sync::mpsc;
use std::time::{Duration, SystemTime, UNIX_EPOCH};

use gpui_kit::base::{h_flex, v_flex};
use gpui_kit::component::input::{InputEvent, InputState};
use gpui_kit::{
    Context, Entity, Focusable, FontWeight, KeyDownEvent, Render, Window, div, prelude::*, px, svg,
};
use moddeck_consoles::discovery::{ScanTarget, detect_lan_prefix, scan_lan_subnet};
use moddeck_consoles::ps3::WebManClient;
use moddeck_consoles::ps4::Ps4RemotePkgClient;
use moddeck_consoles::transfers::{
    PlannedFileTransfer, TransferJob, TransferPlaceholders, detect_ps3_game_regions,
    detect_ps3_user_ids, execute_transfer_streaming, resolve_install_path,
};
use moddeck_consoles::xbox360::XNotifyType;
use moddeck_core::console_service::{
    BuzzerMode, ConsoleFileService, ConsolePowerAction, LedColor, LedMode, RemoteEntry,
    TransferEvent, TransferStage,
};
use moddeck_core::enums::Platform;
use moddeck_core::models::DownloadFiles;
use moddeck_core::runtime_rules::updater::ModDeckReleaseInfo;
use moddeck_core::settings::{DownloadedItem, InstalledModInfo};
use moddeck_core::urls;
use moddeck_core::window_policy::{page_keys, visible_library_pages};

use crate::assets::ModDeckAssets;
use crate::desktop::{
    check_for_moddeck_update, download_verify_and_stage_update, open_external_url,
};
use crate::dialogs;
use crate::forms::FormInputs;
use crate::pages::{dashboard, library, lists, pill_button, settings_about, vermilion_button};
use crate::state::{
    ActiveDialog, AppState, CONSOLE_BUSY, CommandTab, ConnectionStatus, LiveConsoleSession,
    PageFetchResult, fetch_dashboard_bundle, fetch_page_catalogue, localized_page_title,
    page_display_title, tr,
};
use crate::theme::{self, FONT_MONO, FONT_SANS, layout, type_scale};

const GENERAL_NAV: [&str; 5] = [
    page_keys::DASHBOARD,
    page_keys::DOWNLOADS,
    page_keys::INSTALLED_FILES,
    page_keys::FILE_MANAGER,
    page_keys::SETTINGS,
];

/// Root GPUI view for the ModDeck desktop application.
pub struct ModDeckShell {
    pub state: AppState,
    pub search_input: Entity<InputState>,
    pub forms: FormInputs,
}

/// Result of a background File Manager refresh (see `refresh_remote_dir_async`).
enum RemoteDirRefresh {
    Busy,
    NotConnected,
    Done(anyhow::Result<Vec<RemoteEntry>>),
}

impl ModDeckShell {
    pub fn new(
        mut state: AppState,
        initial_page: Option<String>,
        initial_form: Option<String>,
        window: &mut Window,
        cx: &mut Context<Self>,
    ) -> Self {
        if let Some(p) = initial_page
            && page_keys::ALL.contains(&p.as_str())
        {
            state.active_page = p;
        }
        if let Some(form_name) = initial_form {
            if let Some(dlg) = dialogs::dialog_from_form_name(&form_name) {
                state.active_dialog = Some(dlg);
            }
        } else if !state.smoke_mode && state.settings.first_time_use {
            state.active_dialog = Some(ActiveDialog::SetupWizard {
                step: 0,
                scanning: false,
                discovered: vec![],
                scan_status: "Scan your LAN or add a profile manually.".into(),
            });
        }

        let search_input = cx.new(|cx| {
            InputState::new(window, cx)
                .placeholder("Filter by name, category, author, or region...")
        });
        let forms = FormInputs::new(window, cx);
        forms.set_fm_path(&state.remote_cwd, window, cx);
        if let Some(ref dlg) = state.active_dialog {
            forms.seed_for_dialog(dlg, window, cx);
        }

        cx.subscribe_in(
            &search_input,
            window,
            |this, input, event: &InputEvent, _w, cx| {
                if matches!(event, InputEvent::Change) {
                    this.state.search_query = input.read(cx).value().to_string();
                    this.state.selected_row_idx = None;
                    cx.notify();
                }
            },
        )
        .detach();

        let shell = Self {
            state,
            search_input,
            forms,
        };

        if !shell.state.smoke_mode {
            shell.trigger_dashboard_fetch(cx);
            shell.trigger_background_update_check(cx);
            shell.start_current_game_poller(cx);
        }

        shell
    }

    /// Opens a modal dialog and seeds [`FormInputs`] with its initial values.
    pub fn open_dialog(&mut self, dlg: ActiveDialog, window: &mut Window, cx: &mut Context<Self>) {
        self.forms.seed_for_dialog(&dlg, window, cx);
        self.state.active_dialog = Some(dlg);
        cx.notify();
    }

    pub fn navigate_to_page(&mut self, key: &str, window: &mut Window, cx: &mut Context<Self>) {
        self.state.active_page = key.to_string();
        self.state.selected_row_idx = None;
        self.state.search_query.clear();
        self.search_input.update(cx, |inp, cx| {
            inp.set_value("", window, cx);
        });
        if key == page_keys::FILE_MANAGER {
            self.forms.set_fm_path(&self.state.remote_cwd, window, cx);
        } else if key == page_keys::SETTINGS && self.state.settings_tab == 2 {
            self.forms.seed_for_settings(
                &self.state.settings,
                &self.state.screenshot_upload_endpoint,
                window,
                cx,
            );
        }
        self.state.sync_discord_presence();
        if !self.state.smoke_mode {
            if key == page_keys::DASHBOARD {
                if self.state.cache.favorite_games.is_empty() {
                    self.trigger_dashboard_fetch(cx);
                }
            } else if key == page_keys::FILE_MANAGER {
                if self.state.connection.is_connected() {
                    self.refresh_remote_dir_async(cx);
                }
            } else if key != page_keys::DOWNLOADS
                && key != page_keys::INSTALLED_FILES
                && key != page_keys::SETTINGS
                && key != page_keys::ABOUT
                && key != page_keys::CUSTOM_MODS
            {
                self.trigger_active_page_fetch(cx);
            }
        }
        cx.notify();
    }

    pub fn trigger_lan_scan(&mut self, cx: &mut Context<Self>) {
        let prefix = detect_lan_prefix();
        let status = format!("Scanning {prefix}.1–254 for PS3, PS4 & Xbox 360...");
        match self.state.active_dialog.as_mut() {
            Some(ActiveDialog::Connections {
                scanning,
                scan_status,
                ..
            })
            | Some(ActiveDialog::SetupWizard {
                scanning,
                scan_status,
                ..
            }) => {
                *scanning = true;
                *scan_status = status.clone();
            }
            _ => {}
        }
        self.state.status_banner = status;
        cx.notify();

        cx.spawn(async move |this, cx| {
            let prefix_bg = prefix.clone();
            let found = cx
                .background_spawn(async move { scan_lan_subnet(&prefix_bg, ScanTarget::All) })
                .await;
            let _ = this.update(cx, |shell, cx| {
                let summary = if found.is_empty() {
                    format!("No consoles found on {prefix}.0/24.")
                } else {
                    format!("Found {} console(s) on {prefix}.0/24.", found.len())
                };
                match shell.state.active_dialog.as_mut() {
                    Some(ActiveDialog::Connections {
                        scanning,
                        discovered,
                        scan_status,
                    })
                    | Some(ActiveDialog::SetupWizard {
                        scanning,
                        discovered,
                        scan_status,
                        ..
                    }) => {
                        *scanning = false;
                        *discovered = found;
                        *scan_status = summary.clone();
                    }
                    _ => {}
                }
                shell.state.status_banner = summary;
                cx.notify();
            });
        })
        .detach();
    }

    /// Refreshes the File Manager listing off the UI thread (U1): the session lock is
    /// taken with `try_lock` on the background executor, so a long transfer or a
    /// stalled probe can never freeze input. A busy lock is surfaced through
    /// `remote_status` instead of blocking.
    pub fn refresh_remote_dir_async(&mut self, cx: &mut Context<Self>) {
        let session_arc = self.state.session.clone();
        let cwd = self.state.remote_cwd.clone();
        self.state.remote_status = "Refreshing remote directory…".into();
        cx.notify();
        cx.spawn(async move |this, cx| {
            let cwd_bg = cwd.clone();
            let outcome: RemoteDirRefresh = cx
                .background_spawn(async move {
                    let Ok(mut guard) = session_arc.try_lock() else {
                        return RemoteDirRefresh::Busy;
                    };
                    match guard.as_mut() {
                        Some(LiveConsoleSession::Ps3 { ftp, .. })
                        | Some(LiveConsoleSession::Ps4 { ftp }) => {
                            RemoteDirRefresh::Done(ftp.list_dir(&cwd_bg))
                        }
                        Some(LiveConsoleSession::Xbox360 { xbdm }) => {
                            RemoteDirRefresh::Done(xbdm.list_dir(&cwd_bg))
                        }
                        None => RemoteDirRefresh::NotConnected,
                    }
                })
                .await;
            let _ = this.update(cx, |shell, cx| {
                match outcome {
                    RemoteDirRefresh::Busy => {
                        shell.state.remote_status = CONSOLE_BUSY.into();
                    }
                    RemoteDirRefresh::NotConnected => {
                        shell.state.remote_status = "Not connected to a console.".into();
                    }
                    RemoteDirRefresh::Done(res) => {
                        // A superseded refresh (the user navigated to another directory
                        // while this one ran) must not overwrite the newer listing.
                        if shell.state.remote_cwd == cwd {
                            match res {
                                Ok(mut entries) => {
                                    entries.sort_by(|a, b| {
                                        b.is_dir.cmp(&a.is_dir).then(a.name.cmp(&b.name))
                                    });
                                    shell.state.remote_status = format!(
                                        "{} item(s) in {}",
                                        entries.len(),
                                        shell.state.remote_cwd
                                    );
                                    shell.state.remote_entries = entries;
                                }
                                Err(err) => {
                                    shell.state.remote_status = format!("Listing failed: {err}");
                                }
                            }
                        }
                    }
                }
                cx.notify();
            });
        })
        .detach();
    }

    /// Disconnects without blocking the UI thread (U1): the session is taken instantly
    /// (no network I/O while held), the state resets apply synchronously, and
    /// `quit`/`bye` runs on the background executor afterwards.
    pub fn disconnect_console_async(&mut self, cx: &mut Context<Self>) {
        // Instant take under the lock: the guard is dropped before any network I/O.
        let taken = self.state.session.lock().unwrap().take();
        self.state.connection = ConnectionStatus::Disconnected;
        self.state.remote_entries.clear();
        self.state.remote_status = "Disconnected".into();
        self.state.status_banner = "Disconnected from console".into();
        cx.notify();
        let Some(session) = taken else {
            return;
        };
        cx.spawn(async move |_this, cx| {
            cx.background_spawn(async move {
                match session {
                    LiveConsoleSession::Ps3 { mut ftp, .. }
                    | LiveConsoleSession::Ps4 { mut ftp } => ftp.quit(),
                    LiveConsoleSession::Xbox360 { mut xbdm } => xbdm.bye(),
                }
            })
            .await;
        })
        .detach();
    }

    /// Background 15s poller querying the active console for its running game/title
    /// when connected, keeping the status bar and Discord Rich Presence fresh.
    fn start_current_game_poller(&self, cx: &mut Context<Self>) {
        let session_arc = self.state.session.clone();
        cx.spawn(async move |this, cx| {
            loop {
                cx.background_executor()
                    .timer(Duration::from_secs(15))
                    .await;
                let sess = session_arc.clone();
                let probed: Option<Option<String>> = cx
                    .background_spawn(async move {
                        let Ok(mut guard) = sess.try_lock() else {
                            return None;
                        };
                        match guard.as_mut() {
                            Some(LiveConsoleSession::Ps3 { webman, .. }) => {
                                let info = webman.fetch_console_info().ok()?;
                                let temps = match (info.temps.cpu_c, info.temps.gpu_c) {
                                    (Some(c), Some(r)) => format!(" · {c}°C/{r}°C"),
                                    _ => String::new(),
                                };
                                let label = if let Some(game) = info.current_game.as_deref()
                                    && !game.trim().is_empty()
                                {
                                    Some(format!("{game}{temps}"))
                                } else if !info.firmware.trim().is_empty() {
                                    Some(format!("PS3 {}{temps}", info.firmware))
                                } else {
                                    None
                                };
                                Some(label)
                            }
                            Some(LiveConsoleSession::Xbox360 { xbdm }) => {
                                let (code, msg) = xbdm
                                    .send_command(
                                        "consolefeatures ver=2 type=16 params=\"A\\0\\A\\0\\\"",
                                    )
                                    .ok()?;
                                let tid = msg.trim().to_ascii_uppercase();
                                if code != 200 || tid.is_empty() || tid == "0" || tid == "00000000"
                                {
                                    Some(None)
                                } else {
                                    Some(Some(format!("Xbox 360 Title {tid}")))
                                }
                            }
                            _ => Some(None),
                        }
                    })
                    .await;

                if let Some(new_label) = probed {
                    let keep_going = this.update(cx, |shell, cx| {
                        if shell.state.current_game_label != new_label {
                            shell.state.current_game_label = new_label;
                            shell.state.sync_discord_presence();
                            cx.notify();
                        }
                    });
                    if keep_going.is_err() {
                        break;
                    }
                }
            }
        })
        .detach();
    }

    pub fn trigger_dashboard_fetch(&self, cx: &mut Context<Self>) {
        let img_cache = self.state.image_cache.clone();
        cx.spawn(async move |this, cx| {
            let bundle = cx
                .background_spawn(async move {
                    let bundle = fetch_dashboard_bundle();
                    // Prefetch cover art for the favorite games card only:
                    // the favorite mods card never renders images, so
                    // downloading them wasted bandwidth and cache entries.
                    for g in bundle.favorite_games.iter().take(6) {
                        if let Some(url) = g.image_url.as_deref() {
                            let _ = img_cache.fetch_or_get(url);
                        }
                    }
                    bundle
                })
                .await;
            let _ = this.update(cx, |shell, cx| {
                for cat in &bundle.categories {
                    shell
                        .state
                        .cache
                        .category_titles
                        .insert(cat.id.clone(), cat.title.clone());
                }
                shell.state.cache.categories = bundle.categories;
                shell.state.cache.favorite_games = bundle.favorite_games;
                shell.state.cache.favorite_mods = bundle.favorite_mods;
                if bundle.stats.is_some() {
                    shell.state.cache.stats = bundle.stats;
                }
                if !bundle.releases.is_empty() {
                    shell.state.cache.releases = bundle.releases;
                }
                cx.notify();
            });
        })
        .detach();
    }

    pub fn trigger_active_page_fetch(&mut self, cx: &mut Context<Self>) {
        let key = self.state.active_page.clone();
        let platform = self.state.active_platform;
        let pkg_kind = self.state.active_pkg_kind;
        self.state.loading_message = Some(format!("Loading {}...", page_display_title(&key)));
        cx.notify();

        cx.spawn(async move |this, cx| {
            let result = cx
                .background_spawn(async move { fetch_page_catalogue(&key, platform, pkg_kind) })
                .await;
            let _ = this.update(cx, |shell, cx| {
                shell.state.loading_message = None;
                match result {
                    PageFetchResult::Categories(c) => {
                        for cat in &c {
                            shell
                                .state
                                .cache
                                .category_titles
                                .insert(cat.id.clone(), cat.title.clone());
                        }
                        shell.state.cache.categories = c;
                    }
                    PageFetchResult::Ps3GameMods(v) => shell.state.cache.ps3_game_mods = v,
                    PageFetchResult::Ps3Homebrew(v) => shell.state.cache.ps3_homebrew = v,
                    PageFetchResult::Ps3Resources(v) => shell.state.cache.ps3_resources = v,
                    PageFetchResult::Ps3Packages(k, v) => {
                        shell.state.cache.ps3_packages.insert(k, v);
                    }
                    PageFetchResult::Ps3Cheats(v) => shell.state.cache.ps3_cheats = v,
                    PageFetchResult::Ps4Homebrew(v) => shell.state.cache.ps4_homebrew = v,
                    PageFetchResult::XboxGameMods(v) => shell.state.cache.x360_game_mods = v,
                    PageFetchResult::XboxHomebrew(v) => shell.state.cache.x360_homebrew = v,
                    PageFetchResult::XboxTrainers(v) => shell.state.cache.x360_trainers = v,
                    PageFetchResult::GameSaves(v) => shell.state.cache.game_saves = v,
                    PageFetchResult::NoOp => {}
                    PageFetchResult::Error(err) => {
                        shell.state.status_banner = format!("Database fetch failed: {err}");
                    }
                }
                cx.notify();
            });
        })
        .detach();
    }

    pub fn trigger_background_update_check(&self, cx: &mut Context<Self>) {
        let running = env!("CARGO_PKG_VERSION").to_string();
        cx.spawn(async move |this, cx| {
            let res = cx
                .background_spawn(async move { check_for_moddeck_update(&running) })
                .await;
            if let Ok(Some(rel)) = res {
                let _ = this.update(cx, |shell, cx| {
                    shell.state.available_update = Some(rel);
                    cx.notify();
                });
            }
        })
        .detach();
    }

    pub fn open_update_dialog(&mut self, cx: &mut Context<Self>) {
        self.state.active_dialog = Some(ActiveDialog::Update {
            checking: true,
            release: self.state.available_update.clone(),
            staged_script: None,
            status: "Checking GitHub Releases for updates...".into(),
        });
        cx.notify();

        let running = env!("CARGO_PKG_VERSION").to_string();
        cx.spawn(async move |this, cx| {
            let res = cx
                .background_spawn(async move { check_for_moddeck_update(&running) })
                .await;
            let _ = this.update(cx, |shell, cx| {
                match res {
                    Ok(Some(rel)) => {
                        shell.state.available_update = Some(rel.clone());
                        shell.state.active_dialog = Some(ActiveDialog::Update {
                            checking: false,
                            release: Some(rel.clone()),
                            staged_script: None,
                            status: format!("Update available: {}", rel.tag_name),
                        });
                    }
                    Ok(None) => {
                        // Clear any stale update pill from an earlier check.
                        shell.state.available_update = None;
                        shell.state.active_dialog = Some(ActiveDialog::Update {
                            checking: false,
                            release: None,
                            staged_script: None,
                            status: format!(
                                "You are up to date (ModDeck v{}).",
                                env!("CARGO_PKG_VERSION")
                            ),
                        });
                    }
                    Err(err) => {
                        // A failed recheck must not leave a stale pill visible.
                        shell.state.available_update = None;
                        shell.state.active_dialog = Some(ActiveDialog::Update {
                            checking: false,
                            release: None,
                            staged_script: None,
                            status: format!("Update check failed: {err:#}"),
                        });
                    }
                }
                cx.notify();
            });
        })
        .detach();
    }

    pub fn stage_available_update(&mut self, rel: ModDeckReleaseInfo, cx: &mut Context<Self>) {
        self.state.active_dialog = Some(ActiveDialog::Update {
            checking: true,
            release: Some(rel.clone()),
            staged_script: None,
            status: format!(
                "Downloading & verifying {}...",
                rel.asset_name.as_deref().unwrap_or(&rel.tag_name)
            ),
        });
        cx.notify();

        let install_dir = std::env::current_exe()
            .ok()
            .and_then(|p| p.parent().map(PathBuf::from))
            .unwrap_or_else(|| PathBuf::from("."));

        cx.spawn(async move |this, cx| {
            let res = cx
                .background_spawn(
                    async move { download_verify_and_stage_update(&rel, &install_dir) },
                )
                .await;
            let _ = this.update(cx, |shell, cx| {
                match res {
                    Ok(script) => {
                        shell.state.active_dialog = Some(ActiveDialog::Update {
                            checking: false,
                            release: shell.state.available_update.clone(),
                            status: format!(
                                "Update verified & staged cleanly ({}). Click Apply & Relaunch Now.",
                                script.display()
                            ),
                            staged_script: Some(script),
                        });
                    }
                    Err(err) => {
                        shell.state.active_dialog = Some(ActiveDialog::Update {
                            checking: false,
                            release: shell.state.available_update.clone(),
                            staged_script: None,
                            status: format!("Update staging failed: {err:#}"),
                        });
                    }
                }
                cx.notify();
            });
        })
        .detach();
    }

    pub fn start_download_to_pc(&mut self, name: String, url: String, cx: &mut Context<Self>) {
        let dest_dir = PathBuf::from(&self.state.settings.path_downloads);
        let safe_name = moddeck_core::safe_path::clean_segment(Some(&name));
        let dest = dest_dir.join(if safe_name.is_empty() {
            "download.bin".to_string()
        } else {
            safe_name
        });
        let platform = self.state.active_platform;

        self.state.status_banner = format!("Downloading {name}...");
        cx.notify();

        cx.spawn(async move |this, cx| {
            let dest_bg = dest.clone();
            let url_bg = url.clone();
            let res = cx
                .background_spawn(async move {
                    if let Some(parent) = dest_bg.parent() {
                        std::fs::create_dir_all(parent)?;
                    }
                    let bytes = reqwest::blocking::get(&url_bg)?
                        .error_for_status()?
                        .bytes()?;
                    std::fs::write(&dest_bg, &bytes)?;
                    Ok::<usize, anyhow::Error>(bytes.len())
                })
                .await;

            let _ = this.update(cx, |shell, cx| match res {
                Ok(n) => {
                    shell.state.settings.downloaded_mods.push(DownloadedItem {
                        platform,
                        file_path: Some(dest.display().to_string()),
                        url: Some(url),
                        download_file: DownloadFiles {
                            name: name.clone(),
                            ..Default::default()
                        },
                        ..Default::default()
                    });
                    shell.state.persist_settings();
                    shell.state.status_banner =
                        format!("Downloaded {name} ({n} bytes) → {}", dest.display());
                    if let Some(ActiveDialog::Detail { status_note, .. }) =
                        shell.state.active_dialog.as_mut()
                    {
                        *status_note = Some(format!("Saved to {}", dest.display()));
                    }
                    cx.notify();
                }
                Err(e) => {
                    shell.state.status_banner = format!("Download failed: {e:#}");
                    if let Some(ActiveDialog::Detail { status_note, .. }) =
                        shell.state.active_dialog.as_mut()
                    {
                        *status_note = Some(format!("Download failed: {e:#}"));
                    }
                    cx.notify();
                }
            });
        })
        .detach();
    }

    /// Streams live console transfer progress over an `mpsc::channel`, resolving
    /// `{REGION}`/`{USERID}`/`{USBDEV}` placeholders, supporting PS4 Remote Package
    /// Installer (`:12800`) directly, and recording installed mods on completion.
    pub fn start_console_transfer(
        &mut self,
        title: String,
        filename: String,
        url_or_path: String,
        install_paths: Vec<String>,
        cx: &mut Context<Self>,
    ) {
        let active_profile = self.state.active_profile().cloned();
        let is_ps4_rpi = active_profile.as_ref().is_some_and(|p| {
            p.platform == Platform::Ps4
                && (p.goldhen
                    || filename.to_ascii_lowercase().ends_with(".pkg")
                    || url_or_path.to_ascii_lowercase().ends_with(".pkg"))
        });

        if !self.state.connection.is_connected() && !is_ps4_rpi {
            if let Some(ActiveDialog::Detail { status_note, .. }) =
                self.state.active_dialog.as_mut()
            {
                *status_note = Some("Connect to a console first (click Connect Console).".into());
            } else {
                self.state.status_banner = "Connect to a console first.".into();
            }
            cx.notify();
            return;
        }

        self.state.transfer_cancel.store(false, Ordering::Relaxed);
        let cancel = self.state.transfer_cancel.clone();
        let session_arc = self.state.session.clone();
        let temp_dir = PathBuf::from(&self.state.settings.path_temp);
        let backup_root = PathBuf::from(&self.state.settings.path_app_data).join("Backup Files");
        let backup_existing = self.state.settings.always_backup_game_files;
        let remote_base = self.state.remote_cwd.clone();
        let active_platform = self.state.active_platform;
        let saved_region = self
            .state
            .settings
            .game_regions_ps3
            .first()
            .and_then(|r| r.region.clone());

        self.state.active_dialog = Some(ActiveDialog::Transfer {
            title: title.clone(),
            stage: TransferStage::Downloading,
            message: format!("Starting transfer for {title}..."),
            files_done: 0,
            files_total: install_paths.len().max(1),
            bytes_done: 0,
            bytes_total: None,
            log_lines: vec![
                format!("Source: {url_or_path}"),
                format!(
                    "Target: {}",
                    if is_ps4_rpi {
                        "PS4 Remote Package Installer (:12800)".to_string()
                    } else {
                        remote_base.clone()
                    }
                ),
            ],
        });
        cx.notify();

        let (ev_tx, ev_rx) = mpsc::channel::<TransferEvent>();
        let (done_tx, done_rx) =
            mpsc::channel::<anyhow::Result<moddeck_consoles::transfers::TransferOutcome>>();

        let title_bg = title.clone();
        let filename_bg = filename.clone();
        let url_bg = url_or_path.clone();
        let ps4_host = active_profile
            .as_ref()
            .and_then(|p| p.address.clone())
            .unwrap_or_default();

        std::thread::spawn(move || {
            let outcome = if is_ps4_rpi && !ps4_host.trim().is_empty() {
                (|| -> anyhow::Result<moddeck_consoles::transfers::TransferOutcome> {
                    let _ = ev_tx.send(TransferEvent {
                        stage: TransferStage::Installing,
                        message: format!(
                            "Connecting to PS4 Remote Package Installer on {ps4_host}:12800..."
                        ),
                        current_file: None,
                        files_done: 0,
                        files_total: 1,
                        bytes_done: 0,
                        bytes_total: None,
                    });
                    let rpi = Ps4RemotePkgClient::new(&ps4_host, 12800)?;
                    let local_p = Path::new(&url_bg);
                    let (resp, _local_server) = if local_p.is_file() {
                        let _ = ev_tx.send(TransferEvent {
                            stage: TransferStage::Installing,
                            message: format!(
                                "Streaming local PKG {} via ephemeral HTTP range server...",
                                local_p.display()
                            ),
                            current_file: Some(filename_bg.clone()),
                            files_done: 0,
                            files_total: 1,
                            bytes_done: 0,
                            bytes_total: std::fs::metadata(local_p).ok().map(|m| m.len()),
                        });
                        let (r, s) = rpi.install_local_pkg(local_p, None)?;
                        (r, Some(s))
                    } else {
                        (rpi.install_from_urls(std::slice::from_ref(&url_bg))?, None)
                    };

                    let mut total_bytes = 0u64;
                    let task_id = resp.task_id;
                    if task_id >= 0 {
                        for _ in 0..480 {
                            if cancel.load(Ordering::Relaxed) {
                                anyhow::bail!("Transfer cancelled by user");
                            }
                            if let Ok(prog) = rpi.get_task_progress(task_id) {
                                total_bytes = prog.transferred_total;
                                let _ = ev_tx.send(TransferEvent {
                                    stage: TransferStage::Installing,
                                    message: format!(
                                        "PS4 RPI task #{task_id}: {} / {} bytes",
                                        prog.transferred_total, prog.length_total
                                    ),
                                    current_file: Some(filename_bg.clone()),
                                    files_done: 0,
                                    files_total: 1,
                                    bytes_done: prog.transferred_total,
                                    bytes_total: (prog.length_total > 0)
                                        .then_some(prog.length_total),
                                });
                                if prog.error != 0 {
                                    anyhow::bail!("PS4 RPI returned error code {}", prog.error);
                                }
                                if prog.length_total > 0
                                    && prog.transferred_total >= prog.length_total
                                {
                                    break;
                                }
                            }
                            std::thread::sleep(Duration::from_millis(250));
                        }
                    }

                    Ok(moddeck_consoles::transfers::TransferOutcome {
                        files_installed: vec![format!(
                            "ps4-rpi:{}",
                            resp.title.unwrap_or(filename_bg)
                        )],
                        files_backed_up: vec![],
                        total_bytes_uploaded: total_bytes,
                    })
                })()
            } else {
                // Blocking by design (U1 exception): the transfer worker holds the
                // session lock for the whole transfer (up to 300 s) and runs on the
                // background executor, so this never blocks the UI thread.
                let mut guard = session_arc.lock().unwrap();
                match guard.as_mut() {
                    None => Err(anyhow::anyhow!("Console disconnected")),
                    Some(session) => {
                        // Resolve {REGION} / {USERID} / {USBDEV} placeholders on live console.
                        let mut placeholders = TransferPlaceholders {
                            region: saved_region,
                            user_id: None,
                            usb_dev: Some("/dev_usb000".into()),
                        };
                        let needs_region = install_paths.iter().any(|p| p.contains("{REGION}"));
                        let needs_user = install_paths.iter().any(|p| p.contains("{USERID}"));
                        if needs_region || needs_user {
                            let svc: &mut dyn moddeck_core::console_service::ConsoleFileService =
                                match session {
                                    LiveConsoleSession::Ps3 { ftp, .. }
                                    | LiveConsoleSession::Ps4 { ftp } => ftp,
                                    LiveConsoleSession::Xbox360 { xbdm } => xbdm,
                                };
                            if needs_region && placeholders.region.is_none() {
                                placeholders.region =
                                    detect_ps3_game_regions(svc).into_iter().next();
                            }
                            if needs_user {
                                placeholders.user_id = detect_ps3_user_ids(svc).into_iter().next();
                            }
                        }

                        let resolved_base = install_paths
                            .first()
                            .and_then(|tpl| resolve_install_path(tpl, &placeholders).ok())
                            .map(|p| {
                                if p.ends_with('/') || p.ends_with('\\') {
                                    p
                                } else if let Some((dir, _)) = p.rsplit_once('/') {
                                    format!("{dir}/")
                                } else {
                                    p
                                }
                            })
                            .unwrap_or_else(|| remote_base.clone());

                        let local_existing = Path::new(&url_bg).is_file();
                        let lower = filename_bg.to_ascii_lowercase();
                        let is_archive = lower.ends_with(".zip")
                            || lower.ends_with(".rar")
                            || lower.ends_with(".7z");

                        let job = if local_existing && !is_archive {
                            let remote_target = install_paths
                                .first()
                                .and_then(|tpl| resolve_install_path(tpl, &placeholders).ok())
                                .unwrap_or_else(|| {
                                    format!(
                                        "{}/{}",
                                        resolved_base.trim_end_matches('/'),
                                        filename_bg
                                    )
                                });
                            TransferJob {
                                title: title_bg,
                                download_url: None,
                                local_archive_path: None,
                                extract_dir: None,
                                remote_base_dir: Some(resolved_base),
                                explicit_files: vec![PlannedFileTransfer {
                                    local_path: PathBuf::from(&url_bg),
                                    remote_path: remote_target,
                                    backup_local_path: None,
                                }],
                                backup_existing,
                                backup_root: Some(backup_root),
                            }
                        } else {
                            let safe_name =
                                moddeck_core::safe_path::clean_segment(Some(&filename_bg));
                            let local_archive = if local_existing {
                                PathBuf::from(&url_bg)
                            } else {
                                temp_dir.join(if safe_name.is_empty() {
                                    "transfer.zip".to_string()
                                } else {
                                    safe_name
                                })
                            };
                            TransferJob {
                                title: title_bg,
                                download_url: (!local_existing).then_some(url_bg),
                                local_archive_path: Some(local_archive),
                                extract_dir: Some(temp_dir.join("extracted")),
                                remote_base_dir: Some(resolved_base),
                                explicit_files: Vec::new(),
                                backup_existing,
                                backup_root: Some(backup_root),
                            }
                        };

                        match session {
                            LiveConsoleSession::Ps3 { ftp, .. }
                            | LiveConsoleSession::Ps4 { ftp } => {
                                execute_transfer_streaming(&job, ftp, &cancel, &ev_tx)
                            }
                            LiveConsoleSession::Xbox360 { xbdm } => {
                                execute_transfer_streaming(&job, xbdm, &cancel, &ev_tx)
                            }
                        }
                    }
                }
            };
            let _ = done_tx.send(outcome);
        });

        // Live streaming UI event drain loop (~60ms cadence).
        cx.spawn(async move |this, cx| {
            loop {
                cx.background_executor()
                    .timer(Duration::from_millis(60))
                    .await;
                let mut batch = Vec::new();
                while let Ok(ev) = ev_rx.try_recv() {
                    batch.push(ev);
                }
                let finished = done_rx.try_recv().ok();
                let is_done = finished.is_some();

                if !batch.is_empty() || is_done {
                    let updated = this.update(cx, |shell, cx| {
                        if let Some(ActiveDialog::Transfer {
                            stage,
                            message,
                            files_done,
                            files_total,
                            bytes_done,
                            bytes_total,
                            log_lines,
                            ..
                        }) = shell.state.active_dialog.as_mut()
                        {
                            for ev in batch {
                                *stage = ev.stage;
                                *message = ev.message.clone();
                                *files_done = ev.files_done;
                                *files_total = ev.files_total.max(1);
                                *bytes_done = ev.bytes_done;
                                *bytes_total = ev.bytes_total;
                                log_lines.push(ev.message);
                            }
                        }

                        if let Some(outcome) = finished {
                            let prev_logs = match &shell.state.active_dialog {
                                Some(ActiveDialog::Transfer { log_lines, .. }) => log_lines.clone(),
                                _ => vec![],
                            };
                            match outcome {
                                Ok(out) => {
                                    let count = out.files_installed.len();
                                    let bytes = out.total_bytes_uploaded;
                                    let mut logs = prev_logs;
                                    logs.push(format!(
                                        "Completed: {count} file(s), {bytes} bytes uploaded."
                                    ));
                                    shell.state.active_dialog = Some(ActiveDialog::Transfer {
                                        title: title.clone(),
                                        stage: TransferStage::Completed,
                                        message: format!(
                                            "Installed {count} file(s) ({bytes} bytes uploaded)."
                                        ),
                                        files_done: count,
                                        files_total: count.max(1),
                                        bytes_done: bytes,
                                        bytes_total: Some(bytes),
                                        log_lines: logs,
                                    });
                                    // Record in active profile's installed_mods list.
                                    if let Some(idx) = shell.state.active_profile_idx
                                        && let Some(profile) =
                                            shell.state.settings.console_profiles.get_mut(idx)
                                    {
                                        let ts = SystemTime::now()
                                            .duration_since(UNIX_EPOCH)
                                            .map(|d| d.as_secs().to_string())
                                            .unwrap_or_default();
                                        profile.installed_mods.push(InstalledModInfo {
                                            platform: active_platform,
                                            name: Some(title.clone()),
                                            total_files: count as i64,
                                            date_installed: Some(ts),
                                            download_files: DownloadFiles {
                                                name: title.clone(),
                                                install_paths: out.files_installed,
                                                ..Default::default()
                                            },
                                            ..Default::default()
                                        });
                                        shell.state.persist_settings();
                                    }
                                    shell.state.status_banner =
                                        format!("Installed {title} ({count} file(s)).");
                                }
                                Err(err) => {
                                    let mut logs = prev_logs;
                                    logs.push(format!("ERROR: {err:#}"));
                                    shell.state.active_dialog = Some(ActiveDialog::Transfer {
                                        title: title.clone(),
                                        stage: TransferStage::Failed,
                                        message: format!("Transfer failed: {err:#}"),
                                        files_done: 0,
                                        files_total: 1,
                                        bytes_done: 0,
                                        bytes_total: None,
                                        log_lines: logs,
                                    });
                                    shell.state.status_banner = format!("Transfer failed: {err:#}");
                                }
                            }
                        }
                        cx.notify();
                    });
                    if updated.is_err() || is_done {
                        break;
                    }
                }
            }
        })
        .detach();
    }

    pub fn run_ps3_webman_action<F>(&mut self, op: F, ok_msg: &'static str, cx: &mut Context<Self>)
    where
        F: FnOnce(&WebManClient) -> anyhow::Result<()> + Send + 'static,
    {
        // The webMAN command runs on the background executor under `try_lock` (U1):
        // a transfer holding the session lock surfaces the busy banner instead of
        // freezing input.
        let session_arc = self.state.session.clone();
        cx.spawn(async move |this, cx| {
            let res: Result<(), String> = cx
                .background_spawn(async move {
                    let Ok(guard) = session_arc.try_lock() else {
                        return Err(CONSOLE_BUSY.into());
                    };
                    match guard.as_ref() {
                        Some(LiveConsoleSession::Ps3 { webman, .. }) => {
                            op(webman).map_err(|e| format!("{e:#}"))
                        }
                        _ => Err("Connect to a PS3 console first.".into()),
                    }
                })
                .await;
            let msg = match res {
                Ok(()) => ok_msg.to_string(),
                Err(e) => e,
            };
            let _ = this.update(cx, |shell, cx| {
                if let Some(
                    ActiveDialog::Ps3ConsoleManager { feedback, .. }
                    | ActiveDialog::Ps3GameLauncher { feedback, .. },
                ) = shell.state.active_dialog.as_mut()
                {
                    *feedback = msg.clone();
                }
                shell.state.status_banner = msg;
                cx.notify();
            });
        })
        .detach();
    }

    pub fn run_xbox_power(&mut self, action: ConsolePowerAction, cx: &mut Context<Self>) {
        // The XBDM power command runs on the background executor under `try_lock`
        // (U1): a transfer holding the session lock surfaces the busy banner
        // instead of freezing input.
        let session_arc = self.state.session.clone();
        cx.spawn(async move |this, cx| {
            let res: Result<(), String> = cx
                .background_spawn(async move {
                    let Ok(mut guard) = session_arc.try_lock() else {
                        return Err(CONSOLE_BUSY.into());
                    };
                    match guard.as_mut() {
                        Some(LiveConsoleSession::Xbox360 { xbdm }) => {
                            xbdm.power(action).map_err(|e| format!("{e:#}"))
                        }
                        _ => Err("Connect to an Xbox 360 console first.".into()),
                    }
                })
                .await;
            let msg = match res {
                Ok(()) => format!("Sent Xbox 360 power command: {action:?}."),
                Err(e) => e,
            };
            let _ = this.update(cx, |shell, cx| {
                if let Some(ActiveDialog::XboxConsoleManager { feedback, .. }) =
                    shell.state.active_dialog.as_mut()
                {
                    *feedback = msg.clone();
                }
                shell.state.status_banner = msg;
                cx.notify();
            });
        })
        .detach();
    }

    fn handle_key_down(&mut self, ev: &KeyDownEvent, window: &mut Window, cx: &mut Context<Self>) {
        let key = ev.keystroke.key.as_str();
        if key == "escape" && self.state.active_dialog.is_some() {
            self.state.active_dialog = None;
            cx.notify();
        } else if key == "f5" {
            let active = self.state.active_page.clone();
            if active == page_keys::DASHBOARD {
                self.trigger_dashboard_fetch(cx);
            } else if active == page_keys::FILE_MANAGER {
                self.refresh_remote_dir_async(cx);
                cx.notify();
            } else {
                self.trigger_active_page_fetch(cx);
            }
        } else if (ev.keystroke.modifiers.control || ev.keystroke.modifiers.platform)
            && key.eq_ignore_ascii_case("f")
        {
            let fh = self.search_input.read(cx).focus_handle(cx);
            window.focus(&fh, cx);
        }
    }

    fn render_brand_bar(&self, cx: &mut Context<Self>) -> gpui_kit::Div {
        let tab = self.state.active_tab;
        let profile_pill = self.state.active_profile_label();
        let has_update = self.state.available_update.clone();

        h_flex()
            .h(px(layout::BRAND_BAR_PX))
            .w_full()
            .bg(theme::chrome())
            .border_b_1()
            .border_color(theme::border())
            .px_4()
            .items_center()
            .justify_between()
            .child(
                h_flex()
                    .items_center()
                    .gap_4()
                    // Brand mark + ModDeck title
                    .child(
                        h_flex()
                            .items_center()
                            .gap_2()
                            .child(
                                svg()
                                    .path("moddeck/mark.svg")
                                    .size(px(20.0))
                                    .text_color(theme::accent()),
                            )
                            .child(
                                div()
                                    .text_size(px(15.0))
                                    .font_weight(FontWeight::BOLD)
                                    .text_color(theme::text_primary())
                                    .child(moddeck_core::APP_NAME),
                            ),
                    )
                    // Segmented Home | Tools switcher
                    .child(
                        h_flex()
                            .p_0p5()
                            .rounded_md()
                            .bg(theme::recessed())
                            .border_1()
                            .border_color(theme::border())
                            .gap_1()
                            .child(
                                pill_button(
                                    "tab-home",
                                    tr("TAB_HOME", "Home"),
                                    tab == CommandTab::Home,
                                )
                                .on_click(cx.listener(
                                    |this, _, _, cx| {
                                        this.state.active_tab = CommandTab::Home;
                                        cx.notify();
                                    },
                                )),
                            )
                            .child(
                                pill_button(
                                    "tab-tools",
                                    tr("TAB_TOOLS", "Tools"),
                                    tab == CommandTab::Tools,
                                )
                                .on_click(cx.listener(
                                    |this, _, _, cx| {
                                        this.state.active_tab = CommandTab::Tools;
                                        cx.notify();
                                    },
                                )),
                            ),
                    ),
            )
            .child(
                h_flex()
                    .items_center()
                    .gap_2()
                    .when_some(has_update, |el, rel| {
                        el.child(
                            vermilion_button("hdr-update", format!("Update {}", rel.tag_name))
                                .on_click(cx.listener(|this, _, _, cx| {
                                    this.open_update_dialog(cx);
                                })),
                        )
                    })
                    // Single-line profile pill (never wraps onto 2 lines)
                    .child(
                        div()
                            .id("profile-pill")
                            .px_3()
                            .py_1()
                            .rounded_md()
                            .bg(theme::raised())
                            .border_1()
                            .border_color(theme::border())
                            .font_family(FONT_MONO)
                            .text_size(px(type_scale::MONO))
                            .text_color(theme::text_primary())
                            .whitespace_nowrap()
                            .cursor_pointer()
                            .hover(|s| s.border_color(theme::accent()))
                            .on_click(cx.listener(|this, _, window, cx| {
                                this.open_dialog(
                                    ActiveDialog::Connections {
                                        scanning: false,
                                        discovered: vec![],
                                        scan_status: "Select a saved profile or scan your LAN."
                                            .into(),
                                    },
                                    window,
                                    cx,
                                );
                            }))
                            .child(profile_pill),
                    )
                    .child(
                        pill_button("hdr-support", "Support Project ↗", false).on_click(
                            cx.listener(|_, _, _, _| {
                                open_external_url(urls::MODDECK_REPO);
                            }),
                        ),
                    ),
            )
    }

    fn render_command_deck(&self, cx: &mut Context<Self>) -> gpui_kit::Div {
        let connected = self.state.connection.is_connected();

        let mut bar = h_flex()
            .h(px(layout::COMMAND_DECK_PX))
            .w_full()
            .bg(theme::recessed())
            .border_b_1()
            .border_color(theme::border())
            .px_4()
            .gap_1p5()
            .items_center()
            .overflow_x_hidden();

        match self.state.active_tab {
            CommandTab::Home => {
                bar = bar
                    .child(
                        vermilion_button(
                            "cmd-connect",
                            if connected {
                                tr("LABEL_DISCONNECT", "Console Connected")
                            } else {
                                tr("LABEL_CONNECT", "Connect Console")
                            },
                        )
                        .on_click(cx.listener(|this, _, window, cx| {
                            this.open_dialog(
                                ActiveDialog::Connections {
                                    scanning: false,
                                    discovered: vec![],
                                    scan_status: "Select a saved profile or scan your LAN.".into(),
                                },
                                window,
                                cx,
                            );
                        })),
                    )
                    .child(
                        pill_button("cmd-profiles", tr("LABEL_PROFILES", "Profiles"), false)
                            .on_click(cx.listener(|this, _, window, cx| {
                                this.state.settings_tab = 1;
                                this.navigate_to_page(page_keys::SETTINGS, window, cx);
                            })),
                    )
                    .child(
                        pill_button("cmd-updates-finder", "Game Updates", false).on_click(
                            cx.listener(|this, _, window, cx| {
                                this.open_dialog(
                                    ActiveDialog::GameUpdatesFinder {
                                        title_id: "BLUS30377".into(),
                                        results: vec![],
                                        feedback:
                                            "Query Sony CDN title update XML for PS3 Title IDs."
                                                .into(),
                                    },
                                    window,
                                    cx,
                                );
                            }),
                        ),
                    )
                    .child(
                        pill_button("cmd-request", "Request Mods", false).on_click(cx.listener(
                            |this, _, window, cx| {
                                this.open_dialog(ActiveDialog::RequestMods, window, cx);
                            },
                        )),
                    )
                    .child(
                        pill_button("cmd-report", "Report Issue", false).on_click(cx.listener(
                            |this, _, window, cx| {
                                this.open_dialog(ActiveDialog::ReportIssue, window, cx);
                            },
                        )),
                    )
                    .child(
                        pill_button("cmd-check-upd", "Check for Updates", false).on_click(
                            cx.listener(|this, _, _, cx| {
                                this.open_update_dialog(cx);
                            }),
                        ),
                    )
                    .child(
                        pill_button(
                            "cmd-about",
                            localized_page_title(page_keys::ABOUT),
                            self.state.active_page == page_keys::ABOUT,
                        )
                        .on_click(cx.listener(|this, _, window, cx| {
                            this.navigate_to_page(page_keys::ABOUT, window, cx);
                        })),
                    );
            }
            CommandTab::Tools => {
                // Full single-row PS3 + Xbox 360 tools deck (all backed by real transports & editable forms).
                bar = bar
                    .child(
                        pill_button("tool-ps3-mgr", "PS3 Mgr", false).on_click(cx.listener(
                            |this, _, window, cx| {
                                this.open_dialog(
                                    ActiveDialog::Ps3ConsoleManager {
                                        info: None,
                                        idps_input: String::new(),
                                        psid_input: String::new(),
                                        notify_input: "ModDeck Connected".into(),
                                        buzzer_mode: BuzzerMode::Single,
                                        led_color: LedColor::Green,
                                        led_mode: LedMode::On,
                                        feedback: "Ready — query PS3 via webMAN/PS3MAPI.".into(),
                                    },
                                    window,
                                    cx,
                                );
                            },
                        )),
                    )
                    .child(
                        pill_button("tool-ps3-gl", "PS3 Games", false).on_click(cx.listener(
                            |this, _, window, cx| {
                                this.open_dialog(
                                    ActiveDialog::Ps3GameLauncher {
                                        games: vec![],
                                        feedback: "Load games from webMAN /games.ps3.".into(),
                                    },
                                    window,
                                    cx,
                                );
                            },
                        )),
                    )
                    .child(pill_button("tool-ps3-plug", "PS3 Plugins", false).on_click(
                        cx.listener(|this, _, window, cx| {
                            this.open_dialog(
                                ActiveDialog::Ps3BootPlugins {
                                    lines: vec![],
                                    feedback: "Load /dev_hdd0/boot_plugins.txt via PS3 FTP.".into(),
                                },
                                window,
                                cx,
                            );
                        }),
                    ))
                    .child(
                        pill_button("tool-ps3-bkp", "Backups", false).on_click(cx.listener(
                            |this, _, window, cx| {
                                let files = this.state.list_local_backup_files();
                                this.open_dialog(
                                    ActiveDialog::Ps3BackupFiles {
                                        feedback: format!(
                                            "Found {} local backup file(s).",
                                            files.len()
                                        ),
                                        files,
                                    },
                                    window,
                                    cx,
                                );
                            },
                        )),
                    )
                    .child(
                        pill_button("tool-ps3-pkgs", "PS3 PKGs", false).on_click(cx.listener(
                            |this, _, window, cx| {
                                this.open_dialog(
                                    ActiveDialog::Ps3PackageFiles {
                                        packages: vec![],
                                        feedback: "Inspect /dev_hdd0/packages on PS3.".into(),
                                    },
                                    window,
                                    cx,
                                );
                            },
                        )),
                    )
                    .child(
                        pill_button("tool-ps3-shot", "PS3 Shot", false).on_click(cx.listener(
                            |this, _, window, cx| {
                                this.open_dialog(
                                    ActiveDialog::Ps3TakeScreenshot {
                                        endpoint: this.state.screenshot_upload_endpoint.clone(),
                                        last_saved: None,
                                        feedback: "Capture via webMAN /screenshot.ps3.".into(),
                                    },
                                    window,
                                    cx,
                                );
                            },
                        )),
                    )
                    .child(div().w(px(1.0)).h(px(18.0)).bg(theme::border()))
                    .child(
                        pill_button("tool-xb-mgr", "Xbox Mgr", false).on_click(cx.listener(
                            |this, _, window, cx| {
                                this.open_dialog(
                                    ActiveDialog::XboxConsoleManager {
                                        info: None,
                                        notify_input: "ModDeck Connected".into(),
                                        notify_icon: XNotifyType::FlashingHappyFace,
                                        feedback: "Ready — query Xbox 360 via XBDM + JRPC2.".into(),
                                    },
                                    window,
                                    cx,
                                );
                            },
                        )),
                    )
                    .child(
                        pill_button("tool-xb-dl", "Dashlaunch", false).on_click(cx.listener(
                            |this, _, window, cx| {
                                let (
                                    default_path,
                                    ini_text,
                                    plugins,
                                    noupdater,
                                    liveblock,
                                    feedback,
                                ) = this.state.load_dashlaunch_ini();
                                this.open_dialog(
                                    ActiveDialog::XboxDashlaunch {
                                        default_path,
                                        ini_text,
                                        plugins,
                                        noupdater,
                                        liveblock,
                                        feedback,
                                    },
                                    window,
                                    cx,
                                );
                            },
                        )),
                    )
                    .child(
                        pill_button("tool-xb-gl", "XEX", false).on_click(cx.listener(
                            |this, _, window, cx| {
                                this.open_dialog(
                                    ActiveDialog::XboxGameLauncher {
                                        xex_path: r"Hdd1:\Aurora\Aurora.xex".into(),
                                        directory: r"Hdd1:\Aurora".into(),
                                        feedback: "Launch any .xex title via XBDM magicboot."
                                            .into(),
                                    },
                                    window,
                                    cx,
                                );
                            },
                        )),
                    )
                    .child(
                        pill_button("tool-xb-stfs", "Resigner", false).on_click(cx.listener(
                            |this, _, window, cx| {
                                this.open_dialog(
                                    ActiveDialog::XboxSaveResigner {
                                        file_path: String::new(),
                                        profile_id: "E0000123456789AB".into(),
                                        console_id: String::new(),
                                        device_id: String::new(),
                                        parsed: None,
                                        embedded_files: vec![],
                                        console_profiles: vec![],
                                        feedback: "Native Rust STFS (CON) resigner ready.".into(),
                                    },
                                    window,
                                    cx,
                                );
                            },
                        )),
                    )
                    .child(
                        pill_button("tool-xb-xuid", "XUID", false).on_click(cx.listener(
                            |this, _, window, cx| {
                                this.open_dialog(
                                    ActiveDialog::XboxXuidSpoofer {
                                        address_hex: "838BA820".into(),
                                        xuid_hex: "0009000012345678".into(),
                                        feedback: "Ready — writes 16-hex XUID via JRPC2/XBDM."
                                            .into(),
                                    },
                                    window,
                                    cx,
                                );
                            },
                        )),
                    )
                    .child(
                        pill_button("tool-xb-mod", "Modules", false).on_click(cx.listener(
                            |this, _, window, cx| {
                                this.open_dialog(
                                    ActiveDialog::XboxModuleLoader {
                                        module_path: r"Hdd1:\ModMenu.xex".into(),
                                        loaded_modules: vec![],
                                        feedback: "Load or list .xex modules via JRPC2/XBDM."
                                            .into(),
                                    },
                                    window,
                                    cx,
                                );
                            },
                        )),
                    )
                    .child(
                        pill_button("tool-xb-shot", "Xbox Shot", false).on_click(cx.listener(
                            |this, _, window, cx| {
                                this.open_dialog(
                                    ActiveDialog::XboxTakeScreenshot {
                                        last_saved: None,
                                        feedback: "Capture framebuffer via XBDM screenshot.".into(),
                                    },
                                    window,
                                    cx,
                                );
                            },
                        )),
                    )
                    .child(
                        pill_button("tool-xb-nb", "Neighborhood", false).on_click(cx.listener(
                            |this, _, window, cx| {
                                this.open_dialog(
                                    ActiveDialog::XboxNeighborhood {
                                        console_name: "ModDeck-360".into(),
                                        feedback: "Edit Xbox Neighborhood name via XBDM.".into(),
                                    },
                                    window,
                                    cx,
                                );
                            },
                        )),
                    );
            }
        }
        bar
    }

    fn render_sidebar(&self, cx: &mut Context<Self>) -> gpui_kit::Div {
        let active = self.state.active_page.as_str();
        let lib_leaves = visible_library_pages(self.state.active_platform, true);

        v_flex()
            .w(px(layout::SIDEBAR_WIDTH_PX))
            .h_full()
            .bg(theme::chrome())
            .py_3()
            .gap_1()
            .child(section_label(tr("GROUP_GENERAL", "GENERAL").to_uppercase()))
            .children(
                GENERAL_NAV
                    .iter()
                    .map(|&key| self.nav_row(key, active == key, cx).into_any_element()),
            )
            .child(div().h(px(10.0)))
            .child(section_label(tr("GROUP_LIBRARY", "LIBRARY").to_uppercase()))
            .children(
                lib_leaves
                    .into_iter()
                    .map(|key| self.nav_row(key, active == key, cx).into_any_element()),
            )
    }

    fn nav_row(
        &self,
        page_key: &'static str,
        active: bool,
        cx: &mut Context<Self>,
    ) -> gpui_kit::Stateful<gpui_kit::Div> {
        let icon = ModDeckAssets::nav_icon_path(page_key);
        let label = localized_page_title(page_key);

        h_flex()
            .id(gpui_kit::SharedString::from(format!("nav-{page_key}")))
            .h(px(layout::NAV_ROW_PX))
            .mx_2()
            .rounded_md()
            .bg(if active {
                theme::raised()
            } else {
                gpui_kit::rgba(0x0000_0000)
            })
            .hover(|s| s.bg(theme::raised()))
            .items_center()
            .cursor_pointer()
            .overflow_hidden()
            .on_click(cx.listener(move |this, _, window, cx| {
                this.navigate_to_page(page_key, window, cx);
            }))
            // 3px Signal Vermilion left indicator rail
            .child(
                div()
                    .w(px(layout::SELECTION_RAIL_PX))
                    .h_full()
                    .bg(if active {
                        theme::accent()
                    } else {
                        gpui_kit::rgba(0x0000_0000)
                    }),
            )
            .child(
                h_flex()
                    .px_3()
                    .gap_2p5()
                    .items_center()
                    .child(svg().path(icon).size(px(15.0)).text_color(if active {
                        theme::accent()
                    } else {
                        theme::text_muted()
                    }))
                    .child(
                        div()
                            .text_size(px(type_scale::BODY))
                            .font_weight(if active {
                                FontWeight::SEMIBOLD
                            } else {
                                FontWeight::NORMAL
                            })
                            .text_color(if active {
                                theme::text_primary()
                            } else {
                                theme::text_muted()
                            })
                            .child(label),
                    ),
            )
    }

    fn render_page_host(&self, cx: &mut Context<Self>) -> gpui_kit::AnyElement {
        match self.state.active_page.as_str() {
            page_keys::DASHBOARD => dashboard::render_dashboard(self, cx).into_any_element(),
            page_keys::DOWNLOADS => lists::render_downloads_page(self, cx).into_any_element(),
            page_keys::INSTALLED_FILES => {
                lists::render_installed_files_page(self, cx).into_any_element()
            }
            page_keys::FILE_MANAGER => lists::render_file_manager_page(self, cx).into_any_element(),
            page_keys::SETTINGS => {
                settings_about::render_settings_page(self, cx).into_any_element()
            }
            page_keys::ABOUT => settings_about::render_about_page(self, cx).into_any_element(),
            _ => library::render_library_page(self, cx).into_any_element(),
        }
    }

    fn render_status_bar(&self) -> gpui_kit::Div {
        let dot_color = match &self.state.connection {
            ConnectionStatus::Connected { .. } => theme::status_ok(),
            ConnectionStatus::Connecting(_) => theme::status_warn(),
            ConnectionStatus::Error(_) => theme::status_err(),
            ConnectionStatus::Disconnected => theme::status_muted(),
        };

        h_flex()
            .h(px(layout::STATUS_BAR_PX))
            .w_full()
            .bg(theme::chrome())
            .border_t_1()
            .border_color(theme::border())
            .px_4()
            .gap_3()
            .items_center()
            .child(div().size_2().rounded_full().bg(dot_color))
            .child(
                div()
                    .text_size(px(type_scale::MONO))
                    .text_color(theme::text_primary())
                    .child(self.state.connection.label()),
            )
            .when_some(self.state.current_game_label.clone(), |el, game| {
                el.child(div().w(px(1.0)).h(px(12.0)).bg(theme::border()))
                    .child(
                        div()
                            .font_family(FONT_MONO)
                            .text_size(px(type_scale::MONO))
                            .text_color(theme::accent())
                            .child(game),
                    )
            })
            .child(div().w(px(1.0)).h(px(12.0)).bg(theme::border()))
            .child(
                div()
                    .text_size(px(type_scale::MONO))
                    .text_color(theme::text_muted())
                    .overflow_hidden()
                    .whitespace_nowrap()
                    .child(self.state.status_banner.clone()),
            )
            .child(div().flex_1())
            .child(
                div()
                    .font_family(FONT_MONO)
                    .text_size(px(type_scale::MONO))
                    .text_color(theme::text_muted())
                    .child(format!(
                        "ModDeck v{} · Rust + GPUI",
                        env!("CARGO_PKG_VERSION")
                    )),
            )
    }
}

impl Render for ModDeckShell {
    fn render(&mut self, _window: &mut Window, cx: &mut Context<Self>) -> impl IntoElement {
        let modal = dialogs::render_active_dialog(self, cx);

        div()
            .relative()
            .size_full()
            .bg(theme::ground())
            .text_color(theme::text_primary())
            .font_family(FONT_SANS)
            .on_key_down(cx.listener(|this, ev, window, cx| {
                this.handle_key_down(ev, window, cx);
            }))
            .child(
                v_flex()
                    .size_full()
                    // 3px Signal Vermilion top rail
                    .child(
                        div()
                            .h(px(layout::TOP_RAIL_PX))
                            .w_full()
                            .bg(theme::accent()),
                    )
                    // 44px brand bar
                    .child(self.render_brand_bar(cx))
                    // 38px command deck
                    .child(self.render_command_deck(cx))
                    // Sidebar + 1px splitter + PageHost
                    .child(
                        h_flex()
                            .flex_1()
                            .min_h_0()
                            .w_full()
                            .child(self.render_sidebar(cx))
                            .child(div().w(px(1.0)).h_full().bg(theme::border()))
                            .child(
                                div()
                                    .flex_1()
                                    .min_w_0()
                                    .h_full()
                                    .child(self.render_page_host(cx)),
                            ),
                    )
                    // 30px status bar
                    .child(self.render_status_bar()),
            )
            .when_some(modal, |el, dlg| el.child(dlg))
    }
}

fn section_label(text: String) -> gpui_kit::Div {
    div()
        .px_4()
        .py_1()
        .font_family(FONT_MONO)
        .text_size(px(type_scale::MICRO))
        .font_weight(FontWeight::SEMIBOLD)
        .text_color(theme::text_muted())
        .child(text)
}
