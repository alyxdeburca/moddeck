//! All 12 Detail Modals + Live PS3MAPI Cheats Apply + Live Sony CDN Game Updates
//! Finder on shared [`modal_frame`] (PLAN.md §10.3 / Phase 4 + Milestone 2).

use gpui_kit::base::{h_flex, v_flex};
use gpui_kit::{Context, FontWeight, div, prelude::*, px};
use moddeck_consoles::ps3::webman::{fetch_ps3_game_cheats, fetch_ps3_game_updates};
use moddeck_core::urls;

use crate::desktop::open_external_url;
use crate::dialogs::modal_frame;
use crate::forms::labeled_input;
use crate::pages::{badge, pill_button, vermilion_button};
use crate::shell::ModDeckShell;
use crate::state::{ActiveDialog, CONSOLE_BUSY, DetailPayload, LiveConsoleSession};
use crate::theme::{self, FONT_MONO, type_scale};

struct DetailProjection {
    title: String,
    subtitle: String,
    description: String,
    files: Vec<(String, String, Vec<String>)>,
    cheat_file: Option<String>,
    custom_mod_id: Option<i64>,
}

pub fn render_detail_dialog(shell: &ModDeckShell, cx: &mut Context<ModDeckShell>) -> gpui_kit::Div {
    let Some(ActiveDialog::Detail {
        payload,
        active_tab,
        selected_file_idx,
        cheats,
        processes,
        selected_pid,
        status_note,
    }) = shell.state.active_dialog.clone()
    else {
        return div();
    };

    let DetailProjection {
        title,
        subtitle,
        description,
        files: files_list,
        cheat_file,
        custom_mod_id,
    } = match &payload {
        DetailPayload::ModItem { item, .. } => DetailProjection {
            title: item.name.clone(),
            subtitle: format!(
                "{} · v{} · {} · {}",
                item.category_id,
                item.version.as_deref().unwrap_or("—"),
                item.region,
                item.created_by
            ),
            description: item
                .description
                .clone()
                .filter(|s| !s.trim().is_empty())
                .unwrap_or_else(|| "No description provided.".into()),
            files: item
                .download_files
                .iter()
                .map(|f| (f.name.clone(), f.url.clone(), f.install_paths.clone()))
                .collect(),
            cheat_file: None,
            custom_mod_id: None,
        },
        DetailPayload::Package(p) => DetailProjection {
            title: p.name.clone().unwrap_or_else(|| "PS3 Package".into()),
            subtitle: format!(
                "{} · {} · {}",
                p.title_id.as_deref().unwrap_or("—"),
                p.region.as_deref().unwrap_or("ALL"),
                p.size.as_deref().unwrap_or("PKG")
            ),
            description: format!(
                "Content ID: {}\nModified: {}\nRAP: {}",
                p.content_id.as_deref().unwrap_or("—"),
                p.modified_date.as_deref().unwrap_or("—"),
                p.rap.as_deref().unwrap_or("Not required")
            ),
            files: p
                .url
                .as_ref()
                .map(|u| {
                    vec![(
                        p.name.clone().unwrap_or_else(|| "package.pkg".into()),
                        u.clone(),
                        vec!["/dev_hdd0/packages/".into()],
                    )]
                })
                .unwrap_or_default(),
            cheat_file: None,
            custom_mod_id: None,
        },
        DetailPayload::GameSave(s) => DetailProjection {
            title: s.name.clone(),
            subtitle: format!(
                "{} · {} · {}",
                s.category_id,
                s.region.as_deref().unwrap_or("ALL"),
                s.created_by.as_deref().unwrap_or("Community")
            ),
            description: s
                .description
                .clone()
                .unwrap_or_else(|| "Console game save.".into()),
            files: s
                .download_files
                .iter()
                .map(|f| (f.name.clone(), f.url.clone(), f.install_paths.clone()))
                .collect(),
            cheat_file: None,
            custom_mod_id: None,
        },
        DetailPayload::Ps3Cheat(g) => DetailProjection {
            title: g.game.clone(),
            subtitle: format!("PS3 Cheats · {} · v{}", g.region, g.version),
            description: format!(
                "Cheat definition file: {}\nLoad the cheats list below and apply individual codes live via PS3MAPI setmem.",
                g.file
            ),
            files: vec![(
                g.file.clone(),
                moddeck_core::urls::ps3_game_cheat_url(&g.file),
                vec!["PS3MAPI setmem".into()],
            )],
            cheat_file: Some(g.file.clone()),
            custom_mod_id: None,
        },
        DetailPayload::Trainer(t) => DetailProjection {
            title: t
                .description
                .clone()
                .unwrap_or_else(|| format!("Xbox 360 Trainer ({})", t.title_id)),
            subtitle: format!(
                "Xbox 360 · Title ID {} · {} trainer(s)",
                t.title_id,
                t.trainers.len()
            ),
            description: "Aurora / XBDM Xbox 360 trainer package. Install directly via XBDM or launch via JRPC2.".into(),
            files: t
                .trainers
                .iter()
                .map(|tr| (tr.name.clone(), tr.url.clone(), tr.install_paths.clone()))
                .collect(),
            cheat_file: None,
            custom_mod_id: None,
        },
        DetailPayload::Ps4App(a) => {
            let tid = a.title_id.clone().unwrap_or_default();
            DetailProjection {
                title: a.name.clone(),
                subtitle: format!(
                    "PS4 Homebrew · {} · v{} · {}",
                    tid,
                    a.version.as_deref().unwrap_or("1.0"),
                    a.created_by
                ),
                description: a
                    .description
                    .clone()
                    .unwrap_or_else(|| "PlayStation 4 Homebrew application (supports direct PS4 Remote PKG Installer :12800).".into()),
                files: a
                    .download_files
                    .iter()
                    .map(|f| (f.name.clone(), f.file_url(&tid), vec![f.install_path.clone()]))
                    .collect(),
                cheat_file: None,
                custom_mod_id: None,
            }
        }
        DetailPayload::CustomMod(c) => DetailProjection {
            title: c.name.clone().unwrap_or_else(|| "Custom Mod".into()),
            subtitle: format!(
                "Custom Mod · {} · v{}",
                c.category.as_deref().unwrap_or("Custom"),
                c.version.as_deref().unwrap_or("1.0")
            ),
            description: c
                .description
                .clone()
                .unwrap_or_else(|| "Local custom mod.".into()),
            files: c
                .files
                .iter()
                .map(|f| {
                    (
                        f.name.clone().unwrap_or_else(|| "file".into()),
                        f.value.clone().unwrap_or_default(),
                        vec![],
                    )
                })
                .collect(),
            cheat_file: None,
            custom_mod_id: Some(c.id),
        },
        DetailPayload::GameCategory(c) => DetailProjection {
            title: c.title.clone(),
            subtitle: format!("Game Category · {} · {} regions", c.id, c.regions.len()),
            description: format!(
                "Supported regions: {}",
                if c.regions.is_empty() {
                    "All".into()
                } else {
                    c.regions.join(", ")
                }
            ),
            files: vec![],
            cheat_file: None,
            custom_mod_id: None,
        },
    };

    let tab_bar = h_flex()
        .gap_2()
        .pb_2()
        .border_b_1()
        .border_color(theme::border())
        .child(
            pill_button("detail-tab-desc", "Description", active_tab == 0).on_click(cx.listener(
                |this, _, _, cx| {
                    if let Some(ActiveDialog::Detail { active_tab, .. }) =
                        this.state.active_dialog.as_mut()
                    {
                        *active_tab = 0;
                        cx.notify();
                    }
                },
            )),
        )
        .child(
            pill_button(
                "detail-tab-files",
                if cheat_file.is_some() {
                    format!("Cheats ({})", cheats.len())
                } else {
                    format!("Downloads ({})", files_list.len())
                },
                active_tab == 1,
            )
            .on_click(cx.listener(|this, _, _, cx| {
                if let Some(ActiveDialog::Detail { active_tab, .. }) =
                    this.state.active_dialog.as_mut()
                {
                    *active_tab = 1;
                    cx.notify();
                }
            })),
        );

    let tab_content = if active_tab == 0 {
        v_flex()
            .gap_3()
            .child(
                div()
                    .text_size(px(type_scale::BODY))
                    .text_color(theme::text_primary())
                    .child(description),
            )
            .when_some(cheat_file.clone(), |el, cf| {
                el.child(
                    h_flex().gap_2().child(
                        vermilion_button("cheat-load-btn", "Load Cheat Codes & PS3 Processes")
                            .on_click(cx.listener(move |this, _, _, cx| {
                                let cf_bg = cf.clone();
                                // The session lock is held for up to 300 s during
                                // transfers: try_lock and surface busy through the
                                // dialog's status note instead of blocking (U1).
                                let procs = match this.state.session.try_lock() {
                                    Err(_) => {
                                        if let Some(ActiveDialog::Detail {
                                            status_note,
                                            ..
                                        }) = this.state.active_dialog.as_mut()
                                        {
                                            *status_note = Some(CONSOLE_BUSY.to_string());
                                        }
                                        cx.notify();
                                        return;
                                    }
                                    Ok(guard) => match guard.as_ref() {
                                        Some(LiveConsoleSession::Ps3 { webman, .. }) => {
                                            webman.list_processes().unwrap_or_default()
                                        }
                                        _ => vec![],
                                    },
                                };
                                cx.spawn(async move |this, cx| {
                                    let res = cx
                                        .background_spawn(async move { fetch_ps3_game_cheats(&cf_bg) })
                                        .await;
                                    let _ = this.update(cx, |shell, cx| {
                                        if let Some(ActiveDialog::Detail {
                                            active_tab,
                                            cheats,
                                            processes,
                                            selected_pid,
                                            status_note,
                                            ..
                                        }) = shell.state.active_dialog.as_mut()
                                        {
                                            *processes = procs.clone();
                                            *selected_pid = procs.first().map(|p| p.pid);
                                            match res {
                                                Ok(list) => {
                                                    *status_note = Some(format!(
                                                        "Loaded {} cheat code(s); {} PS3 process(es) detected.",
                                                        list.len(),
                                                        procs.len()
                                                    ));
                                                    *cheats = list;
                                                    *active_tab = 1;
                                                }
                                                Err(e) => {
                                                    *status_note = Some(format!("Failed to load cheats: {e:#}"));
                                                }
                                            }
                                        }
                                        cx.notify();
                                    });
                                })
                                .detach();
                            })),
                    ),
                )
            })
            .into_any_element()
    } else if cheat_file.is_some() {
        // Live PS3MAPI cheats tab
        v_flex()
            .gap_2()
            .when(!processes.is_empty(), |el| {
                el.child(
                    h_flex()
                        .flex_wrap()
                        .gap_1()
                        .items_center()
                        .child(
                            div()
                                .font_family(FONT_MONO)
                                .text_size(px(type_scale::MICRO))
                                .text_color(theme::text_muted())
                                .child("Target PID:"),
                        )
                        .children(processes.iter().enumerate().map(|(i, p)| {
                            let pid = p.pid;
                            let active = selected_pid == Some(pid);
                            pill_button(("cheat-pid", i), format!("{} ({})", p.name, pid), active)
                                .on_click(cx.listener(move |this, _, _, cx| {
                                    if let Some(ActiveDialog::Detail { selected_pid, .. }) =
                                        this.state.active_dialog.as_mut()
                                    {
                                        *selected_pid = Some(pid);
                                        cx.notify();
                                    }
                                }))
                        })),
                )
            })
            .children(cheats.iter().enumerate().map(|(i, ch)| {
                let writes = ch.writes.clone();
                let cname = ch.name.clone();
                let pid_opt = selected_pid;
                h_flex()
                    .p_2p5()
                    .rounded_md()
                    .bg(theme::raised())
                    .border_1()
                    .border_color(theme::border())
                    .justify_between()
                    .items_center()
                    .child(
                        v_flex().child(ch.name.clone()).child(
                            div()
                                .font_family(FONT_MONO)
                                .text_size(px(type_scale::MICRO))
                                .text_color(theme::text_muted())
                                .child(format!("{} memory write(s)", ch.writes.len())),
                        ),
                    )
                    .child(
                        vermilion_button(("cheat-apply", i), "Apply (PS3MAPI)").on_click(
                            cx.listener(move |this, _, _, cx| {
                                let res = match this.state.session.try_lock() {
                                    Err(_) => Err(CONSOLE_BUSY.into()),
                                    Ok(guard) => match (guard.as_ref(), pid_opt) {
                                        (
                                            Some(LiveConsoleSession::Ps3 { webman, .. }),
                                            Some(pid),
                                        ) => {
                                            let mut err = None;
                                            for (addr, data) in &writes {
                                                if let Err(e) = webman.set_memory(pid, *addr, data)
                                                {
                                                    err = Some(format!("{e:#}"));
                                                    break;
                                                }
                                            }
                                            match err {
                                                Some(e) => Err(e),
                                                None => Ok(format!(
                                                    "Applied cheat '{cname}' to PID {pid}."
                                                )),
                                            }
                                        }
                                        (Some(LiveConsoleSession::Ps3 { .. }), None) => {
                                            Err("No running PS3 game process selected.".into())
                                        }
                                        _ => Err("Connect to a PS3 console first.".into()),
                                    },
                                };
                                if let Some(ActiveDialog::Detail { status_note, .. }) =
                                    this.state.active_dialog.as_mut()
                                {
                                    *status_note = Some(match res {
                                        Ok(m) | Err(m) => m,
                                    });
                                }
                                cx.notify();
                            }),
                        ),
                    )
            }))
            .into_any_element()
    } else if files_list.is_empty() {
        div()
            .text_size(px(type_scale::CAPTION))
            .text_color(theme::text_muted())
            .child("No downloadable files attached to this item.")
            .into_any_element()
    } else {
        v_flex()
            .gap_2()
            .children(
                files_list
                    .iter()
                    .enumerate()
                    .map(|(i, (fname, url, paths))| {
                        let selected = selected_file_idx == i;
                        v_flex()
                            .id(("detail-file", i))
                            .p_3()
                            .rounded_md()
                            .bg(theme::raised())
                            .border_1()
                            .border_color(if selected {
                                theme::accent()
                            } else {
                                theme::border()
                            })
                            .cursor_pointer()
                            .on_click(cx.listener(move |this, _, _, cx| {
                                if let Some(ActiveDialog::Detail {
                                    selected_file_idx, ..
                                }) = this.state.active_dialog.as_mut()
                                {
                                    *selected_file_idx = i;
                                    cx.notify();
                                }
                            }))
                            .gap_1()
                            .child(
                                h_flex()
                                    .justify_between()
                                    .child(
                                        div()
                                            .text_size(px(type_scale::BODY))
                                            .font_weight(FontWeight::SEMIBOLD)
                                            .text_color(theme::text_primary())
                                            .child(fname.clone()),
                                    )
                                    .child(badge(
                                        if selected { "Selected" } else { "Select" },
                                        if selected {
                                            theme::accent()
                                        } else {
                                            theme::text_muted()
                                        },
                                    )),
                            )
                            .child(
                                div()
                                    .font_family(FONT_MONO)
                                    .text_size(px(type_scale::MICRO))
                                    .text_color(theme::text_muted())
                                    .child(url.clone()),
                            )
                            .when(!paths.is_empty(), |el| {
                                el.child(
                                    div()
                                        .font_family(FONT_MONO)
                                        .text_size(px(type_scale::MICRO))
                                        .text_color(theme::status_ok())
                                        .child(format!("Install target: {}", paths.join(" · "))),
                                )
                            })
                            .into_any_element()
                    }),
            )
            .into_any_element()
    };

    let mut body = v_flex().gap_3().child(tab_bar).child(tab_content);
    if let Some(note) = status_note {
        body = body.child(
            div()
                .p_2p5()
                .rounded_md()
                .bg(theme::recessed())
                .border_1()
                .border_color(theme::border())
                .font_family(FONT_MONO)
                .text_size(px(type_scale::MONO))
                .text_color(theme::accent())
                .child(note),
        );
    }

    let selected_file = files_list.get(selected_file_idx).cloned();
    let title_for_xfer = title.clone();
    let mut footer = vec![
        pill_button("detail-report", "Report Issue ↗", false)
            .on_click(cx.listener(|_, _, _, _| {
                open_external_url(urls::REPORT_ISSUE);
            }))
            .into_any_element(),
    ];

    if let Some(cm_id) = custom_mod_id {
        footer.push(
            pill_button("detail-del-custom", "Delete Custom Mod", false)
                .on_click(cx.listener(move |this, _, _, cx| {
                    this.state.settings.custom_mods.retain(|c| c.id != cm_id);
                    this.state.persist_settings();
                    this.state.active_dialog = None;
                    cx.notify();
                }))
                .into_any_element(),
        );
    }

    if let Some((fname, url, install_paths)) = selected_file {
        let dl_url = url.clone();
        let dl_name = fname.clone();
        footer.push(
            pill_button("detail-download", "Download to PC", false)
                .on_click(cx.listener(move |this, _, _, cx| {
                    this.start_download_to_pc(dl_name.clone(), dl_url.clone(), cx);
                }))
                .into_any_element(),
        );
        footer.push(
            vermilion_button("detail-install", "Install to Console")
                .on_click(cx.listener(move |this, _, _, cx| {
                    this.start_console_transfer(
                        title_for_xfer.clone(),
                        fname.clone(),
                        url.clone(),
                        install_paths.clone(),
                        cx,
                    );
                }))
                .into_any_element(),
        );
    }

    footer.push(
        pill_button("detail-close", "Close", false)
            .on_click(cx.listener(|this, _, _, cx| {
                this.state.active_dialog = None;
                cx.notify();
            }))
            .into_any_element(),
    );

    modal_frame(
        title,
        Some(subtitle.into()),
        700.0,
        body.into_any_element(),
        footer,
        cx,
    )
}

pub fn render_game_updates_dialog(
    shell: &ModDeckShell,
    cx: &mut Context<ModDeckShell>,
) -> gpui_kit::Div {
    let Some(ActiveDialog::GameUpdatesFinder {
        results, feedback, ..
    }) = shell.state.active_dialog.clone()
    else {
        return div();
    };

    let body = v_flex()
        .gap_3()
        .child(labeled_input(
            "PS3 TITLE ID (E.G. BLUS30377)",
            &shell.forms.f[0],
        ))
        .child(h_flex().gap_2().child(
            vermilion_button("guf-query", "Query Sony CDN Updates").on_click(cx.listener(
                |this, _, _, cx| {
                    let tid = this.forms.get(0, cx);
                    if let Some(ActiveDialog::GameUpdatesFinder {
                        title_id, feedback, ..
                    }) = this.state.active_dialog.as_mut()
                    {
                        *title_id = tid.clone();
                        *feedback = format!("Querying Sony CDN for {tid}...");
                    }
                    cx.notify();
                    cx.spawn(async move |this, cx| {
                        let res = cx
                            .background_spawn(async move { fetch_ps3_game_updates(&tid) })
                            .await;
                        let _ = this.update(cx, |shell, cx| {
                            if let Some(ActiveDialog::GameUpdatesFinder {
                                results, feedback, ..
                            }) = shell.state.active_dialog.as_mut()
                            {
                                match res {
                                    Ok(list) => {
                                        *feedback = format!(
                                            "Found {} official update package(s).",
                                            list.len()
                                        );
                                        *results = list;
                                    }
                                    Err(e) => {
                                        *feedback = format!("Lookup failed: {e:#}");
                                    }
                                }
                            }
                            cx.notify();
                        });
                    })
                    .detach();
                },
            )),
        ))
        .child(
            div()
                .text_size(px(type_scale::CAPTION))
                .text_color(theme::text_muted())
                .child(feedback),
        )
        .children(
            results
                .into_iter()
                .enumerate()
                .map(|(i, (ver, size, url))| {
                    let dl_url = url.clone();
                    let dl_name = format!("update-v{ver}.pkg");
                    h_flex()
                        .p_2p5()
                        .rounded_md()
                        .bg(theme::raised())
                        .border_1()
                        .border_color(theme::border())
                        .justify_between()
                        .items_center()
                        .child(
                            v_flex()
                                .child(
                                    div()
                                        .font_family(FONT_MONO)
                                        .text_size(px(type_scale::BODY))
                                        .text_color(theme::status_ok())
                                        .child(format!("v{ver} · {size} bytes")),
                                )
                                .child(
                                    div()
                                        .font_family(FONT_MONO)
                                        .text_size(px(type_scale::MICRO))
                                        .text_color(theme::text_muted())
                                        .child(url),
                                ),
                        )
                        .child(pill_button(("guf-dl", i), "Download PKG", false).on_click(
                            cx.listener(move |this, _, _, cx| {
                                this.start_download_to_pc(dl_name.clone(), dl_url.clone(), cx);
                            }),
                        ))
                }),
        );

    let footer = vec![
        pill_button("guf-close", "Close", false)
            .on_click(cx.listener(|this, _, _, cx| {
                this.state.active_dialog = None;
                cx.notify();
            }))
            .into_any_element(),
    ];

    modal_frame(
        "PS3 Game Updates Finder",
        Some("Sony CDN Title Patch XML".into()),
        620.0,
        body.into_any_element(),
        footer,
        cx,
    )
}

pub fn render_game_regions_dialog(
    shell: &ModDeckShell,
    cx: &mut Context<ModDeckShell>,
) -> gpui_kit::Div {
    let saved = shell.state.settings.game_regions_ps3.clone();
    let body = if saved.is_empty() {
        div()
            .text_size(px(type_scale::CAPTION))
            .text_color(theme::text_muted())
            .child("No saved PS3 game regions yet. Regions chosen during mod install are remembered here.")
            .into_any_element()
    } else {
        v_flex()
            .gap_2()
            .children(saved.into_iter().map(|r| {
                h_flex()
                    .p_2p5()
                    .rounded_md()
                    .bg(theme::raised())
                    .justify_between()
                    .child(r.game_id.unwrap_or_default())
                    .child(
                        div()
                            .font_family(FONT_MONO)
                            .text_color(theme::accent())
                            .child(r.region.unwrap_or_default()),
                    )
            }))
            .into_any_element()
    };

    let footer = vec![
        pill_button("gr-clear", "Clear Saved Regions", false)
            .on_click(cx.listener(|this, _, _, cx| {
                this.state.settings.game_regions_ps3.clear();
                this.state.persist_settings();
                cx.notify();
            }))
            .into_any_element(),
        pill_button("gr-close", "Close", false)
            .on_click(cx.listener(|this, _, _, cx| {
                this.state.active_dialog = None;
                cx.notify();
            }))
            .into_any_element(),
    ];

    modal_frame(
        "Saved PS3 Game Regions",
        Some("Remembered {REGION} install mappings".into()),
        520.0,
        body,
        footer,
        cx,
    )
}
