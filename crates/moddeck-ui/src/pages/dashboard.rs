//! Dashboard page — balanced 2×2 tile layout (PLAN.md §10.3 / Phase 5).
//!
//! Cards:
//! 1. **Our Favorite Games** — curated tiles that jump to Game Mods filtered by game
//! 2. **Our Favorite Mods** — curated mod spotlights
//! 3. **Arisen Studio Statistics** — downloads + total mods with explicit
//!    `Source: ModDeck Database (db.modco.ie)` attribution
//! 4. **Change Log** — ModDeck-only GitHub Releases (`alyxdeburca/moddeck`)
//!    with Markdown cleanup and clickable external release URLs

use gpui_kit::base::{h_flex, v_flex};
use gpui_kit::{Context, FontWeight, div, prelude::*, px};
use moddeck_core::database::clean_release_markdown;
use moddeck_core::window_policy::page_keys;

use crate::desktop::open_external_url;
use crate::pages::{page_header, pill_button, surface_card};
use crate::shell::ModDeckShell;
use crate::state::{format_thousands, localized_page_title};
use crate::theme::{self, FONT_MONO, type_scale};

pub fn render_dashboard(shell: &ModDeckShell, cx: &mut Context<ModDeckShell>) -> impl IntoElement {
    let state = &shell.state;
    let total_games = state.cache.favorite_games.len();
    let total_mods = state.cache.favorite_mods.len();

    let refresh_btn = pill_button("dash-refresh", "Refresh", false)
        .on_click(cx.listener(|this, _, _, cx| {
            this.trigger_dashboard_fetch(cx);
        }))
        .into_any_element();

    let stats_card = render_stats_card(shell);
    let changelog_card = render_changelog_card(shell, cx);
    let fav_games_card = render_favorite_games_card(shell, cx);
    let fav_mods_card = render_favorite_mods_card(shell, cx);

    v_flex()
        .size_full()
        .bg(theme::ground())
        .child(page_header(
            localized_page_title(page_keys::DASHBOARD),
            format!("{total_games} featured games · {total_mods} featured mods"),
            vec![refresh_btn],
        ))
        .child(
            v_flex()
                .id("dashboard-scroll")
                .flex_1()
                .min_h_0()
                .overflow_y_scroll()
                .p_5()
                .gap_4()
                // Row 1: Favorite Games + Favorite Mods
                .child(
                    h_flex()
                        .w_full()
                        .gap_4()
                        .items_stretch()
                        .child(div().flex_1().min_w_0().child(fav_games_card))
                        .child(div().flex_1().min_w_0().child(fav_mods_card)),
                )
                // Row 2: Arisen Studio Statistics + ModDeck Change Log
                .child(
                    h_flex()
                        .w_full()
                        .gap_4()
                        .items_stretch()
                        .child(div().flex_1().min_w_0().child(stats_card))
                        .child(div().flex_1().min_w_0().child(changelog_card)),
                ),
        )
}

fn render_favorite_games_card(
    shell: &ModDeckShell,
    cx: &mut Context<ModDeckShell>,
) -> gpui_kit::Div {
    let games = &shell.state.cache.favorite_games;
    let body = if games.is_empty() {
        v_flex()
            .p_4()
            .child(
                div()
                    .text_size(px(type_scale::CAPTION))
                    .text_color(theme::text_muted())
                    .child("Featured games appear here once the database finishes loading."),
            )
            .into_any_element()
    } else {
        v_flex()
            .p_3()
            .gap_2()
            .children(games.iter().take(6).enumerate().map(|(i, g)| {
                let title = shell
                    .state
                    .cache
                    .category_titles
                    .get(&g.category_id)
                    .cloned()
                    .unwrap_or_else(|| g.category_id.clone());
                let subtitle = g.message.clone().unwrap_or_else(|| {
                    g.platform
                        .clone()
                        .unwrap_or_else(|| "PS3 / Xbox 360".into())
                });
                let cover_path = g
                    .image_url
                    .as_deref()
                    .and_then(|u| shell.state.image_cache.get_cached(u));
                let filter_term = title.clone();
                h_flex()
                    .id(("fav-game", i))
                    .w_full()
                    .px_3()
                    .py_2()
                    .rounded_md()
                    .bg(theme::raised())
                    .border_1()
                    .border_color(theme::border())
                    .items_center()
                    .justify_between()
                    .cursor_pointer()
                    .hover(|s| s.border_color(theme::accent()))
                    .on_click(cx.listener(move |this, _, window, cx| {
                        this.navigate_to_page(page_keys::GAME_MODS, window, cx);
                        this.state.search_query = filter_term.clone();
                        cx.notify();
                    }))
                    .child(
                        h_flex()
                            .items_center()
                            .gap_3()
                            .when_some(cover_path, |el, p| {
                                el.child(
                                    gpui_kit::img(p)
                                        .w(px(44.0))
                                        .h(px(32.0))
                                        .rounded_sm()
                                        .overflow_hidden(),
                                )
                            })
                            .child(
                                v_flex()
                                    .gap_0p5()
                                    .child(
                                        div()
                                            .text_size(px(type_scale::BODY))
                                            .font_weight(FontWeight::SEMIBOLD)
                                            .text_color(theme::text_primary())
                                            .child(title),
                                    )
                                    .child(
                                        div()
                                            .text_size(px(type_scale::MICRO))
                                            .text_color(theme::text_muted())
                                            .child(subtitle),
                                    ),
                            ),
                    )
                    .child(
                        div()
                            .font_family(FONT_MONO)
                            .text_size(px(type_scale::MICRO))
                            .text_color(theme::accent())
                            .child("Browse →"),
                    )
                    .into_any_element()
            }))
            .into_any_element()
    };

    surface_card("Our Favorite Games", Some("Click to browse mods".into())).child(body)
}

fn render_favorite_mods_card(
    shell: &ModDeckShell,
    cx: &mut Context<ModDeckShell>,
) -> gpui_kit::Div {
    let mods = &shell.state.cache.favorite_mods;
    let body = if mods.is_empty() {
        v_flex()
            .p_4()
            .child(
                div()
                    .text_size(px(type_scale::CAPTION))
                    .text_color(theme::text_muted())
                    .child("Featured mods appear here once the database finishes loading."),
            )
            .into_any_element()
    } else {
        v_flex()
            .p_3()
            .gap_2()
            .children(mods.iter().take(6).enumerate().map(|(i, m)| {
                let title = m
                    .name
                    .clone()
                    .filter(|s| !s.trim().is_empty())
                    .unwrap_or_else(|| format!("Mod #{}", m.mod_id));
                let subtitle = m.message.clone().unwrap_or_else(|| m.category_id.clone());
                let search = title.clone();
                h_flex()
                    .id(("fav-mod", i))
                    .w_full()
                    .px_3()
                    .py_2()
                    .rounded_md()
                    .bg(theme::raised())
                    .border_1()
                    .border_color(theme::border())
                    .items_center()
                    .justify_between()
                    .cursor_pointer()
                    .hover(|s| s.border_color(theme::accent()))
                    .on_click(cx.listener(move |this, _, window, cx| {
                        this.navigate_to_page(page_keys::GAME_MODS, window, cx);
                        this.state.search_query = search.clone();
                        cx.notify();
                    }))
                    .child(
                        v_flex()
                            .gap_0p5()
                            .child(
                                div()
                                    .text_size(px(type_scale::BODY))
                                    .font_weight(FontWeight::SEMIBOLD)
                                    .text_color(theme::text_primary())
                                    .child(title),
                            )
                            .child(
                                div()
                                    .text_size(px(type_scale::MICRO))
                                    .text_color(theme::text_muted())
                                    .child(subtitle),
                            ),
                    )
                    .child(
                        div()
                            .font_family(FONT_MONO)
                            .text_size(px(type_scale::MICRO))
                            .text_color(theme::text_muted())
                            .child(m.platform.clone().unwrap_or_else(|| "PS3".into())),
                    )
                    .into_any_element()
            }))
            .into_any_element()
    };

    surface_card("Our Favorite Mods", Some("Curated picks".into())).child(body)
}

fn render_stats_card(shell: &ModDeckShell) -> gpui_kit::Div {
    let (downloads_str, mods_str) = match shell.state.cache.stats {
        Some(s) => (
            format!(
                "{} Downloads (Arisen Studio)",
                format_thousands(s.total_downloads)
            ),
            format!("{} Total Mods Indexed", format_thousands(s.total_mods)),
        ),
        None => (
            "Loading download metrics...".into(),
            "Connecting to stats feed...".into(),
        ),
    };

    surface_card(
        "Database Statistics",
        Some("Source: ModDeck Database (db.modco.ie)".into()),
    )
    .child(
        v_flex()
            .p_4()
            .gap_3()
            .child(
                v_flex()
                    .p_3()
                    .rounded_md()
                    .bg(theme::raised())
                    .border_1()
                    .border_color(theme::border())
                    .gap_1()
                    .child(
                        div()
                            .font_family(FONT_MONO)
                            .text_size(px(16.0))
                            .font_weight(FontWeight::BOLD)
                            .text_color(theme::accent())
                            .child(downloads_str),
                    )
                    .child(
                        div()
                            .font_family(FONT_MONO)
                            .text_size(px(type_scale::CAPTION))
                            .text_color(theme::text_primary())
                            .child(mods_str),
                    ),
            )
            .child(
                div()
                    .text_size(px(type_scale::CAPTION))
                    .text_color(theme::text_muted())
                    .child(
                        "ModDeck is an independent cross-platform native client powered by the ModDeck Database (db.modco.ie; upstream catalogue attribution to Arisen Studio).",
                    ),
            ),
    )
}

fn render_changelog_card(shell: &ModDeckShell, cx: &mut Context<ModDeckShell>) -> gpui_kit::Div {
    let releases = &shell.state.cache.releases;
    let body = if releases.is_empty() {
        v_flex()
            .p_4()
            .child(
                div()
                    .text_size(px(type_scale::CAPTION))
                    .text_color(theme::text_muted())
                    .child("Fetching ModDeck releases from github.com/alyxdeburca/moddeck..."),
            )
            .into_any_element()
    } else {
        v_flex()
            .p_3()
            .gap_2()
            .children(releases.iter().take(4).enumerate().map(|(i, rel)| {
                let heading = rel
                    .name
                    .clone()
                    .filter(|s| !s.trim().is_empty())
                    .unwrap_or_else(|| rel.tag_name.clone());
                let notes = clean_release_markdown(rel.body.as_deref().unwrap_or(""));
                let url = rel.html_url.clone();
                v_flex()
                    .id(("release-card", i))
                    .w_full()
                    .p_3()
                    .rounded_md()
                    .bg(theme::raised())
                    .border_1()
                    .border_color(theme::border())
                    .gap_1()
                    .child(
                        h_flex()
                            .justify_between()
                            .items_center()
                            .child(
                                div()
                                    .text_size(px(type_scale::BODY))
                                    .font_weight(FontWeight::SEMIBOLD)
                                    .text_color(theme::text_primary())
                                    .child(heading),
                            )
                            .child(
                                div()
                                    .id(("open-release", i))
                                    .font_family(FONT_MONO)
                                    .text_size(px(type_scale::MICRO))
                                    .text_color(theme::accent())
                                    .cursor_pointer()
                                    .on_click(cx.listener(move |_, _, _, _| {
                                        open_external_url(&url);
                                    }))
                                    .child(format!("{} ↗", rel.tag_name)),
                            ),
                    )
                    .child(
                        div()
                            .text_size(px(type_scale::CAPTION))
                            .text_color(theme::text_muted())
                            .child(notes),
                    )
                    .into_any_element()
            }))
            .into_any_element()
    };

    surface_card("Change Log", Some("github.com/alyxdeburca/moddeck".into())).child(body)
}
