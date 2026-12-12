//! Remote endpoints (verbatim port of `src/ModDeck Mono/Constants/Urls.cs`).
//!
//! Porting rule 2 (parity by construction): one constant per endpoint, in the
//! same order as the C# file, with identical URLs and form builders.

/// URL pointing to official project website.
pub const PROJECT_WEBSITE: &str = "https://arisen.studio/";
/// URL pointing to the help page on the official project website.
pub const WEBSITE_HELP: &str = "https://arisen.studio/help";
/// URL pointing to the request mods form on the project website.
pub const REQUEST_FORM: &str = "https://arisen.studio/submit";
/// URL pointing to the report issues form on the project website.
pub const REPORT_ISSUE: &str = "https://arisen.studio/report";
/// URL pointing to the project's Discord Server.
pub const DISCORD_SERVER: &str = "https://discord.gg/FTCS3Xu";
/// Patreon donation page.
pub const DONATE_PATREON: &str = "https://patreon.com/OhhSoWzrd?utm_medium=unknown&utm_source=join_link_creator&utm_campaign=creatorshare_creator&utm_content=copyLink";
/// PayPal donation page.
pub const DONATE_PAYPAL: &str = "https://paypal.me/OhhSoWzrd";
/// Twitter/X profile.
pub const TWITTER_PROFILE: &str = "https://twitter.com/OhhSoWzrd";

/// Test file hosted on @Goldug's server (status check).
pub const STATUS_CHECK: &str = "https://db.arisen.studio/app/status.txt";
/// Update data file (upstream Arisen Studio app update feed).
pub const UPDATE_DATA: &str = "https://db.arisen.studio/app/update.xml";
/// Announcements file (upstream; ModDeck itself no longer fetches it at startup).
pub const ANNOUNCEMENTS_DATA: &str = "https://db.arisen.studio/app/announcements.json";
/// News feed file (upstream).
pub const RSS_FEED_DATA: &str = "https://db.arisen.studio/app/news.xml";

/// Upstream project repo.
pub const GITHUB_REPO: &str = "https://github.com/ohhsodead/arisen-studio/";

/// ModDeck GitHub repository, releases page, and GitHub Releases API endpoints.
pub const MODDECK_REPO: &str = "https://github.com/alyxdeburca/moddeck/";
pub const MODDECK_RELEASES_PAGE: &str = "https://github.com/alyxdeburca/moddeck/releases/latest";
pub const MODDECK_GITHUB_RELEASES: &str =
    "https://api.github.com/repos/alyxdeburca/moddeck/releases";
pub const MODDECK_LATEST_RELEASE_API: &str =
    "https://api.github.com/repos/alyxdeburca/moddeck/releases/latest";

/// Upstream releases information via GitHub API.
pub const GITHUB_RELEASES: &str = "https://api.github.com/repos/ohhsodead/arisen-studio/releases";

/// Stats file (Arisen Studio database — Dashboard "Statistics" panel source).
pub const STATS_DATA: &str =
    "https://raw.githubusercontent.com/ohhsodead/arisen-studio/main/.github/stats/stats.json";

/// Categories database file.
pub const CATEGORIES_DATA: &str = "https://db.arisen.studio/data/categories.json";
/// Favorite games database file.
pub const FAVORITE_GAMES_DATA: &str = "https://db.arisen.studio/data/favorite-games.json";
/// Favorite mods database file.
pub const FAVORITE_MODS_DATA: &str = "https://db.arisen.studio/data/favorite-mods.json";

/// Game saves database file for PS3 and Xbox 360.
pub const GAME_SAVES_DATA: &str = "https://db.arisen.studio/data/game-saves.json";

/// Game mods database file for PS3.
pub const GAME_MODS_DATA_PS3: &str = "https://db.arisen.studio/data/ps3/game-mods.json";
/// Homebrew database file for PS3.
pub const HOMEBREW_DATA_PS3: &str = "https://db.arisen.studio/data/ps3/homebrew.json";
/// Resources database file for PS3.
pub const RESOURCES_DATA_PS3: &str = "https://db.arisen.studio/data/ps3/resources.json";

/// Avatars (packages) database file for PS3.
pub const PACKAGES_AVATARS_DATA_PS3: &str =
    "https://db.arisen.studio/data/ps3/packages/avatars.json";
/// Demos (packages) database file for PS3.
pub const PACKAGES_DEMOS_DATA_PS3: &str = "https://db.arisen.studio/data/ps3/packages/demos.json";
/// DLC (packages) database file for PS3.
pub const PACKAGES_DLCS_DATA_PS3: &str = "https://db.arisen.studio/data/ps3/packages/dlcs.json";
/// Games (packages) database file for PS3.
pub const PACKAGES_GAMES_DATA_PS3: &str = "https://db.arisen.studio/data/ps3/packages/games.json";
/// Themes (packages) database file for PS3.
pub const PACKAGES_THEMES_DATA_PS3: &str = "https://db.arisen.studio/data/ps3/packages/themes.json";

/// Game cheats games list for PS3.
pub const GAMES_DATA_PS3: &str = "https://db.arisen.studio/data/ps3/cheats/games.json";
/// Game cheats zip for PS3 (per-game cheat files).
pub const GAME_CHEATS_ZIP_PS3: &str = "https://db.arisen.studio/data/ps3/cheats/game-cheats.zip";

/// Homebrew database file for PS4.
pub const HOMEBREW_DATA_PS4: &str = "https://db.arisen.studio/data/ps4/homebrew.json";

/// Game mods database file for Xbox 360.
pub const GAME_MODS_DATA_XBOX: &str = "https://db.arisen.studio/data/xbox360/game-mods.json";
/// Homebrew database file for Xbox 360.
pub const HOMEBREW_DATA_XBOX: &str = "https://db.arisen.studio/data/xbox360/homebrew.json";
/// Trainers database file for Xbox 360.
pub const TRAINERS_DATA_XBOX: &str = "https://db.arisen.studio/data/xbox360/trainers.json";
/// Game patches zip for Xbox 360.
pub const GAME_PATCHES_DATA_XBOX: &str = "https://db.arisen.studio/data/xbox360/game-patches.zip";
/// Title IDs database file for Xbox 360.
pub const GAME_TITLE_IDS_XBOX: &str = "https://db.arisen.studio/data/xbox360/titleids.json";

/// JotForm report-issue form.
pub const FORM_REPORT_ISSUE: &str = "https://form.jotform.com/OhhSoWzrd/arisen-studio-report-issue";
/// JotForm submit-mods form.
pub const FORM_SUBMIT_MODS: &str = "https://form.jotform.com/OhhSoWzrd/arisen-studio-submit-mods";

/// The parsed database categories the CLI can fetch, mapped to their URLs.
pub const FETCHABLE: &[(&str, &str)] = &[
    ("categories", CATEGORIES_DATA),
    ("favorite-games", FAVORITE_GAMES_DATA),
    ("favorite-mods", FAVORITE_MODS_DATA),
    ("ps3/game-mods", GAME_MODS_DATA_PS3),
    ("ps3/homebrew", HOMEBREW_DATA_PS3),
    ("ps3/resources", RESOURCES_DATA_PS3),
    ("ps3/packages/games", PACKAGES_GAMES_DATA_PS3),
    ("ps3/packages/avatars", PACKAGES_AVATARS_DATA_PS3),
    ("ps3/packages/demos", PACKAGES_DEMOS_DATA_PS3),
    ("ps3/packages/dlcs", PACKAGES_DLCS_DATA_PS3),
    ("ps3/packages/themes", PACKAGES_THEMES_DATA_PS3),
    ("ps3/cheats/games", GAMES_DATA_PS3),
    ("ps4/homebrew", HOMEBREW_DATA_PS4),
    ("xbox360/game-mods", GAME_MODS_DATA_XBOX),
    ("xbox360/homebrew", HOMEBREW_DATA_XBOX),
    ("xbox360/trainers", TRAINERS_DATA_XBOX),
    ("stats", STATS_DATA),
];

#[cfg(test)]
mod pinned {
    use super::*;

    #[test]
    fn moddeck_api_endpoints_are_pinned() {
        assert_eq!(
            MODDECK_LATEST_RELEASE_API,
            "https://api.github.com/repos/alyxdeburca/moddeck/releases/latest"
        );
        assert_eq!(
            CATEGORIES_DATA,
            "https://db.arisen.studio/data/categories.json"
        );
        assert_eq!(
            GAME_MODS_DATA_PS3,
            "https://db.arisen.studio/data/ps3/game-mods.json"
        );
        assert_eq!(
            GAME_PATCHES_DATA_XBOX,
            "https://db.arisen.studio/data/xbox360/game-patches.zip"
        );
    }

    #[test]
    fn fetchable_keys_are_unique() {
        let mut keys: Vec<&str> = FETCHABLE.iter().map(|(k, _)| *k).collect();
        keys.sort_unstable();
        keys.dedup();
        assert_eq!(keys.len(), FETCHABLE.len());
    }
}
