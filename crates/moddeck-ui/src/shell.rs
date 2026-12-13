//! Main GPUI application shell (`ModDeckShell` — PLAN.md §10.1–§10.2 / Phase 3).
//!
//! Geometry matches the redesigned ModDeck WinForms layout 1:1:
//! - 3px Signal Vermilion top rail
//! - 44px `#141518` brand bar (SVG mark, `Home | Tools` switcher, single-line profile pill, Support)
//! - 38px `#111215` command deck (`Home` actions or `Tools` PS3/Xbox launcher strip)
//! - 216px `#141518` sidebar (`GENERAL` + `LIBRARY`, 34px rows, 3px vermilion active rail)
//! - 1px `#26292e` vertical splitter + `PageHost`
//! - 30px `#141518` status bar with semantic connection indicator dot
//! - Full-window modal overlay host (`dialogs::render_active_dialog`)

use std::path::PathBuf;
use std::sync::atomic::Ordering;

use gpui_kit::base::{h_flex, v_flex};
use gpui_kit::component::input::{InputEvent, InputState};
use gpui_kit::{Context, Entity, FontWeight, Render, Window, div, prelude::*, px, svg};
use moddeck_consoles::ps3::WebManClient;
use moddeck_consoles::transfers::{TransferJob, execute_transfer};
use moddeck_core::console_service::TransferStage;
use moddeck_core::runtime_rules::updater::ModDeckReleaseInfo;
use moddeck_core::settings::DownloadedItem;
use moddeck_core::urls;
use moddeck_core::window_policy::{page_keys, visible_library_pages};

use crate::assets::ModDeckAssets;
use crate::desktop::{
    check_for_moddeck_update, download_verify_and_stage_update, open_external_url,
};
use crate::dialogs;
use crate::pages::{dashboard, library, lists, pill_button, settings_about, vermilion_button};
use crate::state::{
    ActiveDialog, AppState, CommandTab, ConnectionStatus, LiveConsoleSession, PageFetchResult,
    fetch_dashboard_bundle, fetch_page_catalogue, page_display_title,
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
            state.active_dialog = Some(ActiveDialog::SetupWizard { step: 0 });
        }

        let search_input = cx.new(|cx| {
            InputState::new(window, cx)
                .placeholder("Filter by name, category, author, or region...")
        });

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
        };

        if !shell.state.smoke_mode {
            shell.trigger_dashboard_fetch(cx);
            shell.trigger_background_update_check(cx);
        }

        shell
    }

    pub fn navigate_to_page(&mut self, key: &str, window: &mut Window, cx: &mut Context<Self>) {
        self.state.active_page = key.to_string();
        self.state.selected_row_idx = None;
        self.state.search_query.clear();
        self.search_input.update(cx, |inp, cx| {
            inp.set_value("", window, cx);
        });
        self.state.sync_discord_presence();
        if !self.state.smoke_mode {
            if key == page_keys::DASHBOARD {
                if self.state.cache.favorite_games.is_empty() {
                    self.trigger_dashboard_fetch(cx);
                }
            } else if key == page_keys::FILE_MANAGER {
                if self.state.connection.is_connected() {
                    self.state.refresh_remote_dir();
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

    pub fn trigger_dashboard_fetch(&self, cx: &mut Context<Self>) {
        let img_cache = self.state.image_cache.clone();
        cx.spawn(async move |this, cx| {
            let bundle = cx
                .background_spawn(async move {
                    let bundle = fetch_dashboard_bundle();
                    for g in bundle.favorite_games.iter().take(6) {
                        if let Some(url) = g.image_url.as_deref() {
                            let _ = img_cache.fetch_or_get(url);
                        }
                    }
                    for m in bundle.favorite_mods.iter().take(6) {
                        if let Some(url) = m.image_url.as_deref() {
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
                            status: format!("Update available: {}", rel.tag_name),
                        });
                    }
                    Ok(None) => {
                        shell.state.active_dialog = Some(ActiveDialog::Update {
                            checking: false,
                            release: None,
                            status: format!(
                                "You are up to date (ModDeck v{}).",
                                env!("CARGO_PKG_VERSION")
                            ),
                        });
                    }
                    Err(err) => {
                        shell.state.active_dialog = Some(ActiveDialog::Update {
                            checking: false,
                            release: None,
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
                                "Update verified & staged cleanly. Apply script: {}",
                                script.display()
                            ),
                        });
                    }
                    Err(err) => {
                        shell.state.active_dialog = Some(ActiveDialog::Update {
                            checking: false,
                            release: shell.state.available_update.clone(),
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
                        download_file: moddeck_core::models::DownloadFiles {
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

    pub fn start_console_transfer(
        &mut self,
        title: String,
        filename: String,
        url: String,
        cx: &mut Context<Self>,
    ) {
        if !self.state.connection.is_connected() {
            if let Some(ActiveDialog::Detail { status_note, .. }) =
                self.state.active_dialog.as_mut()
            {
                *status_note = Some("Connect to a console first (click Connect Console).".into());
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

        self.state.active_dialog = Some(ActiveDialog::Transfer {
            title: title.clone(),
            stage: TransferStage::Downloading,
            message: format!("Starting transfer for {title}..."),
            files_done: 0,
            files_total: 1,
            bytes_done: 0,
            bytes_total: None,
            log_lines: vec![format!("Source: {url}"), format!("Target: {remote_base}")],
        });
        cx.notify();

        let safe_name = moddeck_core::safe_path::clean_segment(Some(&filename));
        let local_archive = temp_dir.join(if safe_name.is_empty() {
            "transfer.zip".to_string()
        } else {
            safe_name
        });

        let job = TransferJob {
            title: title.clone(),
            download_url: Some(url),
            local_archive_path: Some(local_archive),
            extract_dir: Some(temp_dir.join("extracted")),
            remote_base_dir: Some(remote_base),
            explicit_files: Vec::new(),
            backup_existing,
            backup_root: Some(backup_root),
        };

        cx.spawn(async move |this, cx| {
            let outcome = cx
                .background_spawn(async move {
                    let mut guard = session_arc.lock().unwrap();
                    let Some(session) = guard.as_mut() else {
                        anyhow::bail!("Console disconnected");
                    };
                    let mut log_sink = Vec::new();
                    let res = match session {
                        LiveConsoleSession::Ps3 { ftp, .. } | LiveConsoleSession::Ps4 { ftp } => {
                            execute_transfer(&job, ftp, &cancel, &mut |ev| {
                                log_sink.push(ev.message);
                            })
                        }
                        LiveConsoleSession::Xbox360 { xbdm } => {
                            execute_transfer(&job, xbdm, &cancel, &mut |ev| {
                                log_sink.push(ev.message);
                            })
                        }
                    };
                    res.map(|o| (o, log_sink))
                })
                .await;

            let _ = this.update(cx, |shell, cx| {
                match outcome {
                    Ok((out, logs)) => {
                        shell.state.active_dialog = Some(ActiveDialog::Transfer {
                            title,
                            stage: TransferStage::Completed,
                            message: format!(
                                "Installed {} file(s) ({} bytes uploaded).",
                                out.files_installed.len(),
                                out.total_bytes_uploaded
                            ),
                            files_done: out.files_installed.len(),
                            files_total: out.files_installed.len(),
                            bytes_done: out.total_bytes_uploaded,
                            bytes_total: Some(out.total_bytes_uploaded),
                            log_lines: logs,
                        });
                    }
                    Err(err) => {
                        shell.state.active_dialog = Some(ActiveDialog::Transfer {
                            title,
                            stage: TransferStage::Failed,
                            message: format!("Transfer failed: {err:#}"),
                            files_done: 0,
                            files_total: 1,
                            bytes_done: 0,
                            bytes_total: None,
                            log_lines: vec![format!("{err:#}")],
                        });
                    }
                }
                cx.notify();
            });
        })
        .detach();
    }

    pub fn run_ps3_webman_action<F>(&mut self, op: F, ok_msg: &str, cx: &mut Context<Self>)
    where
        F: FnOnce(&WebManClient) -> anyhow::Result<()>,
    {
        let res = {
            let guard = self.state.session.lock().unwrap();
            match guard.as_ref() {
                Some(LiveConsoleSession::Ps3 { webman, .. }) => {
                    op(webman).map_err(|e| format!("{e:#}"))
                }
                _ => Err("Connect to a PS3 console first.".into()),
            }
        };
        let msg = match res {
            Ok(()) => ok_msg.to_string(),
            Err(e) => e,
        };
        if let Some(
            ActiveDialog::Ps3ConsoleManager { feedback, .. }
            | ActiveDialog::Ps3GameLauncher { feedback, .. },
        ) = self.state.active_dialog.as_mut()
        {
            *feedback = msg.clone();
        }
        self.state.status_banner = msg;
        cx.notify();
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
                                pill_button("tab-home", "Home", tab == CommandTab::Home).on_click(
                                    cx.listener(|this, _, _, cx| {
                                        this.state.active_tab = CommandTab::Home;
                                        cx.notify();
                                    }),
                                ),
                            )
                            .child(
                                pill_button("tab-tools", "Tools", tab == CommandTab::Tools)
                                    .on_click(cx.listener(|this, _, _, cx| {
                                        this.state.active_tab = CommandTab::Tools;
                                        cx.notify();
                                    })),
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
                            .on_click(cx.listener(|this, _, _, cx| {
                                this.state.active_dialog = Some(ActiveDialog::Connections);
                                cx.notify();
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
            .gap_2()
            .items_center()
            .overflow_x_hidden();

        match self.state.active_tab {
            CommandTab::Home => {
                bar = bar
                    .child(
                        vermilion_button(
                            "cmd-connect",
                            if connected {
                                "Console Connected"
                            } else {
                                "Connect Console"
                            },
                        )
                        .on_click(cx.listener(|this, _, _, cx| {
                            this.state.active_dialog = Some(ActiveDialog::Connections);
                            cx.notify();
                        })),
                    )
                    .child(
                        pill_button("cmd-profiles", "Profiles", false).on_click(cx.listener(
                            |this, _, window, cx| {
                                this.state.settings_tab = 1;
                                this.navigate_to_page(page_keys::SETTINGS, window, cx);
                            },
                        )),
                    )
                    .child(
                        pill_button("cmd-updates-finder", "Game Updates", false).on_click(
                            cx.listener(|this, _, _, cx| {
                                this.state.active_dialog = Some(ActiveDialog::GameUpdatesFinder {
                                    title_id: "BLUS30377".into(),
                                    results: vec![],
                                    feedback: "Query Sony CDN title update XML for PS3 Title IDs."
                                        .into(),
                                });
                                cx.notify();
                            }),
                        ),
                    )
                    .child(
                        pill_button("cmd-request", "Request Mods", false).on_click(cx.listener(
                            |this, _, _, cx| {
                                this.state.active_dialog = Some(ActiveDialog::RequestMods);
                                cx.notify();
                            },
                        )),
                    )
                    .child(
                        pill_button("cmd-report", "Report Issue", false).on_click(cx.listener(
                            |this, _, _, cx| {
                                this.state.active_dialog = Some(ActiveDialog::ReportIssue);
                                cx.notify();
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
                            "About",
                            self.state.active_page == page_keys::ABOUT,
                        )
                        .on_click(cx.listener(|this, _, window, cx| {
                            this.navigate_to_page(page_keys::ABOUT, window, cx);
                        })),
                    );
            }
            CommandTab::Tools => {
                // Single-row compact PS3 + Xbox 360 tools deck (all backed by real transports).
                bar =
                    bar.child(pill_button("tool-ps3-mgr", "PS3 Manager", false).on_click(
                        cx.listener(|this, _, _, cx| {
                            this.state.active_dialog = Some(ActiveDialog::Ps3ConsoleManager {
                                info: None,
                                idps_input: String::new(),
                                psid_input: String::new(),
                                notify_input: "ModDeck Connected".into(),
                                feedback: "Ready — query PS3 via webMAN/PS3MAPI.".into(),
                            });
                            cx.notify();
                        }),
                    ))
                    .child(
                        pill_button("tool-ps3-gl", "PS3 Launcher", false).on_click(cx.listener(
                            |this, _, _, cx| {
                                this.state.active_dialog = Some(ActiveDialog::Ps3GameLauncher {
                                    games: vec![],
                                    feedback: "Load games from webMAN /games.ps3.".into(),
                                });
                                cx.notify();
                            },
                        )),
                    )
                    .child(
                        pill_button("tool-ps3-pkgs", "PS3 PKGs", false).on_click(cx.listener(
                            |this, _, _, cx| {
                                this.state.active_dialog = Some(ActiveDialog::Ps3PackageFiles {
                                    packages: vec![],
                                    feedback: "Inspect /dev_hdd0/packages on PS3.".into(),
                                });
                                cx.notify();
                            },
                        )),
                    )
                    .child(
                        pill_button("tool-ps3-shot", "PS3 Shot", false).on_click(cx.listener(
                            |this, _, _, cx| {
                                this.state.active_dialog = Some(ActiveDialog::Ps3TakeScreenshot {
                                    endpoint: this.state.screenshot_upload_endpoint.clone(),
                                    last_saved: None,
                                    feedback: "Capture via webMAN /screenshot.ps3.".into(),
                                });
                                cx.notify();
                            },
                        )),
                    )
                    .child(div().w(px(1.0)).h(px(18.0)).bg(theme::border()))
                    .child(
                        pill_button("tool-xb-mgr", "Xbox Manager", false).on_click(cx.listener(
                            |this, _, _, cx| {
                                this.state.active_dialog = Some(ActiveDialog::XboxConsoleManager {
                                    info: None,
                                    notify_input: "ModDeck Connected".into(),
                                    feedback: "Ready — query Xbox 360 via XBDM + JRPC2.".into(),
                                });
                                cx.notify();
                            },
                        )),
                    )
                    .child(
                        pill_button("tool-xb-dl", "Dashlaunch", false).on_click(cx.listener(
                            |this, _, _, cx| {
                                let (ini_text, plugins, feedback) =
                                    this.state.load_dashlaunch_ini();
                                this.state.active_dialog = Some(ActiveDialog::XboxDashlaunch {
                                    ini_text,
                                    plugins,
                                    feedback,
                                });
                                cx.notify();
                            },
                        )),
                    )
                    .child(
                        pill_button("tool-xb-stfs", "Save Resigner", false).on_click(cx.listener(
                            |this, _, _, cx| {
                                this.state.active_dialog = Some(ActiveDialog::XboxSaveResigner {
                                    file_path: String::new(),
                                    profile_id: "E0000123456789AB".into(),
                                    console_id: String::new(),
                                    device_id: String::new(),
                                    parsed: None,
                                    feedback: "Native Rust STFS (CON) resigner ready.".into(),
                                });
                                cx.notify();
                            },
                        )),
                    )
                    .child(pill_button("tool-xb-xuid", "XUID Spoofer", false).on_click(
                        cx.listener(|this, _, _, cx| {
                            this.state.active_dialog = Some(ActiveDialog::XboxXuidSpoofer {
                                address_hex: "838BA820".into(),
                                xuid_hex: "0009000012345678".into(),
                                feedback: "Ready — writes 16-hex XUID via JRPC2/XBDM.".into(),
                            });
                            cx.notify();
                        }),
                    ))
                    .child(
                        pill_button("tool-xb-mod", "Modules", false).on_click(cx.listener(
                            |this, _, _, cx| {
                                this.state.active_dialog = Some(ActiveDialog::XboxModuleLoader {
                                    module_path: r"Hdd1:\ModMenu.xex".into(),
                                    feedback: "Load .xex module via JRPC2.".into(),
                                });
                                cx.notify();
                            },
                        )),
                    )
                    .child(
                        pill_button("tool-xb-nb", "Neighborhood", false).on_click(cx.listener(
                            |this, _, _, cx| {
                                this.state.active_dialog = Some(ActiveDialog::XboxNeighborhood {
                                    console_name: "ModDeck-360".into(),
                                    feedback: "Edit Xbox Neighborhood name via XBDM.".into(),
                                });
                                cx.notify();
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
            .child(section_label("GENERAL"))
            .children(
                GENERAL_NAV
                    .iter()
                    .map(|&key| self.nav_row(key, active == key, cx).into_any_element()),
            )
            .child(div().h(px(10.0)))
            .child(section_label("LIBRARY"))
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
        let label = page_display_title(page_key);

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
            .child(div().w(px(1.0)).h(px(12.0)).bg(theme::border()))
            .child(
                div()
                    .text_size(px(type_scale::MONO))
                    .text_color(theme::text_muted())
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

fn section_label(text: &'static str) -> gpui_kit::Div {
    div()
        .px_4()
        .py_1()
        .font_family(FONT_MONO)
        .text_size(px(type_scale::MICRO))
        .font_weight(FontWeight::SEMIBOLD)
        .text_color(theme::text_muted())
        .child(text)
}
