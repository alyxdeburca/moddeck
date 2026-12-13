//! Workflow dialogs: TransferDialog, SetupWizardDialog (3-step), ConnectionsDialog,
//! NewProfileDialog, EditLoginDialog, UpdateDialog, SortOptionsDialog, DataView,
//! ListView, BackupFile, ReportIssue, RequestMods, PackagesFaq, EasterEgg,
//! CrashReport, NewCustomMod (PLAN.md §10.3 / Phase 6 & 8).

use gpui_kit::base::{h_flex, v_flex};
use gpui_kit::{Context, FontWeight, div, prelude::*, px};
use moddeck_core::console_service::TransferStage;
use moddeck_core::enums::{Platform, PlatformType};
use moddeck_core::settings::{ConsoleProfile, CustomItemData};
use moddeck_core::urls;

use crate::desktop::open_external_url;
use crate::dialogs::modal_frame;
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
                        .children(log_lines.into_iter().map(|line| {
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
                Some("FTP / XBDM Transfer Pipeline".into()),
                600.0,
                body.into_any_element(),
                footer,
                cx,
            )
        }

        ActiveDialog::SetupWizard { step } => {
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
                            .child("ModDeck is a native Linux Rust + GPUI mod manager for PlayStation 3 (FTP + webMAN + PS3MAPI), PlayStation 4 (FTP + USB), and Xbox 360 (XBDM + JRPC2 + STFS)."),
                    ),
                1 => v_flex()
                    .gap_2()
                    .child(
                        div()
                            .text_size(px(15.0))
                            .font_weight(FontWeight::SEMIBOLD)
                            .text_color(theme::text_primary())
                            .child("Console Profiles"),
                    )
                    .child(
                        div()
                            .text_size(px(type_scale::BODY))
                            .text_color(theme::text_muted())
                            .child(format!(
                                "You currently have {} console profile(s) configured. Manage IPs and credentials anytime from Profiles or Settings.",
                                shell.state.settings.console_profiles.len()
                            )),
                    ),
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
                            this.state.active_dialog =
                                Some(ActiveDialog::SetupWizard { step: step - 1 });
                            cx.notify();
                        }))
                        .into_any_element(),
                );
            }
            if step < 2 {
                footer.push(
                    vermilion_button("wiz-next", "Next →")
                        .on_click(cx.listener(move |this, _, _, cx| {
                            this.state.active_dialog =
                                Some(ActiveDialog::SetupWizard { step: step + 1 });
                            cx.notify();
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
                Some("First-run configuration".into()),
                600.0,
                v_flex()
                    .gap_4()
                    .child(steps_header)
                    .child(content)
                    .into_any_element(),
                footer,
                cx,
            )
        }

        ActiveDialog::Connections => {
            let profiles = shell.state.settings.console_profiles.clone();
            let active_idx = shell.state.active_profile_idx;
            let connected = shell.state.connection.is_connected();

            let body = v_flex()
                .gap_2()
                .children(profiles.into_iter().enumerate().map(|(i, p)| {
                    let is_active = active_idx == Some(i);
                    let name = p.name.clone().unwrap_or_else(|| "Console".into());
                    let addr = p.address.clone().unwrap_or_else(|| "—".into());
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
                                            "{} · {}:{}",
                                            platform_full_name(p.platform),
                                            addr,
                                            p.port
                                        )),
                                ),
                        )
                        .child(
                            h_flex().gap_2().child(
                                vermilion_button(("conn-go", i), "Connect").on_click(
                                    cx.listener(move |this, _, _, cx| {
                                        this.state.select_profile(i);
                                        match this.state.connect_active_profile() {
                                            Ok(ep) => {
                                                this.state.status_banner = format!("Connected: {ep}");
                                                this.state.active_dialog = None;
                                            }
                                            Err(err) => {
                                                this.state.connection =
                                                    crate::state::ConnectionStatus::Error(err.clone());
                                                this.state.status_banner = err;
                                            }
                                        }
                                        cx.notify();
                                    }),
                                ),
                            ),
                        )
                }));

            let mut footer = vec![
                pill_button("conn-new-prof", "+ New Profile", false)
                    .on_click(cx.listener(|this, _, _, cx| {
                        this.state.active_dialog = Some(ActiveDialog::NewProfile {
                            name: "Console".into(),
                            host: "192.168.1.50".into(),
                            port: "21".into(),
                            platform: this.state.active_platform,
                        });
                        cx.notify();
                    }))
                    .into_any_element(),
            ];
            if connected {
                footer.push(
                    pill_button("conn-disc", "Disconnect", false)
                        .on_click(cx.listener(|this, _, _, cx| {
                            this.state.disconnect_console();
                            cx.notify();
                        }))
                        .into_any_element(),
                );
            }
            footer.push(close_btn);

            modal_frame(
                "Console Connections",
                Some(shell.state.connection.label().into()),
                580.0,
                body.into_any_element(),
                footer,
                cx,
            )
        }

        ActiveDialog::NewProfile {
            name,
            host,
            port,
            platform,
        } => {
            let body = v_flex()
                .gap_3()
                .child(
                    h_flex()
                        .gap_2()
                        .child(
                            pill_button("np-ps3", "PlayStation 3 (FTP 21)", platform == Platform::Ps3)
                                .on_click(cx.listener(|this, _, _, cx| {
                                    if let Some(ActiveDialog::NewProfile { platform, port, .. }) =
                                        this.state.active_dialog.as_mut()
                                    {
                                        *platform = Platform::Ps3;
                                        *port = "21".into();
                                        cx.notify();
                                    }
                                })),
                        )
                        .child(
                            pill_button("np-x360", "Xbox 360 (XBDM 731)", platform == Platform::Xbox360)
                                .on_click(cx.listener(|this, _, _, cx| {
                                    if let Some(ActiveDialog::NewProfile { platform, port, .. }) =
                                        this.state.active_dialog.as_mut()
                                    {
                                        *platform = Platform::Xbox360;
                                        *port = "731".into();
                                        cx.notify();
                                    }
                                })),
                        )
                        .child(
                            pill_button("np-ps4", "PlayStation 4 (FTP 2121)", platform == Platform::Ps4)
                                .on_click(cx.listener(|this, _, _, cx| {
                                    if let Some(ActiveDialog::NewProfile { platform, port, .. }) =
                                        this.state.active_dialog.as_mut()
                                    {
                                        *platform = Platform::Ps4;
                                        *port = "2121".into();
                                        cx.notify();
                                    }
                                })),
                        ),
                )
                .child(
                    div()
                        .p_3()
                        .rounded_md()
                        .bg(theme::recessed())
                        .font_family(FONT_MONO)
                        .text_size(px(type_scale::MONO))
                        .text_color(theme::text_primary())
                        .child(format!(
                            "Name: {name}\nHost: {host}:{port}\nPlatform: {}",
                            platform_full_name(platform)
                        )),
                );

            let save_btn = vermilion_button("np-save", "Save Profile")
                .on_click(cx.listener(move |this, _, _, cx| {
                    let parsed_port = port.parse::<i32>().unwrap_or(21);
                    let pt = match platform {
                        Platform::Ps3 => PlatformType::PlayStation3Slim,
                        Platform::Ps4 => PlatformType::PlayStation4,
                        Platform::Xbox360 => PlatformType::Xbox360Slim,
                    };
                    let next_id = this.state.settings.console_profiles.len() as i64 + 1;
                    this.state.settings.console_profiles.push(ConsoleProfile {
                        id: Some(next_id),
                        name: Some(name.clone()),
                        platform,
                        platform_type: pt,
                        address: Some(host.clone()),
                        port: parsed_port,
                        ..Default::default()
                    });
                    let idx = this.state.settings.console_profiles.len() - 1;
                    this.state.select_profile(idx);
                    this.state.active_dialog = None;
                    cx.notify();
                }))
                .into_any_element();

            modal_frame(
                "New Console Profile",
                Some("PS3 FTP · PS4 FTP · Xbox 360 XBDM".into()),
                580.0,
                body.into_any_element(),
                vec![save_btn, close_btn],
                cx,
            )
        }

        ActiveDialog::Update {
            checking,
            release,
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
            if let Some(rel) = release {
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

        ActiveDialog::NewCustomMod {
            name,
            category,
            version,
            description,
            file_path,
        } => {
            let body = div()
                .p_3()
                .rounded_md()
                .bg(theme::recessed())
                .font_family(FONT_MONO)
                .text_size(px(type_scale::MONO))
                .child(format!(
                    "Name: {}\nCategory: {category}\nVersion: {version}\nFile: {}",
                    if name.is_empty() { "Custom Mod" } else { &name },
                    if file_path.is_empty() { "(optional)" } else { &file_path }
                ));
            let save = vermilion_button("ncm-save", "Add Custom Mod")
                .on_click(cx.listener(move |this, _, _, cx| {
                    let next_id = this.state.settings.custom_mods.len() as i64 + 1;
                    this.state.settings.custom_mods.push(CustomItemData {
                        id: next_id,
                        platform: this.state.active_platform,
                        name: Some(if name.is_empty() {
                            format!("Custom Mod #{next_id}")
                        } else {
                            name.clone()
                        }),
                        category: Some(category.clone()),
                        version: Some(version.clone()),
                        description: Some(description.clone()),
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
                500.0,
                body.into_any_element(),
                vec![save, close_btn],
                cx,
            )
        }

        ActiveDialog::EditLogin {
            username,
            use_default,
            ..
        } => modal_frame(
            "Edit Console Login",
            None,
            460.0,
            div()
                .text_size(px(type_scale::BODY))
                .text_color(theme::text_primary())
                .child(format!(
                    "Username: {username} · Use Default Anonymous Login: {use_default}"
                ))
                .into_any_element(),
            vec![close_btn],
            cx,
        ),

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
                .child("Report ModDeck bugs on GitHub or database entry issues via the Arisen Studio report form.")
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
            Some("db.arisen.studio submission form".into()),
            480.0,
            div()
                .text_size(px(type_scale::BODY))
                .text_color(theme::text_muted())
                .child("Submit new console mods or trainers to the Arisen Studio database in your browser.")
                .into_any_element(),
            vec![
                vermilion_button("rm-open", "Open Submit Form ↗")
                    .on_click(cx.listener(|_, _, _, _| {
                        open_external_url(urls::FORM_SUBMIT_MODS);
                    }))
                    .into_any_element(),
                close_btn,
            ],
            cx,
        ),

        ActiveDialog::PackagesFaq => modal_frame(
            "PKG Store FAQ",
            Some("PS3 Package Installation Guide".into()),
            540.0,
            div()
                .text_size(px(type_scale::BODY))
                .text_color(theme::text_muted())
                .child("Packages install to /dev_hdd0/packages/ on PS3 and can be installed from XMB → Package Manager → Standard. RAP licenses (when listed) go to /dev_hdd0/exdata/.")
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
                .child("ModDeck — native Linux console mod manager. Matte carbon + Signal Vermilion (#ff5a26). Attribution to Arisen Studio (ohhsodead/arisen-studio) for the database and lineage.")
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
