//! ModDeck GPUI page modules and shared design-system primitives (PLAN.md §6.3, §10.3).

pub mod dashboard;
pub mod library;
pub mod lists;
pub mod settings_about;

use gpui_kit::base::{h_flex, v_flex};
use gpui_kit::{AnyElement, ElementId, FontWeight, Rgba, SharedString, div, prelude::*, px};

use crate::theme::{self, FONT_MONO, layout, type_scale};

/// Solid Signal Vermilion primary CTA button (`DarkButton.IsPrimary` parity).
pub fn vermilion_button(
    id: impl Into<ElementId>,
    label: impl Into<SharedString>,
) -> gpui_kit::Stateful<gpui_kit::Div> {
    div()
        .id(id)
        .px_3()
        .py_1()
        .rounded_md()
        .bg(theme::accent())
        .text_color(theme::accent_ink())
        .text_size(px(type_scale::BODY))
        .font_weight(FontWeight::SEMIBOLD)
        .cursor_pointer()
        .hover(|s| s.opacity(0.88))
        .child(label.into())
}

/// Raised secondary hardware pill button (`DarkButton` default parity).
pub fn pill_button(
    id: impl Into<ElementId>,
    label: impl Into<SharedString>,
    active: bool,
) -> gpui_kit::Stateful<gpui_kit::Div> {
    let mut d = div()
        .id(id)
        .px_2p5()
        .py_1()
        .rounded_md()
        .border_1()
        .text_size(px(type_scale::CAPTION))
        .cursor_pointer();
    if active {
        d = d
            .bg(theme::accent())
            .border_color(theme::accent())
            .text_color(theme::accent_ink())
            .font_weight(FontWeight::SEMIBOLD);
    } else {
        d = d
            .bg(theme::raised())
            .border_color(theme::border())
            .text_color(theme::text_primary())
            .hover(|s| s.border_color(theme::border_emph()));
    }
    d.child(label.into())
}

/// Standard 52px page header with bold title, monospace subtitle/counter, and right-aligned actions.
pub fn page_header(
    title: impl Into<SharedString>,
    counter: impl Into<SharedString>,
    right_actions: Vec<AnyElement>,
) -> gpui_kit::Div {
    h_flex()
        .h(px(layout::PAGE_HEADER_PX))
        .w_full()
        .px_5()
        .bg(theme::ground())
        .border_b_1()
        .border_color(theme::border())
        .items_center()
        .justify_between()
        .child(
            h_flex()
                .items_baseline()
                .gap_3()
                .child(
                    div()
                        .text_size(px(type_scale::PAGE_TITLE))
                        .font_weight(FontWeight::BOLD)
                        .text_color(theme::text_primary())
                        .child(title.into()),
                )
                .child(
                    div()
                        .font_family(FONT_MONO)
                        .text_size(px(type_scale::MONO))
                        .text_color(theme::text_muted())
                        .child(counter.into()),
                ),
        )
        .child(h_flex().items_center().gap_2().children(right_actions))
}

/// Carbon `#141518` panel card with crisp 1px `#26292e` machined border.
pub fn surface_card(
    title: impl Into<SharedString>,
    subtitle: Option<SharedString>,
) -> gpui_kit::Div {
    let mut header = h_flex()
        .w_full()
        .px_4()
        .py_3()
        .border_b_1()
        .border_color(theme::border())
        .items_center()
        .justify_between()
        .child(
            div()
                .text_size(px(type_scale::SECTION_TITLE))
                .font_weight(FontWeight::SEMIBOLD)
                .text_color(theme::text_primary())
                .child(title.into()),
        );
    if let Some(sub) = subtitle {
        header = header.child(
            div()
                .font_family(FONT_MONO)
                .text_size(px(type_scale::MICRO))
                .text_color(theme::text_muted())
                .child(sub),
        );
    }

    v_flex()
        .bg(theme::surface())
        .border_1()
        .border_color(theme::border())
        .rounded_md()
        .overflow_hidden()
        .child(header)
}

/// Semantic monospace badge (emerald, amber, vermilion, or muted).
pub fn badge(text: impl Into<SharedString>, color: Rgba) -> gpui_kit::Div {
    div()
        .px_2()
        .py_0p5()
        .rounded_sm()
        .bg(theme::raised())
        .border_1()
        .border_color(theme::border())
        .font_family(FONT_MONO)
        .text_size(px(type_scale::MICRO))
        .text_color(color)
        .child(text.into())
}
