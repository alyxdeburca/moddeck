//! Downloads, Installed Files, and Console File Manager pages (PLAN.md §10.3 / Phase 5).
//!
//! File Manager is backed live by [`ConsoleFileService`] across PS3 FTP, PS4 FTP,
//! and native Xbox 360 XBDM.

use std::path::Path;

use gpui_kit::base::{h_flex, v_flex};
use gpui_kit::{Context, FontWeight, div, prelude::*, px};
use moddeck_core::enums::Platform;

use crate::desktop::open_local_folder;
use crate::pages::{badge, page_header, pill_button, vermilion_button};
use crate::shell::ModDeckShell;
use crate::state::{ActiveDialog, LiveConsoleSession, platform_short_name};
use crate::theme::{self, FONT_MONO, layout, type_scale};

pub fn render_downloads_page(
    shell: &ModDeckShell,
    cx: &mut Context<ModDeckShell>,
) -> impl IntoElement {
    let items = shell.state.settings.downloaded_mods.clone();
    let count = items.len();
    let downloads_dir = shell.state.settings.path_downloads.clone();

    let actions = vec![
        pill_button("dl-open-folder", "Open Downloads Folder", false)
            .on_click(cx.listener(move |_, _, _, _| {
                open_local_folder(Path::new(&downloads_dir));
            }))
            .into_any_element(),
        pill_button("dl-delete-all", "Clear All", false)
            .on_click(cx.listener(|this, _, _, cx| {
                this.state.settings.downloaded_mods.clear();
                this.state.persist_settings();
                this.state.status_banner = "Cleared downloads history.".into();
                cx.notify();
            }))
            .into_any_element(),
    ];

    let body = if items.is_empty() {
        v_flex()
            .flex_1()
            .items_center()
            .justify_center()
            .child(
                div()
                    .text_size(px(type_scale::BODY))
                    .text_color(theme::text_muted())
                    .child("No local downloads yet. Download any mod from the Library."),
            )
            .into_any_element()
    } else {
        v_flex()
            .id("downloads-scroll")
            .flex_1()
            .min_h_0()
            .overflow_y_scroll()
            .children(items.into_iter().enumerate().map(|(i, item)| {
                let path_str = item.file_path.clone().unwrap_or_default();
                let exists = !path_str.is_empty() && Path::new(&path_str).exists();
                let status_badge = if exists {
                    badge("On Disk", theme::status_ok())
                } else {
                    badge("Missing", theme::status_warn())
                };
                h_flex()
                    .id(("dl-row", i))
                    .h(px(layout::TABLE_ROW_PX))
                    .w_full()
                    .px_5()
                    .gap_3()
                    .border_b_1()
                    .border_color(theme::border())
                    .items_center()
                    .child(
                        div()
                            .flex_1()
                            .min_w_0()
                            .text_size(px(type_scale::BODY))
                            .text_color(theme::text_primary())
                            .child(item.download_file.name),
                    )
                    .child(
                        div()
                            .w(px(90.0))
                            .font_family(FONT_MONO)
                            .text_size(px(type_scale::MONO))
                            .text_color(theme::text_muted())
                            .child(platform_short_name(item.platform)),
                    )
                    .child(status_badge)
                    .child(
                        pill_button(("dl-rm", i), "Remove", false).on_click(cx.listener(
                            move |this, _, _, cx| {
                                if i < this.state.settings.downloaded_mods.len() {
                                    this.state.settings.downloaded_mods.remove(i);
                                    this.state.persist_settings();
                                    cx.notify();
                                }
                            },
                        )),
                    )
                    .into_any_element()
            }))
            .into_any_element()
    };

    v_flex()
        .size_full()
        .bg(theme::ground())
        .child(page_header(
            "Downloads",
            format!("{count} recorded"),
            actions,
        ))
        .child(body)
}

pub fn render_installed_files_page(
    shell: &ModDeckShell,
    cx: &mut Context<ModDeckShell>,
) -> impl IntoElement {
    let installed = shell
        .state
        .active_profile()
        .map(|p| p.installed_mods.clone())
        .unwrap_or_default();
    let count = installed.len();

    let body =
        if installed.is_empty() {
            v_flex()
                .flex_1()
                .items_center()
                .justify_center()
                .child(
                    div()
                        .text_size(px(type_scale::BODY))
                        .text_color(theme::text_muted())
                        .child("No mods recorded as installed on the active console profile."),
                )
                .into_any_element()
        } else {
            v_flex()
                .id("installed-scroll")
                .flex_1()
                .min_h_0()
                .overflow_y_scroll()
                .children(installed.into_iter().enumerate().map(|(i, m)| {
                    let name = m
                        .name
                        .clone()
                        .unwrap_or_else(|| format!("Mod #{}", m.mod_id));
                    let date = m.date_installed.clone().unwrap_or_else(|| "—".into());
                    h_flex()
                        .id(("inst-row", i))
                        .h(px(layout::TABLE_ROW_PX))
                        .w_full()
                        .px_5()
                        .gap_3()
                        .border_b_1()
                        .border_color(theme::border())
                        .items_center()
                        .child(
                            div()
                                .flex_1()
                                .min_w_0()
                                .text_size(px(type_scale::BODY))
                                .text_color(theme::text_primary())
                                .child(name),
                        )
                        .child(
                            div()
                                .w(px(110.0))
                                .font_family(FONT_MONO)
                                .text_size(px(type_scale::MONO))
                                .text_color(theme::text_muted())
                                .child(format!("{} files", m.total_files)),
                        )
                        .child(
                            div()
                                .w(px(130.0))
                                .font_family(FONT_MONO)
                                .text_size(px(type_scale::MONO))
                                .text_color(theme::text_muted())
                                .child(date),
                        )
                        .child(pill_button(("inst-rm", i), "Uninstall", false).on_click(
                            cx.listener(move |this, _, _, cx| {
                                if let Some(idx) = this.state.active_profile_idx
                                    && let Some(profile) =
                                        this.state.settings.console_profiles.get_mut(idx)
                                    && i < profile.installed_mods.len()
                                {
                                    profile.installed_mods.remove(i);
                                    this.state.persist_settings();
                                    this.state.status_banner =
                                        "Removed installed mod record.".into();
                                    cx.notify();
                                }
                            }),
                        ))
                        .into_any_element()
                }))
                .into_any_element()
        };

    v_flex()
        .size_full()
        .bg(theme::ground())
        .child(page_header(
            "Installed Files",
            format!("{count} installed"),
            vec![],
        ))
        .child(body)
}

pub fn render_file_manager_page(
    shell: &ModDeckShell,
    cx: &mut Context<ModDeckShell>,
) -> impl IntoElement {
    let cwd = shell.state.remote_cwd.clone();
    let connected = shell.state.connection.is_connected();
    let entries = shell.state.remote_entries.clone();
    let status = shell.state.remote_status.clone();
    let plat = shell.state.active_platform;

    let mut actions = vec![
        pill_button("fm-up", "↑ Parent", false)
            .on_click(cx.listener(move |this, _, _, cx| {
                this.state.remote_cwd = parent_console_path(&this.state.remote_cwd, plat);
                this.state.refresh_remote_dir();
                cx.notify();
            }))
            .into_any_element(),
        pill_button("fm-refresh", "Refresh", false)
            .on_click(cx.listener(|this, _, _, cx| {
                this.state.refresh_remote_dir();
                cx.notify();
            }))
            .into_any_element(),
    ];

    if !connected {
        actions.push(
            vermilion_button("fm-connect", "Connect Console")
                .on_click(cx.listener(|this, _, _, cx| {
                    this.state.active_dialog = Some(ActiveDialog::Connections);
                    cx.notify();
                }))
                .into_any_element(),
        );
    }

    let body = if !connected {
        v_flex()
            .flex_1()
            .items_center()
            .justify_center()
            .gap_3()
            .child(
                div()
                    .text_size(px(type_scale::BODY))
                    .text_color(theme::text_muted())
                    .child("Connect to a PS3 (FTP), PS4 (FTP), or Xbox 360 (XBDM) console to browse and manage files."),
            )
            .child(
                vermilion_button("fm-connect-body", "Open Console Connections").on_click(
                    cx.listener(|this, _, _, cx| {
                        this.state.active_dialog = Some(ActiveDialog::Connections);
                        cx.notify();
                    }),
                ),
            )
            .into_any_element()
    } else {
        v_flex()
            .id("fm-scroll")
            .flex_1()
            .min_h_0()
            .overflow_y_scroll()
            .children(entries.into_iter().enumerate().map(|(i, entry)| {
                let full_path = entry.full_path.clone();
                let is_dir = entry.is_dir;
                let del_path = entry.full_path.clone();
                h_flex()
                    .id(("fm-row", i))
                    .h(px(layout::TABLE_ROW_PX))
                    .w_full()
                    .px_5()
                    .gap_3()
                    .border_b_1()
                    .border_color(theme::border())
                    .hover(|s| s.bg(theme::raised()))
                    .items_center()
                    .cursor_pointer()
                    .on_click(cx.listener(move |this, _, _, cx| {
                        if is_dir {
                            this.state.remote_cwd = full_path.clone();
                            this.state.refresh_remote_dir();
                            cx.notify();
                        }
                    }))
                    .child(badge(
                        if is_dir { "DIR" } else { "FILE" },
                        if is_dir {
                            theme::accent()
                        } else {
                            theme::text_muted()
                        },
                    ))
                    .child(
                        div()
                            .flex_1()
                            .min_w_0()
                            .font_family(FONT_MONO)
                            .text_size(px(type_scale::BODY))
                            .font_weight(if is_dir {
                                FontWeight::SEMIBOLD
                            } else {
                                FontWeight::NORMAL
                            })
                            .text_color(theme::text_primary())
                            .child(entry.name),
                    )
                    .child(
                        div()
                            .w(px(100.0))
                            .font_family(FONT_MONO)
                            .text_size(px(type_scale::MONO))
                            .text_color(theme::text_muted())
                            .child(if is_dir {
                                "—".to_string()
                            } else {
                                format!("{} B", entry.size)
                            }),
                    )
                    .child(
                        pill_button(("fm-del", i), "Delete", false).on_click(cx.listener(
                            move |this, _, _, cx| {
                                use moddeck_core::console_service::ConsoleFileService;
                                let res = {
                                    let mut guard = this.state.session.lock().unwrap();
                                    match guard.as_mut() {
                                        Some(LiveConsoleSession::Ps3 { ftp, .. })
                                        | Some(LiveConsoleSession::Ps4 { ftp }) => {
                                            if is_dir {
                                                ftp.delete_dir(&del_path)
                                            } else {
                                                ftp.delete_file(&del_path)
                                            }
                                        }
                                        Some(LiveConsoleSession::Xbox360 { xbdm }) => {
                                            if is_dir {
                                                xbdm.delete_dir(&del_path)
                                            } else {
                                                xbdm.delete_file(&del_path)
                                            }
                                        }
                                        None => Err(anyhow::anyhow!("not connected")),
                                    }
                                };
                                match res {
                                    Ok(()) => this.state.refresh_remote_dir(),
                                    Err(e) => {
                                        this.state.remote_status = format!("Delete failed: {e}")
                                    }
                                }
                                cx.notify();
                            },
                        )),
                    )
                    .into_any_element()
            }))
            .into_any_element()
    };

    v_flex()
        .size_full()
        .bg(theme::ground())
        .child(page_header(
            "File Manager",
            format!("{cwd} · {status}"),
            actions,
        ))
        .child(body)
}

fn parent_console_path(path: &str, platform: Platform) -> String {
    match platform {
        Platform::Xbox360 => {
            let trimmed = path.trim_end_matches('\\');
            match trimmed.rsplit_once('\\') {
                Some((parent, _)) if parent.ends_with(':') => format!("{parent}\\"),
                Some((parent, _)) => parent.to_string(),
                None => r"Hdd1:\".to_string(),
            }
        }
        Platform::Ps3 | Platform::Ps4 => {
            let trimmed = path.trim_end_matches('/');
            match trimmed.rsplit_once('/') {
                Some(("", _)) | None => "/".to_string(),
                Some((parent, _)) => parent.to_string(),
            }
        }
    }
}
