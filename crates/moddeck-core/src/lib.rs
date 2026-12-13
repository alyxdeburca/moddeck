//! ModDeck domain core (Rust port — see PLAN.md §8).
//!
//! Phase 1 slice 1: URLs, database DTOs, the `DatabaseClient`, and the
//! fixture-driven parity tests. Settings/Io/rules and the remaining SelfCheck
//! families follow in the next slices, check-for-check against
//! `Tests/SelfCheck`.

pub mod announcements;
pub mod app_install;
pub mod app_texts;
pub mod archives;
pub mod console_paths;
pub mod console_service;
pub mod database;
pub mod downloads;
pub mod enums;
pub mod game_updates;
pub mod hdkey;
pub mod installed_filter;
pub mod io;
pub mod l10n;
pub mod library_text;
pub mod models;
pub mod platform_text;
pub mod ps3_tools;
pub mod rules;
pub mod runtime_rules;
pub mod safe_path;
pub mod settings;
pub mod shims;
pub mod simple_cache;
pub mod tool_rules;
pub mod urls;
pub mod webman_rules;
pub mod window_policy;

/// Application name, matching the C# implementation's user-visible branding.
pub const APP_NAME: &str = "ModDeck";

/// `~/.config/ModDeck/` — the user data root shared with the C# releases
/// (porting rule 6: no half-states on disk).
pub const APP_DIR_NAME: &str = "ModDeck";

#[cfg(test)]
mod smoke {
    #[test]
    fn identity() {
        assert_eq!(super::APP_NAME, "ModDeck");
        assert_eq!(super::APP_DIR_NAME, "ModDeck");
    }
}
