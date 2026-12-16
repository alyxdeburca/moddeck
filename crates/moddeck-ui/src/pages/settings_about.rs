//! Settings (with live 6-language switcher, console profiles with edit/create,
//! editable transfer & console paths, Discord RPC, and screenshot upload config)
//! and About page (PLAN.md §10.3 / Phase 5 & 8 + Milestone 2).

use gpui_kit::base::{h_flex, v_flex};
use gpui_kit::{Context, FontWeight, div, prelude::*, px, svg};
use moddeck_core::settings::SettingsData;
use moddeck_core::window_policy::page_keys;
use moddeck_core::{l10n, urls};

use crate::desktop::{install_desktop_integration, open_external_url, resolve_install_exec_path};
use crate::forms::labeled_input;
use crate::pages::{badge, page_header, pill_button, surface_card, vermilion_button};
use crate::shell::ModDeckShell;
use crate::state::{ActiveDialog, ConnectionStatus, localized_page_title, platform_full_name};
use crate::theme::{self, FONT_MONO, type_scale};

const SETTINGS_TABS: [&str; 4] = [
    "General & Language",
    "Console Profiles",
    "Transfers & Paths",
    "Integrations",
];

pub fn render_settings_page(
    shell: &ModDeckShell,
    cx: &mut Context<ModDeckShell>,
) -> impl IntoElement {
    let tab = shell.state.settings_tab;
    let tab_bar = h_flex()
        .w_full()
        .px_5()
        .py_2p5()
        .gap_2()
        .bg(theme::chrome())
        .border_b_1()
        .border_color(theme::border())
        .children(SETTINGS_TABS.iter().enumerate().map(|(i, &label)| {
            pill_button(("set-tab", i), label, tab == i)
                .on_click(cx.listener(move |this, _, window, cx| {
                    this.state.settings_tab = i;
                    if i == 2 {
                        this.forms.seed_for_settings(
                            &this.state.settings,
                            &this.state.screenshot_upload_endpoint,
                            window,
                            cx,
                        );
                    }
                    cx.notify();
                }))
                .into_any_element()
        }));

    let content = match tab {
        0 => render_general_tab(shell, cx).into_any_element(),
        1 => render_profiles_tab(shell, cx).into_any_element(),
        2 => render_transfers_tab(shell, cx).into_any_element(),
        _ => render_integrations_tab(shell, cx).into_any_element(),
    };

    v_flex()
        .size_full()
        .bg(theme::ground())
        .child(page_header(
            localized_page_title(page_keys::SETTINGS),
            shell.state.settings_path.display().to_string(),
            vec![
                pill_button("set-wizard", "Setup Wizard", false)
                    .on_click(cx.listener(|this, _, window, cx| {
                        this.open_dialog(
                            ActiveDialog::SetupWizard {
                                step: 0,
                                scanning: false,
                                discovered: vec![],
                                scan_status: "Scan your LAN or add a profile manually.".into(),
                            },
                            window,
                            cx,
                        );
                    }))
                    .into_any_element(),
            ],
        ))
        .child(tab_bar)
        .child(
            v_flex()
                .id("settings-scroll")
                .flex_1()
                .min_h_0()
                .overflow_y_scroll()
                .p_5()
                .gap_4()
                .child(content),
        )
}

fn render_general_tab(shell: &ModDeckShell, cx: &mut Context<ModDeckShell>) -> gpui_kit::Div {
    let active_lang = shell.state.settings.language.clone();
    let langs = l10n::display_names();

    v_flex()
        .gap_4()
        .child(
            surface_card("Display Language", Some("6 embedded languages".into())).child(
                h_flex()
                    .p_4()
                    .flex_wrap()
                    .gap_2()
                    .children(langs.into_iter().enumerate().map(|(i, name)| {
                        let is_active = active_lang == name;
                        pill_button(("lang", i), name, is_active)
                            .on_click(cx.listener(move |this, _, _, cx| {
                                this.state.switch_language(name);
                                cx.notify();
                            }))
                            .into_any_element()
                    })),
            ),
        )
        .child(
            surface_card("Formatting & Behaviour", None).child(
                v_flex()
                    .p_4()
                    .gap_3()
                    .child(toggle_row(
                        "tog-sizes",
                        "Use formatted file sizes (KB / MB / GB)",
                        shell.state.settings.use_formatted_file_sizes,
                        cx.listener(|this, _, _, cx| {
                            this.state.settings.use_formatted_file_sizes =
                                !this.state.settings.use_formatted_file_sizes;
                            this.state.persist_settings();
                            cx.notify();
                        }),
                    ))
                    .child(toggle_row(
                        "tog-reltimes",
                        "Use relative timestamps",
                        shell.state.settings.use_relative_times,
                        cx.listener(|this, _, _, cx| {
                            this.state.settings.use_relative_times =
                                !this.state.settings.use_relative_times;
                            this.state.persist_settings();
                            cx.notify();
                        }),
                    ))
                    .child(toggle_row(
                        "tog-cache",
                        "Clear temporary cache on close",
                        shell.state.settings.clear_cache_on_close,
                        cx.listener(|this, _, _, cx| {
                            this.state.settings.clear_cache_on_close =
                                !this.state.settings.clear_cache_on_close;
                            this.state.persist_settings();
                            cx.notify();
                        }),
                    )),
            ),
        )
}

fn render_profiles_tab(shell: &ModDeckShell, cx: &mut Context<ModDeckShell>) -> gpui_kit::Div {
    let profiles = shell.state.settings.console_profiles.clone();
    let active_idx = shell.state.active_profile_idx;

    surface_card(
        "Console Profiles",
        Some(format!("{} saved", profiles.len()).into()),
    )
    .child(
        v_flex()
            .p_4()
            .gap_2()
            .children(profiles.into_iter().enumerate().map(|(i, p)| {
                let is_active = active_idx == Some(i);
                let name = p.name.clone().unwrap_or_else(|| "Console".into());
                let host = p.address.clone().unwrap_or_else(|| "—".into());
                let edit_profile = p.clone();
                h_flex()
                    .w_full()
                    .p_3()
                    .rounded_md()
                    .bg(theme::raised())
                    .border_1()
                    .border_color(if is_active {
                        theme::accent()
                    } else {
                        theme::border()
                    })
                    .items_center()
                    .justify_between()
                    .child(
                        v_flex()
                            .gap_0p5()
                            .child(
                                div()
                                    .text_size(px(type_scale::BODY))
                                    .font_weight(FontWeight::SEMIBOLD)
                                    .text_color(theme::text_primary())
                                    .child(name),
                            )
                            .child(
                                div()
                                    .font_family(FONT_MONO)
                                    .text_size(px(type_scale::MICRO))
                                    .text_color(theme::text_muted())
                                    .child(format!(
                                        "{} · {}:{}{}",
                                        platform_full_name(p.platform),
                                        host,
                                        p.port,
                                        if p.goldhen { " · GoldHEN/RPI" } else { "" }
                                    )),
                            ),
                    )
                    .child(
                        h_flex()
                            .gap_2()
                            .child(
                                pill_button(
                                    ("prof-sel", i),
                                    if is_active { "Active" } else { "Use" },
                                    is_active,
                                )
                                .on_click(cx.listener(
                                    move |this, _, _, cx| {
                                        this.state.select_profile(i);
                                        cx.notify();
                                    },
                                )),
                            )
                            .child(pill_button(("prof-edit", i), "Edit", false).on_click(
                                cx.listener(move |this, _, window, cx| {
                                    this.open_dialog(
                                        ActiveDialog::NewProfile {
                                            edit_idx: Some(i),
                                            name: edit_profile
                                                .name
                                                .clone()
                                                .unwrap_or_else(|| "Console".into()),
                                            host: edit_profile.address.clone().unwrap_or_default(),
                                            port: edit_profile.port.to_string(),
                                            username: edit_profile
                                                .username
                                                .clone()
                                                .unwrap_or_else(|| "anonymous".into()),
                                            password: edit_profile
                                                .password
                                                .clone()
                                                .unwrap_or_else(|| "anonymous".into()),
                                            use_default_login: edit_profile.use_default_login,
                                            goldhen: edit_profile.goldhen,
                                            platform: edit_profile.platform,
                                        },
                                        window,
                                        cx,
                                    );
                                }),
                            ))
                            .child(pill_button(("prof-del", i), "Delete", false).on_click(
                                cx.listener(move |this, _, _, cx| {
                                    if i < this.state.settings.console_profiles.len() {
                                        // No confirmation dialog here: adding one requires a
                                        // dedicated `ActiveDialog` variant threaded through the
                                        // modal system, which is not a cheap change. The
                                        // active-profile state is instead re-derived by
                                        // identity (default flag), never by raw index.
                                        let was_active = this.state.active_profile_idx == Some(i);
                                        let was_after =
                                            this.state.active_profile_idx.is_some_and(|a| a > i);
                                        this.state.settings.console_profiles.remove(i);
                                        if was_active {
                                            // The active profile is gone: drop the live
                                            // session (without network I/O) so nothing keeps
                                            // talking to the removed console, then re-select
                                            // by identity.
                                            this.state.session.lock().unwrap().take();
                                            this.state.connection = ConnectionStatus::Disconnected;
                                            this.state.remote_entries.clear();
                                            this.state.remote_status =
                                                "Console profile removed.".into();
                                            this.state.active_profile_idx = None;
                                            let new_idx = this
                                                .state
                                                .settings
                                                .console_profiles
                                                .iter()
                                                .position(|p| p.is_default)
                                                .or(
                                                    if this
                                                        .state
                                                        .settings
                                                        .console_profiles
                                                        .is_empty()
                                                    {
                                                        None
                                                    } else {
                                                        Some(0)
                                                    },
                                                );
                                            if let Some(idx) = new_idx {
                                                this.state.select_profile(idx);
                                            }
                                        } else if was_after {
                                            // Deleting an earlier profile shifted the active
                                            // index down by one.
                                            this.state.active_profile_idx =
                                                this.state.active_profile_idx.map(|a| a - 1);
                                        }
                                        this.state.persist_settings();
                                        cx.notify();
                                    }
                                }),
                            )),
                    )
                    .into_any_element()
            }))
            .child(h_flex().pt_2().child(
                vermilion_button("prof-add-btn", "+ New Console Profile").on_click(cx.listener(
                    |this, _, window, cx| {
                        let plat = this.state.active_platform;
                        let default_port = match plat {
                            moddeck_core::enums::Platform::Xbox360 => "730",
                            moddeck_core::enums::Platform::Ps4 => "2121",
                            moddeck_core::enums::Platform::Ps3 => "21",
                        };
                        this.open_dialog(
                            ActiveDialog::NewProfile {
                                edit_idx: None,
                                name: "My Console".into(),
                                host: "192.168.1.50".into(),
                                port: default_port.into(),
                                username: "anonymous".into(),
                                password: "anonymous".into(),
                                use_default_login: true,
                                goldhen: plat == moddeck_core::enums::Platform::Ps4,
                                platform: plat,
                            },
                            window,
                            cx,
                        );
                    },
                )),
            )),
    )
}

fn render_transfers_tab(shell: &ModDeckShell, cx: &mut Context<ModDeckShell>) -> gpui_kit::Div {
    let s = &shell.state.settings;
    v_flex()
        .gap_4()
        .child(
            surface_card("Install & Backup Rules", None).child(
                v_flex()
                    .p_4()
                    .gap_3()
                    .child(toggle_row(
                        "tog-backup",
                        "Always back up original console files before installing",
                        s.always_backup_game_files,
                        cx.listener(|this, _, _, cx| {
                            this.state.settings.always_backup_game_files =
                                !this.state.settings.always_backup_game_files;
                            this.state.persist_settings();
                            cx.notify();
                        }),
                    ))
                    .child(toggle_row(
                        "tog-cleanup",
                        "Clean up local extracted files after installing",
                        s.clean_up_local_files_after_installing,
                        cx.listener(|this, _, _, cx| {
                            this.state.settings.clean_up_local_files_after_installing =
                                !this.state.settings.clean_up_local_files_after_installing;
                            this.state.persist_settings();
                            cx.notify();
                        }),
                    ))
                    .child(toggle_row(
                        "tog-remember-reg",
                        "Remember selected PS3 game regions",
                        s.remember_game_regions,
                        cx.listener(|this, _, _, cx| {
                            this.state.settings.remember_game_regions =
                                !this.state.settings.remember_game_regions;
                            this.state.persist_settings();
                            cx.notify();
                        }),
                    )),
            ),
        )
        .child(
            surface_card(
                "Local & Console Paths (Editable)",
                Some(format!("App Data: {}", s.path_app_data).into()),
            )
            .child(
                v_flex()
                    .p_4()
                    .gap_3()
                    .child(labeled_input("LOCAL DOWNLOADS FOLDER", &shell.forms.f[0]))
                    .child(labeled_input(
                        "SCREENSHOT UPLOAD ENDPOINT (HTTP POST)",
                        &shell.forms.f[1],
                    ))
                    .child(labeled_input("PS3 BOOT PLUGINS PATH", &shell.forms.f[2]))
                    .child(labeled_input("PS3 PACKAGES PATH", &shell.forms.f[3]))
                    .child(labeled_input("XBOX 360 LAUNCH.INI PATH", &shell.forms.f[4]))
                    .child(labeled_input(
                        "XBOX 360 AURORA FOLDER PATH",
                        &shell.forms.f[5],
                    ))
                    .child(
                        h_flex()
                            .pt_2()
                            .gap_2()
                            .child(vermilion_button("set-save-paths", "Save Paths").on_click(
                                cx.listener(|this, _, _, cx| {
                                    let dl = this.forms.get(0, cx).trim().to_string();
                                    let ep = this.forms.get(1, cx).trim().to_string();
                                    let bp = this.forms.get(2, cx).trim().to_string();
                                    let pkg = this.forms.get(3, cx).trim().to_string();
                                    let ini = this.forms.get(4, cx).trim().to_string();
                                    let aur = this.forms.get(5, cx).trim().to_string();
                                    if !dl.is_empty() {
                                        this.state.settings.path_downloads = dl;
                                    }
                                    this.state.screenshot_upload_endpoint = ep;
                                    if !bp.is_empty() {
                                        this.state.settings.boot_plugins_file_path = bp;
                                    }
                                    if !pkg.is_empty() {
                                        this.state.settings.package_install_path_ps3 = pkg;
                                    }
                                    if !ini.is_empty() {
                                        this.state.settings.launch_ini_file_path = ini;
                                    }
                                    if !aur.is_empty() {
                                        this.state.settings.aurora_folder_path = aur;
                                    }
                                    // Set the success banner first so a
                                    // persistence failure (reported by
                                    // `persist_settings`) replaces it.
                                    this.state.status_banner =
                                        "Saved transfer & console paths.".into();
                                    this.state.persist_settings();
                                    cx.notify();
                                }),
                            ))
                            .child(
                                pill_button("set-reset-paths", "Reset Defaults", false).on_click(
                                    cx.listener(|this, _, window, cx| {
                                        let defaults = SettingsData::default();
                                        this.state.settings.path_downloads =
                                            defaults.path_downloads;
                                        this.state.screenshot_upload_endpoint.clear();
                                        // Take every value from the canonical defaults
                                        // (pinned by `settings_parity`), not hardcoded
                                        // literals that can drift from them.
                                        this.state.settings.boot_plugins_file_path =
                                            defaults.boot_plugins_file_path;
                                        this.state.settings.package_install_path_ps3 =
                                            defaults.package_install_path_ps3;
                                        this.state.settings.launch_ini_file_path =
                                            defaults.launch_ini_file_path;
                                        this.state.settings.aurora_folder_path =
                                            defaults.aurora_folder_path;
                                        this.forms.seed_for_settings(
                                            &this.state.settings,
                                            &this.state.screenshot_upload_endpoint,
                                            window,
                                            cx,
                                        );
                                        // Success banner first so a persistence
                                        // failure (reported by
                                        // `persist_settings`) replaces it.
                                        this.state.status_banner = "Restored default paths.".into();
                                        this.state.persist_settings();
                                        cx.notify();
                                    }),
                                ),
                            ),
                    ),
            ),
        )
}

fn render_integrations_tab(shell: &ModDeckShell, cx: &mut Context<ModDeckShell>) -> gpui_kit::Div {
    let discord_on = shell.state.settings.always_show_presence;
    let discord_ok = shell.state.discord_connected;

    surface_card("Discord Rich Presence & Desktop Integration", None).child(
        v_flex()
            .p_4()
            .gap_3()
            .child(toggle_row(
                "tog-discord",
                "Enable Discord Rich Presence (Linux / macOS / Windows IPC)",
                discord_on,
                cx.listener(|this, _, _, cx| {
                    this.state.settings.always_show_presence =
                        !this.state.settings.always_show_presence;
                    this.state.persist_settings();
                    this.state.sync_discord_presence();
                    cx.notify();
                }),
            ))
            .child(
                h_flex()
                    .gap_2()
                    .items_center()
                    .child(
                        div()
                            .text_size(px(type_scale::CAPTION))
                            .text_color(theme::text_muted())
                            .child("Discord IPC status:"),
                    )
                    .child(badge(
                        if discord_ok {
                            "Connected"
                        } else if discord_on {
                            "Waiting for Discord"
                        } else {
                            "Disabled"
                        },
                        if discord_ok {
                            theme::status_ok()
                        } else {
                            theme::text_muted()
                        },
                    )),
            )
            .child(
                h_flex().pt_2().gap_2().child(
                    pill_button(
                        "install-desktop-btn",
                        "Install Desktop Shortcut / App Integration",
                        false,
                    )
                    .on_click(cx.listener(|this, _, _, cx| {
                        let exe = resolve_install_exec_path();
                        match install_desktop_integration(&exe) {
                            Ok(path) => {
                                this.state.status_banner =
                                    format!("Installed desktop entry: {}", path.display());
                            }
                            Err(err) => {
                                this.state.status_banner = format!("Desktop install failed: {err}");
                            }
                        }
                        cx.notify();
                    })),
                ),
            ),
    )
}

pub fn render_about_page(shell: &ModDeckShell, cx: &mut Context<ModDeckShell>) -> impl IntoElement {
    let version = format!("v{}", env!("CARGO_PKG_VERSION"));
    v_flex()
        .size_full()
        .bg(theme::ground())
        .child(page_header(
            localized_page_title(page_keys::ABOUT),
            version.clone(),
            vec![],
        ))
        .child(
            v_flex()
                .p_6()
                .gap_4()
                .child(
                    surface_card("ModDeck — Native Rust + GPUI Console Mod Manager", Some(version.into()))
                        .child(
                            v_flex()
                                .p_5()
                                .gap_4()
                                .child(
                                    h_flex()
                                        .items_center()
                                        .gap_4()
                                        .child(
                                            svg()
                                                .path("moddeck/mark.svg")
                                                .size(px(48.0))
                                                .text_color(theme::accent()),
                                        )
                                        .child(
                                            v_flex()
                                                .gap_1()
                                                .child(
                                                    div()
                                                        .text_size(px(18.0))
                                                        .font_weight(FontWeight::BOLD)
                                                        .text_color(theme::text_primary())
                                                        .child("ModDeck"),
                                                )
                                                .child(
                                                    div()
                                                        .text_size(px(type_scale::CAPTION))
                                                        .text_color(theme::text_muted())
                                                        .child("Independent native console mod manager for PlayStation 3, PlayStation 4, and Xbox 360."),
                                                ),
                                        ),
                                )
                                .child(
                                    div()
                                        .text_size(px(type_scale::CAPTION))
                                        .text_color(theme::text_muted())
                                        .child("Powered by the ModDeck Database (db.modco.ie)."),
                                )
                                .child(
                                    h_flex()
                                        .gap_2()
                                        .child(
                                            vermilion_button("about-check-updates", "Check for Updates")
                                                .on_click(cx.listener(|this, _, _, cx| {
                                                    this.open_update_dialog(cx);
                                                })),
                                        )
                                        .child(
                                            pill_button("about-website", "modco.ie ↗", false)
                                                .on_click(cx.listener(|_, _, _, _| {
                                                    open_external_url(urls::PROJECT_WEBSITE);
                                                })),
                                        )
                                        .child(
                                            pill_button("about-github", "GitHub Repository ↗", false)
                                                .on_click(cx.listener(|_, _, _, _| {
                                                    open_external_url(urls::MODDECK_REPO);
                                                })),
                                        )
                                        .child(
                                            pill_button("about-easter", "Credits", false).on_click(
                                                cx.listener(|this, _, window, cx| {
                                                    this.open_dialog(ActiveDialog::EasterEgg, window, cx);
                                                }),
                                            ),
                                        ),
                                ),
                        ),
                )
                .child(
                    div()
                        .font_family(FONT_MONO)
                        .text_size(px(type_scale::MONO))
                        .text_color(theme::text_muted())
                        .child(format!("Active language: {}", shell.state.settings.language)),
                ),
        )
}

fn toggle_row<F>(
    id: &'static str,
    label: &'static str,
    checked: bool,
    on_click: F,
) -> gpui_kit::Stateful<gpui_kit::Div>
where
    F: Fn(&gpui_kit::ClickEvent, &mut gpui_kit::Window, &mut gpui_kit::App) + 'static,
{
    h_flex()
        .id(id)
        .w_full()
        .py_1()
        .items_center()
        .justify_between()
        .cursor_pointer()
        .on_click(on_click)
        .child(
            div()
                .text_size(px(type_scale::BODY))
                .text_color(theme::text_primary())
                .child(label),
        )
        .child(
            div()
                .w(px(36.0))
                .h(px(20.0))
                .rounded_full()
                .p_0p5()
                .bg(if checked {
                    theme::accent()
                } else {
                    theme::raised()
                })
                .border_1()
                .border_color(if checked {
                    theme::accent()
                } else {
                    theme::border_emph()
                })
                .child(
                    div()
                        .size(px(14.0))
                        .rounded_full()
                        .ml(if checked { px(16.0) } else { px(0.0) })
                        .bg(if checked {
                            theme::accent_ink()
                        } else {
                            theme::text_muted()
                        }),
                ),
        )
}
