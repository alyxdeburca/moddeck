//! ModDeck domain core (Rust port — see PLAN.md §8).
//!
//! Phase 0 skeleton: the workspace compiles end to end and the crate
//! identity is pinned. The domain port (models, database client, settings,
//! io, rules) lands in Phase 1, check-for-check against `Tests/SelfCheck`.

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
