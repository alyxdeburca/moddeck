//! Fixture-driven tests for the `db.modco.ie` database DTOs.
//!
//! Fixtures under `tests/fixtures/db/` verify every JSON payload schema.

use anyhow::Result;
use moddeck_core::enums::Platform;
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

// Audit R6: an explicit `"Field": null` must not abort the whole feed parse
// (Newtonsoft tolerated it); `#[serde(default)]` alone only covers missing
// fields, so every non-Option field carries a null-to-default deserializer.
#[test]
fn explicit_nulls_do_not_abort_feed_parsing() -> Result<()> {
    let mods: ModsData = serde_json::from_str(
        r#"{
            "Library": [{
                "Platform": null, "Id": null, "CategoryId": null, "Name": null,
                "FirmwareType": null, "Region": null, "CreatedBy": null,
                "SubmittedBy": null, "Version": null, "GameMode": null,
                "ModType": null, "Description": null,
                "DownloadFiles": [{
                    "Name": null, "Region": null, "Version": null,
                    "LastUpdated": null, "Url": null, "InstallPaths": null
                }]
            }]
        }"#,
    )?;
    assert_eq!(mods.library.len(), 1);
    let item = &mods.library[0];
    assert_eq!(item.id, 0);
    assert_eq!(item.name, "");
    assert_eq!(item.firmware_type, "n/a");
    assert_eq!(item.region, "n/a");
    assert_eq!(item.created_by, "Unknown");
    assert_eq!(item.download_files.len(), 1);
    assert_eq!(
        item.download_files[0].region, "n/a",
        "a null Region falls back to the documented n/a"
    );
    assert_eq!(item.download_files[0].install_paths.len(), 0);

    // The collection roots and the remaining endpoint DTOs are null-tolerant too.
    let categories: CategoriesData =
        serde_json::from_str(r#"{"LastUpdated": null, "Categories": null}"#)?;
    assert!(categories.categories.is_empty());
    let packages: PackagesData = serde_json::from_str(r#"{"Category": null, "Packages": null}"#)?;
    assert!(packages.packages.is_empty());
    let trainers: TrainersData = serde_json::from_str(r#"{"Library": null}"#)?;
    assert!(trainers.library.is_empty());
    let saves: GameSavesData = serde_json::from_str(r#"{"GameSaves": null}"#)?;
    assert!(saves.game_saves.is_empty());
    let apps: AppsData = serde_json::from_str(r#"{"Library": null}"#)?;
    assert!(apps.library.is_empty());
    let cheats: GamesDataPs3 = serde_json::from_str(
        r#"{"Games": [{"Game": null, "Region": null, "Version": null, "File": null}]}"#,
    )?;
    assert_eq!(cheats.games.len(), 1);
    assert_eq!(cheats.games[0].file, "");
    let patches: GamePatchesData = serde_json::from_str(r#"{"GamePatches": null}"#)?;
    assert!(patches.game_patches.is_empty());
    let favorites: FavoriteGamesData = serde_json::from_str(
        r#"{"Favorites": [{"CategoryId": null, "Message": null, "ImageUrl": null, "Platform": null}]}"#,
    )?;
    assert_eq!(favorites.favorites[0].category_id, "");
    let mod_favorites: FavoriteModsData = serde_json::from_str(
        r#"{"Favorites": [{"CategoryId": null, "ModId": null, "Name": null}]}"#,
    )?;
    assert_eq!(mod_favorites.favorites[0].mod_id, 0);
    let stats: StatsData = serde_json::from_str(r#"{"totalDownloads": null, "totalMods": null}"#)?;
    assert_eq!(stats.total_downloads, 0);
    let backups: BackupFilesData = serde_json::from_str(
        r#"{"BackupFiles": [{"Platform": null, "CategoryId": null, "FileName": null}]}"#,
    )?;
    assert_eq!(backups.backup_files.len(), 1);
    assert_eq!(backups.backup_files[0].platform, Platform::Ps3);
    let trainers_full: TrainersData = serde_json::from_str(
        r#"{"Library": [{"TitleId": null, "Trainers": [{"Name": null, "Url": null, "InstallPaths": null, "Type": null}]}]}"#,
    )?;
    assert_eq!(
        trainers_full.library[0].trainers[0].trainer_type(),
        TrainerType::Xbdm
    );
    let patch: GamePatchesData = serde_json::from_str(
        r#"{"GamePatches": [{"hash": null, "title_id": null, "patch": [{"author": null, "is_enabled": null, "name": null, "be32": null}]}]}"#,
    )?;
    assert!(!patch.game_patches[0].patch.as_ref().expect("patch kept")[0].is_enabled);
    Ok(())
}

// One partial record must not kill the rest of a feed: omitted members are
// defaulted exactly like Newtonsoft does.
#[test]
fn a_partial_record_does_not_abort_the_feed() -> Result<()> {
    let mods: ModsData = serde_json::from_str(
        r#"{
            "Library": [
                {"Name": "complete-ish", "Id": 5},
                {"Name": "minimal"}
            ]
        }"#,
    )?;
    assert_eq!(mods.library.len(), 2);
    assert_eq!(mods.library[0].id, 5);
    assert_eq!(mods.library[1].firmware_type, "n/a");
    assert!(mods.library[1].download_files.is_empty());

    let packages: PackagesData = serde_json::from_str(r#"{"Packages": [{}]}"#)?;
    assert!(packages.packages[0].is_name_missing());
    assert!(packages.packages[0].is_url_missing());

    let patches: GamePatchesData =
        serde_json::from_str(r#"{"GamePatches": [{"patch": [{"is_enabled": true}]}]}"#)?;
    let entry = &patches.game_patches[0].patch.as_ref().expect("patch kept")[0];
    assert!(entry.is_enabled);
    assert_eq!(entry.author, None);
    Ok(())
}
