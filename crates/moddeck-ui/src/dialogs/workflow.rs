//! Workflow dialogs with real editable forms, LAN console discovery scan,
//! live streaming TransferDialog, and detached Auto-Updater Apply & Relaunch
//! (Milestones 2, 3, and 4).

use gpui_kit::base::{h_flex, v_flex};
use gpui_kit::{Context, FontWeight, div, prelude::*, px};
use moddeck_core::console_service::TransferStage;
use moddeck_core::enums::{Platform, PlatformType};
use moddeck_core::settings::{ConsoleProfile, CustomItemData, ListItem};
use moddeck_core::urls;

use crate::desktop::{launch_detached_update_script, open_external_url};
use crate::dialogs::modal_frame;
use crate::forms::labeled_input;
use crate::pages::{badge, pill_button, vermilion_button};
use crate::shell::ModDeckShell;
use crate::state::{ActiveDialog, SortOrder, platform_full_name};
use crate::theme::{self, FONT_MONO, type_scale};

pub fn render_workflow_dialog(
    shell: &ModDeckShell,
    cx: &mut Context<ModDeckShell>,
) -> gpui_kit::Div {
    let Some(dialog) = shell.state.active_dialog.clone() else {
        return div();
    };
    let close_btn = pill_button("wf-close", "Close", false)
        .on_click(cx.listener(|this, _, _, cx| {
            this.state.active_dialog = None;
            cx.notify();
        }))
        .into_any_element();

    match dialog {
        ActiveDialog::Transfer {
            title,
            stage,
            message,
            files_done,
            files_total,
            bytes_done,
            bytes_total,
            log_lines,
        } => {
            let pct = match bytes_total {
                Some(tot) if tot > 0 => ((bytes_done * 100) / tot).min(100) as f32,
                _ if files_total > 0 => ((files_done * 100) / files_total).min(100) as f32,
                _ if stage == TransferStage::Completed => 100.0,
                _ => 0.0,
            };
            let is_active = !matches!(
                stage,
                TransferStage::Completed | TransferStage::Cancelled | TransferStage::Failed
            );

            let body = v_flex()
                .gap_3()
                .child(
                    h_flex()
                        .justify_between()
                        .child(
                            div()
                                .text_size(px(type_scale::BODY))
                                .text_color(theme::text_primary())
                                .child(message),
                        )
                        .child(badge(format!("{stage:?}"), theme::accent())),
                )
                .child(
                    div()
                        .w_full()
                        .h(px(8.0))
                        .rounded_full()
                        .bg(theme::recessed())
                        .border_1()
                        .border_color(theme::border())
                        .overflow_hidden()
                        .child(
                            div()
                                .h_full()
                                .w(gpui_kit::relative(pct / 100.0))
                                .bg(theme::accent()),
                        ),
                )
                .child(
                    div()
                        .font_family(FONT_MONO)
                        .text_size(px(type_scale::MONO))
                        .text_color(theme::text_muted())
                        .child(format!(
                            "Files: {files_done}/{files_total} · Bytes: {bytes_done}"
                        )),
                )
                .child(
                    v_flex()
                        .p_3()
                        .rounded_md()
                        .bg(theme::recessed())
                        .border_1()
                        .border_color(theme::border())
                        .gap_1()
                        .children(log_lines.into_iter().rev().take(12).rev().map(|line| {
                            div()
                                .font_family(FONT_MONO)
                                .text_size(px(type_scale::MICRO))
                                .text_color(theme::text_muted())
                                .child(line)
                        })),
                );

            let mut footer = Vec::new();
            if is_active {
                footer.push(
                    pill_button("xfer-cancel", "Cancel Transfer", false)
                        .on_click(cx.listener(|this, _, _, cx| {
                            this.state.cancel_active_transfer();
                            cx.notify();
                        }))
                        .into_any_element(),
                );
            }
            footer.push(close_btn);

            modal_frame(
                format!("Transfer — {title}"),
                Some("Live Streaming FTP / XBDM / PS4 RPI Pipeline".into()),
                620.0,
                body.into_any_element(),
                footer,
                cx,
            )
        }

        ActiveDialog::SetupWizard {
            step,
            scanning,
            discovered,
            scan_status,
        } => {
            let steps_header = h_flex()
                .gap_3()
                .pb_3()
                .border_b_1()
                .border_color(theme::border())
                .child(step_pill("01 Welcome", step == 0))
                .child(step_pill("02 Console Profiles", step == 1))
                .child(step_pill("03 Finish", step == 2));

            let content = match step {
                0 => v_flex()
                    .gap_2()
                    .child(
                        div()
                            .text_size(px(15.0))
                            .font_weight(FontWeight::SEMIBOLD)
                            .text_color(theme::text_primary())
                            .child("Welcome to ModDeck"),
                    )
                    .child(
                        div()
                            .text_size(px(type_scale::BODY))
                            .text_color(theme::text_muted())
                            .child("ModDeck is a native Linux Rust + GPUI mod manager for PlayStation 3 (FTP + webMAN + PS3MAPI), PlayStation 4 (FTP + Remote PKG Installer + USB), and Xbox 360 (XBDM + JRPC2 + STFS)."),
                    ),
                1 => v_flex()
                    .gap_3()
                    .child(
                        div()
                            .text_size(px(15.0))
                            .font_weight(FontWeight::SEMIBOLD)
                            .text_color(theme::text_primary())
                            .child("Discover & Configure Consoles"),
                    )
                    .child(
                        h_flex()
                            .gap_2()
                            .child(
                                vermilion_button(
                                    "wiz-scan",
                                    if scanning { "Scanning LAN..." } else { "Scan LAN Consoles" },
                                )
                                .on_click(cx.listener(|this, _, _, cx| {
                                    this.trigger_lan_scan(cx);
                                })),
                            )
                            .child(
                                pill_button("wiz-new-prof", "+ Add Manually", false).on_click(
                                    cx.listener(|this, _, window, cx| {
                                        let dlg = ActiveDialog::NewProfile {
                                            edit_idx: None,
                                            name: "My Console".into(),
                                            host: "192.168.1.50".into(),
                                            port: "21".into(),
                                            username: "anonymous".into(),
                                            password: String::new(),
                                            use_default_login: true,
                                            goldhen: false,
                                            platform: this.state.active_platform,
                                        };
                                        this.open_dialog(dlg, window, cx);
                                    }),
                                ),
                            ),
                    )
                    .child(
                        div()
                            .font_family(FONT_MONO)
                            .text_size(px(type_scale::MICRO))
                            .text_color(theme::text_muted())
                            .child(scan_status),
                    )
                    .children(discovered.into_iter().enumerate().map(|(i, c)| {
                        let c_add = c.clone();
                        h_flex()
                            .p_2p5()
                            .rounded_md()
                            .bg(theme::raised())
                            .border_1()
                            .border_color(theme::border())
                            .justify_between()
                            .items_center()
                            .child(format!("{} · {}:{} ({})", c.name, c.host, c.port, c.service))
                            .child(pill_button(("wiz-add-c", i), "Add Profile", false).on_click(
                                cx.listener(move |this, _, _, cx| {
                                    this.state.add_discovered_console(&c_add);
                                    this.state.status_banner = format!("Added {}", c_add.name);
                                    cx.notify();
                                }),
                            ))
                    })),
                _ => v_flex()
                    .gap_2()
                    .child(
                        div()
                            .text_size(px(15.0))
                            .font_weight(FontWeight::SEMIBOLD)
                            .text_color(theme::text_primary())
                            .child("All Set!"),
                    )
                    .child(
                        div()
                            .text_size(px(type_scale::BODY))
                            .text_color(theme::text_muted())
                            .child("Click Finish to start browsing the database and managing your consoles."),
                    ),
            };

            let mut footer = Vec::new();
            if step > 0 {
                footer.push(
                    pill_button("wiz-back", "← Back", false)
                        .on_click(cx.listener(move |this, _, _, cx| {
                            if let Some(ActiveDialog::SetupWizard { step, .. }) =
                                this.state.active_dialog.as_mut()
                            {
                                *step = step.saturating_sub(1);
                                cx.notify();
                            }
                        }))
                        .into_any_element(),
                );
            }
            if step < 2 {
                footer.push(
                    vermilion_button("wiz-next", "Next →")
                        .on_click(cx.listener(move |this, _, _, cx| {
                            if let Some(ActiveDialog::SetupWizard { step, .. }) =
                                this.state.active_dialog.as_mut()
                            {
                                *step += 1;
                                cx.notify();
                            }
                        }))
                        .into_any_element(),
                );
            } else {
                footer.push(
                    vermilion_button("wiz-finish", "Finish")
                        .on_click(cx.listener(|this, _, _, cx| {
                            this.state.settings.first_time_use = false;
                            this.state.persist_settings();
                            this.state.active_dialog = None;
                            cx.notify();
                        }))
                        .into_any_element(),
                );
            }

            modal_frame(
                "ModDeck Setup Wizard",
                Some("First-run configuration & LAN console discovery".into()),
                620.0,
                v_flex()
                    .gap_4()
                    .child(steps_header)
                    .child(content)
                    .into_any_element(),
                footer,
                cx,
            )
        }

        ActiveDialog::Connections {
            scanning,
            discovered,
            scan_status,
        } => {
            let profiles = shell.state.settings.console_profiles.clone();
            let active_idx = shell.state.active_profile_idx;
            let connected = shell.state.connection.is_connected();

            let body = v_flex()
                .gap_2()
                .children(profiles.into_iter().enumerate().map(|(i, p)| {
                    let is_active = active_idx == Some(i);
                    let name = p.name.clone().unwrap_or_else(|| "Console".into());
                    let addr = p.address.clone().unwrap_or_else(|| "—".into());
                    let p_edit = p.clone();
                    h_flex()
                        .p_3()
                        .rounded_md()
                        .bg(theme::raised())
                        .border_1()
                        .border_color(if is_active {
                            theme::accent()
                        } else {
                            theme::border()
                        })
                        .justify_between()
                        .items_center()
                        .child(
                            v_flex()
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
                                            addr,
                                            p.port,
                                            if p.goldhen { " · GoldHEN/RPI" } else { "" }
                                        )),
                                ),
                        )
                        .child(
                            h_flex()
                                .gap_2()
                                .child(pill_button(("conn-edit", i), "Edit", false).on_click(
                                    cx.listener(move |this, _, window, cx| {
                                        let dlg = ActiveDialog::NewProfile {
                                            edit_idx: Some(i),
                                            name: p_edit.name.clone().unwrap_or_default(),
                                            host: p_edit.address.clone().unwrap_or_default(),
                                            port: p_edit.port.to_string(),
                                            username: p_edit
                                                .username
                                                .clone()
                                                .unwrap_or_else(|| "anonymous".into()),
                                            password: p_edit.password.clone().unwrap_or_default(),
                                            use_default_login: p_edit.use_default_login,
                                            goldhen: p_edit.goldhen,
                                            platform: p_edit.platform,
                                        };
                                        this.open_dialog(dlg, window, cx);
                                    }),
                                ))
                                .child(
                                    vermilion_button(("conn-go", i), "Connect").on_click(
                                        cx.listener(move |this, _, window, cx| {
                                            this.state.select_profile(i);
                                            this.forms.set_fm_path(
                                                &this.state.remote_cwd,
                                                window,
                                                cx,
                                            );
                                            match this.state.connect_active_profile() {
                                                Ok(ep) => {
                                                    this.state.status_banner =
                                                        format!("Connected: {ep}");
                                                    this.state.active_dialog = None;
                                                }
                                                Err(err) => {
                                                    this.state.connection =
                                                        crate::state::ConnectionStatus::Error(
                                                            err.clone(),
                                                        );
                                                    this.state.status_banner = err;
                                                }
                                            }
                                            cx.notify();
                                        }),
                                    ),
                                ),
                        )
                }))
                .when(!scan_status.is_empty(), |el| {
                    el.child(
                        div()
                            .pt_2()
                            .font_family(FONT_MONO)
                            .text_size(px(type_scale::MICRO))
                            .text_color(theme::accent())
                            .child(scan_status),
                    )
                })
                .children(discovered.into_iter().enumerate().map(|(i, c)| {
                    let c_add = c.clone();
                    h_flex()
                        .p_2p5()
                        .rounded_md()
                        .bg(theme::recessed())
                        .border_1()
                        .border_color(theme::border())
                        .justify_between()
                        .items_center()
                        .child(format!(
                            "Discovered: {} ({}:{} · {})",
                            c.name, c.host, c.port, c.service
                        ))
                        .child(vermilion_button(("conn-add-d", i), "Add & Select").on_click(
                            cx.listener(move |this, _, _, cx| {
                                this.state.add_discovered_console(&c_add);
                                cx.notify();
                            }),
                        ))
                }));

            let mut footer = vec![
                pill_button(
                    "conn-scan-lan",
                    if scanning { "Scanning LAN..." } else { "Scan LAN" },
                    false,
                )
                .on_click(cx.listener(|this, _, _, cx| {
                    this.trigger_lan_scan(cx);
                }))
                .into_any_element(),
                pill_button("conn-new-prof", "+ New Profile", false)
                    .on_click(cx.listener(|this, _, window, cx| {
                        let dlg = ActiveDialog::NewProfile {
                            edit_idx: None,
                            name: "Console".into(),
                            host: "192.168.1.50".into(),
                            port: "21".into(),
                            username: "anonymous".into(),
                            password: String::new(),
                            use_default_login: true,
                            goldhen: false,
                            platform: this.state.active_platform,
                        };
                        this.open_dialog(dlg, window, cx);
                    }))
                    .into_any_element(),
            ];
            if connected {
                footer.push(
                    pill_button("conn-disc", "Disconnect", false)
                        .on_click(cx.listener(|this, _, _, cx| {
                            this.disconnect_console_async(cx);
                            cx.notify();
                        }))
                        .into_any_element(),
                );
            }
            footer.push(close_btn);

            modal_frame(
                "Console Connections",
                Some(shell.state.connection.label().into()),
                640.0,
                body.into_any_element(),
                footer,
                cx,
            )
        }

        ActiveDialog::NewProfile {
            edit_idx,
            use_default_login,
            goldhen,
            platform,
            ..
        } => {
            let body = v_flex()
                .gap_2p5()
                .child(
                    h_flex()
                        .gap_2()
                        .child(
                            pill_button("np-ps3", "PS3 (FTP 21)", platform == Platform::Ps3)
                                .on_click(cx.listener(|this, _, window, cx| {
                                    if let Some(ActiveDialog::NewProfile { platform, .. }) =
                                        this.state.active_dialog.as_mut()
                                    {
                                        *platform = Platform::Ps3;
                                    }
                                    this.forms.set_slot(2, "21", window, cx);
                                    cx.notify();
                                })),
                        )
                        .child(
                            pill_button("np-x360", "Xbox 360 (XBDM 730)", platform == Platform::Xbox360)
                                .on_click(cx.listener(|this, _, window, cx| {
                                    if let Some(ActiveDialog::NewProfile { platform, .. }) =
                                        this.state.active_dialog.as_mut()
                                    {
                                        *platform = Platform::Xbox360;
                                    }
                                    this.forms.set_slot(2, "730", window, cx);
                                    cx.notify();
                                })),
                        )
                        .child(
                            pill_button("np-ps4", "PS4 (FTP 2121 / RPI)", platform == Platform::Ps4)
                                .on_click(cx.listener(|this, _, window, cx| {
                                    if let Some(ActiveDialog::NewProfile {
                                        platform,
                                        goldhen,
                                        ..
                                    }) = this.state.active_dialog.as_mut()
                                    {
                                        *platform = Platform::Ps4;
                                        *goldhen = true;
                                    }
                                    this.forms.set_slot(2, "2121", window, cx);
                                    cx.notify();
                                })),
                        ),
                )
                .child(labeled_input("PROFILE NAME", &shell.forms.f[0]))
                .child(
                    h_flex()
                        .gap_2()
                        .child(div().flex_1().child(labeled_input("CONSOLE IP / HOST", &shell.forms.f[1])))
                        .child(div().w(px(110.0)).child(labeled_input("PORT", &shell.forms.f[2]))),
                )
                .child(
                    h_flex()
                        .gap_2()
                        .child(div().flex_1().child(labeled_input("FTP USERNAME", &shell.forms.f[3])))
                        .child(div().flex_1().child(labeled_input("FTP PASSWORD", &shell.forms.f[4]))),
                )
                .child(
                    h_flex()
                        .gap_2()
                        .child(
                            pill_button(
                                "np-def-login",
                                format!("Anonymous Login: {}", if use_default_login { "ON" } else { "OFF" }),
                                use_default_login,
                            )
                            .on_click(cx.listener(|this, _, _, cx| {
                                if let Some(ActiveDialog::NewProfile {
                                    use_default_login, ..
                                }) = this.state.active_dialog.as_mut()
                                {
                                    *use_default_login = !*use_default_login;
                                    cx.notify();
                                }
                            })),
                        )
                        .when(platform == Platform::Ps4, |el| {
                            el.child(
                                pill_button(
                                    "np-goldhen",
                                    format!("GoldHEN / RPI :12800: {}", if goldhen { "ON" } else { "OFF" }),
                                    goldhen,
                                )
                                .on_click(cx.listener(|this, _, _, cx| {
                                    if let Some(ActiveDialog::NewProfile { goldhen, .. }) =
                                        this.state.active_dialog.as_mut()
                                    {
                                        *goldhen = !*goldhen;
                                        cx.notify();
                                    }
                                })),
                            )
                        }),
                );

            let save_btn = vermilion_button(
                "np-save",
                if edit_idx.is_some() {
                    "Update Profile"
                } else {
                    "Save Profile"
                },
            )
            .on_click(cx.listener(move |this, _, _, cx| {
                let name = this.forms.get(0, cx);
                let host = this.forms.get(1, cx).trim().to_string();
                // Strict port validation: invalid input keeps the dialog open
                // with feedback instead of silently saving a default port.
                let port = match this.forms.get(2, cx).trim().parse::<u16>() {
                    Ok(p) if p != 0 => i32::from(p),
                    _ => {
                        this.state.status_banner =
                            "Invalid port: enter a number between 1 and 65535 (profile not saved)."
                                .into();
                        cx.notify();
                        return;
                    }
                };
                if host.is_empty() {
                    this.state.status_banner =
                        "Console IP/host is required (profile not saved).".into();
                    cx.notify();
                    return;
                }
                let user = this.forms.get(3, cx);
                let pass = this.forms.get(4, cx);
                let pt = match platform {
                    Platform::Ps3 => PlatformType::PlayStation3Slim,
                    Platform::Ps4 => PlatformType::PlayStation4,
                    Platform::Xbox360 => PlatformType::Xbox360Slim,
                };
                if let Some(idx) = edit_idx {
                    // Edit: if the target index vanished while the dialog was
                    // open, report it instead of silently appending a duplicate.
                    match this.state.settings.console_profiles.get_mut(idx) {
                        Some(existing) => {
                            existing.name = Some(if name.trim().is_empty() {
                                "Console".into()
                            } else {
                                name
                            });
                            existing.address = Some(host);
                            existing.port = port;
                            existing.platform = platform;
                            existing.platform_type = pt;
                            existing.username = Some(user);
                            existing.password = Some(pass);
                            existing.use_default_login = use_default_login;
                            existing.goldhen = goldhen;
                            // Re-apply profile-driven state (platform, remote
                            // cwd, presence) only when the edited profile is
                            // the active one: editing a non-active console
                            // must not silently switch the active profile.
                            if this.state.active_profile_idx == Some(idx) {
                                this.state.select_profile(idx);
                            } else {
                                this.state.persist_settings();
                            }
                        }
                        None => {
                            this.state.status_banner =
                                "Profile no longer exists; edit discarded.".into();
                            this.state.active_dialog = None;
                            cx.notify();
                            return;
                        }
                    }
                } else {
                    // Use max(existing ids) + 1: `len() + 1` collides after any
                    // profile deletion (e.g. delete id 1 → len 1 → new id 2
                    // duplicates the remaining Xbox profile).
                    let next_id = this
                        .state
                        .settings
                        .console_profiles
                        .iter()
                        .filter_map(|p| p.id)
                        .max()
                        .unwrap_or(0)
                        + 1;
                    this.state.settings.console_profiles.push(ConsoleProfile {
                        id: Some(next_id),
                        name: Some(if name.trim().is_empty() {
                            "Console".into()
                        } else {
                            name
                        }),
                        platform,
                        platform_type: pt,
                        address: Some(host),
                        port,
                        username: Some(user),
                        password: Some(pass),
                        use_default_login,
                        goldhen,
                        ..Default::default()
                    });
                    let idx = this.state.settings.console_profiles.len() - 1;
                    this.state.select_profile(idx);
                }
                this.state.active_dialog = None;
                cx.notify();
            }))
            .into_any_element();

            modal_frame(
                if edit_idx.is_some() {
                    "Edit Console Profile"
                } else {
                    "New Console Profile"
                },
                Some("PS3 FTP · PS4 FTP/RPI · Xbox 360 XBDM".into()),
                600.0,
                body.into_any_element(),
                vec![save_btn, close_btn],
                cx,
            )
        }

        ActiveDialog::EditLogin { use_default, .. } => {
            let body = v_flex()
                .gap_3()
                .child(labeled_input("USERNAME", &shell.forms.f[0]))
                .child(labeled_input("PASSWORD", &shell.forms.f[1]))
                .child(
                    pill_button(
                        "el-def",
                        format!("Use Default Anonymous Login: {}", if use_default { "ON" } else { "OFF" }),
                        use_default,
                    )
                    .on_click(cx.listener(|this, _, _, cx| {
                        if let Some(ActiveDialog::EditLogin { use_default, .. }) =
                            this.state.active_dialog.as_mut()
                        {
                            *use_default = !*use_default;
                            cx.notify();
                        }
                    })),
                );
            let save_btn = vermilion_button("el-save", "Save Login")
                .on_click(cx.listener(move |this, _, _, cx| {
                    let u = this.forms.get(0, cx);
                    let p = this.forms.get(1, cx);
                    if let Some(idx) = this.state.active_profile_idx
                        && let Some(prof) = this.state.settings.console_profiles.get_mut(idx)
                    {
                        prof.username = Some(u);
                        prof.password = Some(p);
                        prof.use_default_login = use_default;
                        this.state.persist_settings();
                    }
                    this.state.active_dialog = None;
                    cx.notify();
                }))
                .into_any_element();

            modal_frame(
                "Edit Console Login",
                None,
                480.0,
                body.into_any_element(),
                vec![save_btn, close_btn],
                cx,
            )
        }

        ActiveDialog::Update {
            checking,
            release,
            staged_script,
            status,
        } => {
            let body = v_flex()
                .gap_3()
                .child(
                    div()
                        .text_size(px(type_scale::BODY))
                        .text_color(theme::text_primary())
                        .child(status),
                )
                .when_some(release.clone(), |el, r| {
                    el.child(
                        div()
                            .p_3()
                            .rounded_md()
                            .bg(theme::recessed())
                            .border_1()
                            .border_color(theme::border())
                            .font_family(FONT_MONO)
                            .text_size(px(type_scale::MONO))
                            .text_color(theme::text_primary())
                            .child(format!(
                                "Release: {} ({})\nAsset: {}\n\n{}",
                                r.name,
                                r.tag_name,
                                r.asset_name.as_deref().unwrap_or("(source release)"),
                                moddeck_core::database::clean_release_markdown(&r.body)
                            )),
                    )
                });

            let mut footer = Vec::new();
            if let Some(script) = staged_script {
                footer.push(
                    vermilion_button("upd-relaunch", "Apply & Relaunch Now")
                        .on_click(cx.listener(move |this, _, _, cx| {
                            match launch_detached_update_script(&script) {
                                Ok(()) => cx.quit(),
                                Err(e) => {
                                    if let Some(ActiveDialog::Update { status, .. }) =
                                        this.state.active_dialog.as_mut()
                                    {
                                        *status = format!("Failed to launch updater: {e:#}");
                                    }
                                    cx.notify();
                                }
                            }
                        }))
                        .into_any_element(),
                );
            } else if let Some(rel) = release {
                let html_url = rel.html_url.clone();
                footer.push(
                    pill_button("upd-open-gh", "View on GitHub ↗", false)
                        .on_click(cx.listener(move |_, _, _, _| {
                            open_external_url(&html_url);
                        }))
                        .into_any_element(),
                );
                footer.push(
                    vermilion_button("upd-install-now", "Download, Verify SHA-256 & Stage")
                        .on_click(cx.listener(move |this, _, _, cx| {
                            this.stage_available_update(rel.clone(), cx);
                        }))
                        .into_any_element(),
                );
            } else if !checking {
                footer.push(
                    vermilion_button("upd-recheck", "Check Again")
                        .on_click(cx.listener(|this, _, _, cx| {
                            this.open_update_dialog(cx);
                        }))
                        .into_any_element(),
                );
            }
            footer.push(close_btn);

            modal_frame(
                "ModDeck Updates",
                Some("GitHub Releases Auto-Updater (SHA-256 verified)".into()),
                580.0,
                body.into_any_element(),
                footer,
                cx,
            )
        }

        ActiveDialog::SortOptions => {
            let current = shell.state.sort_order;
            let opts = [
                ("Name (A → Z)", SortOrder::NameAsc),
                ("Name (Z → A)", SortOrder::NameDesc),
                ("Category (A → Z)", SortOrder::CategoryAsc),
                ("Author (A → Z)", SortOrder::AuthorAsc),
            ];
            let body = v_flex().gap_2().children(opts.into_iter().enumerate().map(
                |(i, (label, ord))| {
                    pill_button(("sort-opt", i), label, current == ord).on_click(cx.listener(
                        move |this, _, _, cx| {
                            this.state.sort_order = ord;
                            this.state.active_dialog = None;
                            cx.notify();
                        },
                    ))
                },
            ));
            modal_frame(
                "Sort Library",
                None,
                400.0,
                body.into_any_element(),
                vec![close_btn],
                cx,
            )
        }

        ActiveDialog::NewCustomMod { .. } => {
            let body = v_flex()
                .gap_2p5()
                .child(labeled_input("MOD NAME", &shell.forms.f[0]))
                .child(
                    h_flex()
                        .gap_2()
                        .child(div().flex_1().child(labeled_input("CATEGORY", &shell.forms.f[1])))
                        .child(div().w(px(120.0)).child(labeled_input("VERSION", &shell.forms.f[2]))),
                )
                .child(labeled_input("DESCRIPTION", &shell.forms.f[3]))
                .child(labeled_input("LOCAL FILE PATH (OPTIONAL)", &shell.forms.f[4]));
            let save = vermilion_button("ncm-save", "Add Custom Mod")
                .on_click(cx.listener(|this, _, _, cx| {
                    let name = this.forms.get(0, cx);
                    let category = this.forms.get(1, cx);
                    let version = this.forms.get(2, cx);
                    let description = this.forms.get(3, cx);
                    let file_path = this.forms.get(4, cx);
                    let next_id = this.state.settings.custom_mods.len() as i64 + 1;
                    let mut files = Vec::new();
                    if !file_path.trim().is_empty() {
                        let fname = std::path::Path::new(&file_path)
                            .file_name()
                            .and_then(|n| n.to_str())
                            .unwrap_or("mod.bin")
                            .to_string();
                        files.push(ListItem {
                            name: Some(fname),
                            value: Some(file_path),
                        });
                    }
                    this.state.settings.custom_mods.push(CustomItemData {
                        id: next_id,
                        platform: this.state.active_platform,
                        name: Some(if name.trim().is_empty() {
                            format!("Custom Mod #{next_id}")
                        } else {
                            name
                        }),
                        category: Some(if category.trim().is_empty() {
                            "Custom".into()
                        } else {
                            category
                        }),
                        version: Some(if version.trim().is_empty() {
                            "1.0".into()
                        } else {
                            version
                        }),
                        description: Some(description),
                        files,
                        ..Default::default()
                    });
                    this.state.persist_settings();
                    this.state.active_dialog = None;
                    cx.notify();
                }))
                .into_any_element();
            modal_frame(
                "Add Custom Mod",
                None,
                560.0,
                body.into_any_element(),
                vec![save, close_btn],
                cx,
            )
        }

        ActiveDialog::DataView { title, entries } => modal_frame(
            title,
            None,
            520.0,
            v_flex()
                .gap_2()
                .children(entries.into_iter().map(|(k, v)| {
                    h_flex()
                        .justify_between()
                        .py_1()
                        .border_b_1()
                        .border_color(theme::border())
                        .child(div().text_color(theme::text_muted()).child(k))
                        .child(div().font_family(FONT_MONO).child(v))
                }))
                .into_any_element(),
            vec![close_btn],
            cx,
        ),

        ActiveDialog::ListView { title, items } => modal_frame(
            title,
            None,
            460.0,
            v_flex()
                .gap_1()
                .children(items.into_iter().map(|it| {
                    div()
                        .p_2()
                        .rounded_sm()
                        .bg(theme::raised())
                        .font_family(FONT_MONO)
                        .child(it)
                }))
                .into_any_element(),
            vec![close_btn],
            cx,
        ),

        ActiveDialog::BackupFile => modal_frame(
            "Backup File",
            None,
            480.0,
            div()
                .text_size(px(type_scale::BODY))
                .text_color(theme::text_muted())
                .child("Automatic pre-install backups are enabled in Settings → Transfers & Paths.")
                .into_any_element(),
            vec![close_btn],
            cx,
        ),

        ActiveDialog::ReportIssue => modal_frame(
            "Report an Issue",
            Some("Opens external browser".into()),
            480.0,
            div()
                .text_size(px(type_scale::BODY))
                .text_color(theme::text_muted())
                .child("Report ModDeck bugs or database entry issues on the ModDeck GitHub issue tracker.")
                .into_any_element(),
            vec![
                vermilion_button("ri-open", "Open Issue Tracker ↗")
                    .on_click(cx.listener(|_, _, _, _| {
                        open_external_url(urls::MODDECK_REPO);
                    }))
                    .into_any_element(),
                close_btn,
            ],
            cx,
        ),

        ActiveDialog::RequestMods => modal_frame(
            "Request Mods",
            Some("ModDeck GitHub Issues".into()),
            480.0,
            div()
                .text_size(px(type_scale::BODY))
                .text_color(theme::text_muted())
                .child("Request or submit new console mods and trainers on the ModDeck GitHub repository.")
                .into_any_element(),
            vec![
                vermilion_button("rm-open", "Open Issue Tracker ↗")
                    .on_click(cx.listener(|_, _, _, _| {
                        open_external_url(urls::REQUEST_FORM);
                    }))
                    .into_any_element(),
                close_btn,
            ],
            cx,
        ),

        ActiveDialog::PackagesFaq => modal_frame(
            "PKG Store FAQ",
            Some("PS3 & PS4 Package Installation Guide".into()),
            540.0,
            div()
                .text_size(px(type_scale::BODY))
                .text_color(theme::text_muted())
                .child("PS3 packages install to /dev_hdd0/packages/ (RAP licenses to /dev_hdd0/exdata/). PS4 packages install directly over LAN via Remote Package Installer / GoldHEN (:12800) or copy to USB.")
                .into_any_element(),
            vec![close_btn],
            cx,
        ),

        ActiveDialog::EasterEgg => modal_frame(
            "ModDeck Credits",
            Some("Built with Rust + GPUI".into()),
            460.0,
            div()
                .text_size(px(type_scale::BODY))
                .text_color(theme::text_muted())
                .child("ModDeck — native cross-platform console mod manager (modco.ie / db.modco.ie). Matte carbon + Signal Vermilion (#ff5a26).")
                .into_any_element(),
            vec![close_btn],
            cx,
        ),

        ActiveDialog::CrashReport { log_excerpt } => modal_frame(
            "Crash Report",
            Some("~/.config/ModDeck/Logs".into()),
            560.0,
            div()
                .p_3()
                .rounded_md()
                .bg(theme::recessed())
                .font_family(FONT_MONO)
                .text_size(px(type_scale::MONO))
                .child(log_excerpt)
                .into_any_element(),
            vec![close_btn],
            cx,
        ),

        _ => div(),
    }
}

fn step_pill(label: &'static str, active: bool) -> gpui_kit::Div {
    div()
        .px_2p5()
        .py_1()
        .rounded_sm()
        .bg(if active {
            theme::accent()
        } else {
            theme::raised()
        })
        .font_family(FONT_MONO)
        .text_size(px(type_scale::MICRO))
        .font_weight(FontWeight::SEMIBOLD)
        .text_color(if active {
            theme::accent_ink()
        } else {
            theme::text_muted()
        })
        .child(label)
}
