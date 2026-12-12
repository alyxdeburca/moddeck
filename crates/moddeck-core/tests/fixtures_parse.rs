//! Fixture-driven parity tests for the database DTOs.
//!
//! Fixtures under `tests/fixtures/db/` are the real payloads served by
//! db.arisen.studio, captured on the day this crate was ported. Every parse
//! here must match the C# DTOs' view of the same bytes (PLAN.md §12).

use anyhow::Result;
use moddeck_core::models::*;
use serde_json::Value;

const FIXTURES: &str = concat!(env!("CARGO_MANIFEST_DIR"), "/../../tests/fixtures/db");

fn fixture(rel: &str) -> String {
    std::fs::read_to_string(format!("{FIXTURES}/{rel}"))
        .unwrap_or_else(|e| panic!("fixture {rel} missing: {e}"))
}

fn value(rel: &str) -> Value {
    serde_json::from_str(&fixture(rel)).expect("fixture is valid json")
}

// categories.json — CategoriesData
#[test]
fn categories_fixture_parses_like_the_c_dto() -> Result<()> {
    let v = value("categories.json");
    let data: CategoriesData = serde_json::from_value(v.clone())?;

    assert!(data.categories.len() > 10, "categories is populated");
    assert_eq!(data.categories[0].title, "Accounts");
    assert_eq!(data.categories[0].id, "acc");
    assert_eq!(data.categories[0].category_type(), CategoryType::Resource);
    assert!(data.last_updated.is_some());

    // Every category type string must map into the C# enum faithfully.
    let types: Vec<&str> = v["Categories"]
        .as_array()
        .unwrap()
        .iter()
        .map(|c| c["Type"].as_str().unwrap())
        .collect();
    assert!(types.iter().all(|t| matches!(
        CategoryType::from_type_str(t),
        CategoryType::Game
            | CategoryType::Homebrew
            | CategoryType::Resource
            | CategoryType::Package
    )));
    Ok(())
}

// ps3/game-mods.json — ModsData<ModItemData>
#[test]
fn game_mods_ps3_fixture_parses_like_the_c_dto() -> Result<()> {
    let data: ModsData = serde_json::from_str(&fixture("ps3/game-mods.json"))?;
    assert!(
        data.library.len() > 100,
        "ps3 game-mods library is populated"
    );

    let first = &data.library[0];
    assert_eq!(first.platform.as_deref(), Some("PS3"));
    assert_eq!(first.id, 1);
    assert_eq!(first.category_id, "tlou");
    assert_eq!(first.name, "Infinite Everything");
    assert_eq!(first.firmware_type, "DEX");
    assert_eq!(first.region, "ALL");
    assert!(!first.download_files.is_empty());

    // C# defaults survive omission: some Xbox entries lack FirmwareType.
    let xbox: ModsData = serde_json::from_str(&fixture("xbox360/game-mods.json"))?;
    assert!(xbox.library.iter().any(|m| m.firmware_type == "n/a"));
    Ok(())
}

// xbox360/trainers.json — TrainersData
#[test]
fn trainers_fixture_parses_like_the_c_dto() -> Result<()> {
    let data: TrainersData = serde_json::from_str(&fixture("xbox360/trainers.json"))?;
    assert!(data.library.len() > 50);
    let game = &data.library[0];
    assert_eq!(game.title_id, "354807D1");
    let trainer = &game.trainers[0];
    assert_eq!(trainer.name, "Trainer(RETROBYTE)");
    assert_eq!(trainer.trainer_type(), TrainerType::Aurora);
    assert!(!trainer.install_paths.is_empty());
    Ok(())
}

// ps4/homebrew.json — AppsData<AppItemData>
#[test]
fn ps4_homebrew_fixture_parses_like_the_c_dto() -> Result<()> {
    let data: AppsData = serde_json::from_str(&fixture("ps4/homebrew.json"))?;
    assert!(data.library.len() > 10);
    let first = &data.library[0];
    assert_eq!(first.name, "Youtube");
    assert_eq!(first.version.as_deref(), Some("2.23"));
    assert_eq!(first.playable_version.as_deref(), Some("5.05+"));
    assert!(first.title_id.is_some());
    Ok(())
}

// ps3/packages/games.json — PackagesData
#[test]
fn packages_fixture_parses_like_the_c_dto() -> Result<()> {
    let data: PackagesData = serde_json::from_str(&fixture("ps3/packages/games.json"))?;
    assert!(data.packages.len() > 50);
    // MISSING sentinels must map to the C# IsUrlMissing logic.
    assert!(data.packages.iter().any(|p| p.is_url_missing()));
    Ok(())
}

// ps3/cheats/games.json — GamesDataPS3
#[test]
fn ps3_cheats_games_fixture_parses_like_the_c_dto() -> Result<()> {
    let data: GamesDataPs3 = serde_json::from_str(&fixture("ps3/cheats/games.json"))?;
    assert!(data.games.len() > 100);
    let first = &data.games[0];
    assert_eq!(first.game, "1942 Joint Strike US");
    assert_eq!(first.region, "NPUB30024");
    assert!(first.file.ends_with(".json"));
    Ok(())
}

// favorite-games.json / favorite-mods.json
#[test]
fn favorites_fixtures_parse_like_the_c_dtos() -> Result<()> {
    let games: FavoriteGamesData = serde_json::from_str(&fixture("favorite-games.json"))?;
    assert!(games.favorites.len() >= 5);
    assert_eq!(games.favorites[0].category_id, "gta5");
    assert!(
        games.favorites[0]
            .image_url
            .as_deref()
            .unwrap_or("")
            .starts_with("https://")
    );

    let mods: FavoriteModsData = serde_json::from_str(&fixture("favorite-mods.json"))?;
    assert!(mods.favorites.len() >= 5);
    assert_eq!(mods.favorites[0].mod_id, 188);
    Ok(())
}

// stats.json — StatsData (camelCase keys)
#[test]
fn stats_fixture_parses_like_the_c_dto() -> Result<()> {
    let stats: StatsData = serde_json::from_str(&fixture("stats.json"))?;
    assert!(stats.total_downloads > 1000);
    assert!(stats.total_mods > 1000);
    Ok(())
}

// Round-trip: DTO -> JSON -> DTO stays semantically identical for a real entry.
#[test]
fn mod_item_round_trip_is_stable() -> Result<()> {
    let data: ModsData = serde_json::from_str(&fixture("ps3/game-mods.json"))?;
    let round: ModsData = serde_json::from_str(&serde_json::to_string(&data)?)?;
    assert_eq!(data.library.len(), round.library.len());
    assert_eq!(data.library[0].name, round.library[0].name);
    assert_eq!(
        data.library[0].download_files.len(),
        round.library[0].download_files.len()
    );
    Ok(())
}
