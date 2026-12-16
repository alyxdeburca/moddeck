//! Rust translations of the webMAN / platform / parsing SelfCheck families:
//! `WebManGamesPageChecks.cs` (11), `Ps3MountCommandChecks.cs` (11 — part (1),
//! the pure builder; part (2), the loopback `FakeConsoleServer`
//! request-target cases, is deferred to the console layer),
//! `Ps3FollowupChecks.cs` (9 — the gate and hook cases; the two loopback
//! probe cases are deferred), `HardenedXmlChecks.cs` (9),
//! `TlsStrictChecks.cs` (21 — the pure predicates; the socket/fixture cases
//! are deferred), `TransferHookChecks.cs` (8), `Warnings4bChecks.cs` (6 — the
//! pure cases; the three loopback cases are deferred) and
//! `ConsoleFileWriteChecks.cs` (9).

use moddeck_core::enums::Platform;
use moddeck_core::game_updates::{get_clean_title, to_rows};
use moddeck_core::settings::ConsoleProfile;
use moddeck_core::webman_rules::console_file_write::{
    Connection, FtpClient, Ps3ConsoleFileServiceRules, RemoteEntryGuard, WriteFault, name_of,
    ps3_drives, rename_name_problem,
};
use moddeck_core::webman_rules::ftp_hook::FtpDownloadHook;
use moddeck_core::webman_rules::games_page::{self, WebManGameEntry};
use moddeck_core::webman_rules::hardened_xml;
use moddeck_core::webman_rules::mount_urls::{self, GameKind};
use moddeck_core::webman_rules::presence;
use moddeck_core::webman_rules::tls_strict::{self, ManagedChainException};
use moddeck_core::webman_rules::transfer_hooks;
use moddeck_core::webman_rules::warnings4b;

const CONSOLE: &str = "192.168.0.69";

const SAMPLE_PAGE: &str = concat!(
    "<html><body><div id=\"search\"><input type=\"text\"></div>",
    "<ul id=\"iwrap\">",
    "<li><a href=\"/mount.ps3/dev_hdd0/GAMES/BLUS30001-[Sample Game]\"><img src=\"/covers/BLUS30001.jpg\"> Sample Game</a></li>",
    "<li><a href='mount.ps3/dev_hdd0/GAMES/BLES00100-[Other &amp; Friends]'>Other &amp; Friends</a></li>",
    "<li><a href=\"/mount_ps3//dev_usb000/PS3ISO/Third%20Game.iso\">Third Game</a></li>",
    "<li><a href=\"/index.ps3\">Back to menu</a></li>",
    "</ul><div id=\"menu-icon\">menu</div></body></html>"
);

fn parse_sample() -> Vec<WebManGameEntry> {
    games_page::parse(Some(SAMPLE_PAGE), Some(CONSOLE))
}

// ---- WebManGamesPageChecks -------------------------------------------------------------------

// WebManGames.Parse.FindsMountLinksOnly
#[test]
fn parse_finds_mount_links_only() {
    let games = parse_sample();

    assert_eq!(
        games.len(),
        3,
        "three mount links are games; the menu link is not"
    );
    assert_eq!(
        games[0].url,
        format!("http://{CONSOLE}/mount.ps3/dev_hdd0/GAMES/BLUS30001-[Sample Game]"),
        "relative mount link resolved to the console"
    );
    assert_eq!(
        games[1].url,
        format!("http://{CONSOLE}/mount.ps3/dev_hdd0/GAMES/BLES00100-[Other & Friends]"),
        "single-quoted href is read"
    );
    assert_eq!(
        games[2].url,
        format!("http://{CONSOLE}/mount_ps3//dev_usb000/PS3ISO/Third%20Game.iso"),
        "mount_ps3 form is read and the path is kept as written"
    );
}

// WebManGames.Parse.DecodesTitleText
#[test]
fn parse_decodes_title_text() {
    let games = parse_sample();

    assert_eq!(
        games[0].title.as_deref(),
        Some("Sample Game"),
        "the title is the link text with the image tag removed and spaces trimmed"
    );
    assert_eq!(
        games[1].title.as_deref(),
        Some("Other & Friends"),
        "&amp; in the title is decoded"
    );
}

// WebManGames.Parse.KeepsIconAddress
#[test]
fn parse_keeps_icon_address() {
    let games = parse_sample();

    assert_eq!(
        games[0].icon_url.as_deref(),
        Some("/covers/BLUS30001.jpg"),
        "the image address of the link is kept (not fetched)"
    );
    assert!(
        games[1].icon_url.is_none(),
        "a link without an image has no icon address"
    );
}

// WebManGames.Parse.DropsDuplicateAddresses
#[test]
fn parse_drops_duplicates() {
    let page = "<a href=\"/mount.ps3/x\">One</a><a href=\"/mount.ps3/x\">One again</a>";
    let games = games_page::parse(Some(page), Some(CONSOLE));

    assert_eq!(games.len(), 1, "the same mount address is listed once");
}

// WebManGames.Parse.TitleFallbackToSegment
#[test]
fn parse_title_fallback_to_segment() {
    let page = "<a href=\"/mount.ps3/dev_hdd0/GAMES/BLUS-%5BNo%20Title%5D\"></a>";
    let games = games_page::parse(Some(page), Some(CONSOLE));

    assert_eq!(games.len(), 1, "an empty link text still lists the game");
    assert_eq!(
        games[0].title.as_deref(),
        Some("BLUS-[No Title]"),
        "with no text the last path segment is the title, unescaped"
    );

    let titled = "<a href=\"/mount.ps3/x\" title=\"From attribute\"></a>";
    let games = games_page::parse(Some(titled), Some(CONSOLE));
    assert_eq!(
        games[0].title.as_deref(),
        Some("From attribute"),
        "with no text the title attribute is used next"
    );
}

// WebManGames.Parse.EmptyAndGarbageGiveNoGames
#[test]
fn parse_empty_and_garbage() {
    assert_eq!(
        games_page::parse(None, Some(CONSOLE)).len(),
        0,
        "a null page gives no games"
    );
    assert_eq!(
        games_page::parse(Some(""), Some(CONSOLE)).len(),
        0,
        "an empty page gives no games"
    );
    assert_eq!(
        games_page::parse(Some("<html>no links</html>"), Some(CONSOLE)).len(),
        0,
        "a page without links gives no games"
    );
    assert_eq!(
        games_page::parse(Some("<a href=\"/mount.ps3/x\">x</a>"), None).len(),
        0,
        "no console address gives no games"
    );
}

// WebManGames.Parse.BrokenMarkupReadsAsFarAsItGoes
#[test]
fn parse_broken_markup() {
    let broken = "<a href=\"/mount.ps3/dev_hdd0/GAMES/A\">Alpha<a href=\"/mount.ps3/dev_hdd0/GAMES/B\">Beta</a>";
    let games = games_page::parse(Some(broken), Some(CONSOLE));

    // The first link has no close tag before the second link opens: it is
    // read up to the first close tag, and the nested link is not split out.
    // The parser keeps the first address and does not throw.
    assert_eq!(
        games.len(),
        1,
        "a link nested in a broken link is not split out"
    );
    assert!(
        games[0].url.ends_with("/GAMES/A"),
        "the first link's address is kept"
    );
}

// WebManGames.Resolve.RelativeLinkUsesConsole
#[test]
fn resolve_relative_link() {
    let url = games_page::try_resolve_mount_url(CONSOLE, "mount.ps3/dev_hdd0/GAMES/X");
    assert!(url.is_some(), "a relative mount link resolves");
    assert_eq!(
        url.as_deref(),
        Some("http://192.168.0.69/mount.ps3/dev_hdd0/GAMES/X"),
        "resolved against the console address"
    );

    let url = games_page::try_resolve_mount_url("192.168.0.69:8080", "/mount.ps3/x");
    assert!(url.is_some(), "a console address with a port is kept");
    assert_eq!(
        url.as_deref(),
        Some("http://192.168.0.69:8080/mount.ps3/x"),
        "port kept in the resolved address"
    );
}

// WebManGames.Resolve.RefusesOtherHost
#[test]
fn resolve_refuses_other_host() {
    assert!(
        games_page::try_resolve_mount_url(CONSOLE, "http://192.168.0.5/mount.ps3/x").is_none(),
        "an absolute link to another host is refused"
    );
    assert!(
        games_page::try_resolve_mount_url(CONSOLE, "http://192.168.0.69/mount.ps3/x").is_some(),
        "an absolute link to the console is accepted"
    );
}

// WebManGames.Resolve.RefusesTraversalAndNonMount
#[test]
fn resolve_refuses_traversal_and_non_mount() {
    assert!(
        games_page::try_resolve_mount_url(CONSOLE, "/mount.ps3/../../etc").is_none(),
        "'..' is refused"
    );
    assert!(
        games_page::try_resolve_mount_url(CONSOLE, "/index.ps3").is_none(),
        "a link that is not a mount command is refused"
    );
    assert!(
        games_page::try_resolve_mount_url(CONSOLE, "/mount.ps3/x\r\nHost: evil").is_none(),
        "a line break in the link is refused"
    );
    assert!(
        games_page::try_resolve_mount_url(CONSOLE, "").is_none(),
        "an empty link is refused"
    );
    assert!(
        games_page::try_resolve_mount_url("", "/mount.ps3/x").is_none(),
        "no console address refuses"
    );
}

// WebManGames.Urls.GamesPlayAndListing
#[test]
fn urls_games_play_and_listing() {
    assert_eq!(
        games_page::games_list_url(CONSOLE),
        format!("http://{CONSOLE}/games.ps3?"),
        "listing address (games.ps3?)"
    );
    assert_eq!(
        games_page::play_url(CONSOLE),
        format!("http://{CONSOLE}/play.ps3?"),
        "play address (play.ps3?)"
    );
}

// ---- Ps3MountCommandChecks, part (1): the pure builder --------------------------------------
// Part (2) — the loopback FakeConsoleServer request-target cases
// (BdExactRequestTarget, IsoExactRequestTarget, PsnExactRequestTarget,
// NotConnectedSendsNothing, NonPs3SendsNothing, RefusedPathSendsNothing) —
// needs sockets and the connection object; deferred to the console layer.

// Ps3Mount.Bd.BuildsEncodedCommand
#[test]
fn bd_builds_encoded_command() {
    let mount = mount_urls::try_build_mount(
        GameKind::Bd,
        Some("127.0.0.1:9"),
        Some("/dev_hdd0/GAMES/Game Name [X]"),
    );
    let (host, command) = mount.expect("BD mount refused");
    assert_eq!(host, "127.0.0.1:9", "BD host");
    assert_eq!(
        command, "mount_ps3//dev_hdd0/GAMES/Game%20Name%20%5BX%5D",
        "BD command"
    );

    let (_, command) = mount_urls::try_build_mount(
        GameKind::Bd,
        Some("127.0.0.1:9"),
        Some("/dev_usb000/GAMEZ/A"),
    )
    .expect("BD mount on USB refused");
    assert_eq!(command, "mount_ps3//dev_usb000/GAMEZ/A", "BD USB command");
}

// Ps3Mount.Iso.BuildsEncodedCommand
#[test]
fn iso_builds_encoded_command() {
    let (_, command) = mount_urls::try_build_mount(
        GameKind::Iso,
        Some("127.0.0.1:9"),
        Some("/dev_hdd0/PS3ISO/Game.iso"),
    )
    .expect("ISO mount refused");
    assert_eq!(
        command, "mount_ps3//dev_hdd0/PS3ISO/Game.iso",
        "ISO command"
    );
}

// Ps3Mount.Psn.BuildsEncodedCommand
#[test]
fn psn_builds_encoded_command() {
    let (_, command) = mount_urls::try_build_mount(
        GameKind::Psn,
        Some("127.0.0.1:9"),
        Some("/dev_usb001/GAMEI/NPUB30001"),
    )
    .expect("PSN mount refused");
    assert_eq!(
        command, "mount_ps3//dev_usb001/GAMEI/NPUB30001",
        "PSN command"
    );
}

// Ps3Mount.Refuses.BadPaths
#[test]
fn refuses_bad_paths() {
    let paths: [Option<&str>; 15] = [
        None,
        Some(""),
        Some("dev_hdd0/GAMES/x"),
        Some("/dev_hdd0/GAMES/"),
        Some("/dev_hdd0/GAMES/.."),
        Some("/dev_hdd0/GAMES/."),
        Some("/dev_hdd0/GAMES/../PS3ISO/x"),
        Some("/dev_hdd0/GAMES/a/b"),
        Some("/dev_hdd0/GAMES/a\\b"),
        Some("/dev_hdd0/GAMES/a\nb"),
        Some("/dev_hdd0/GAMES/a\u{1}b"),
        Some("/dev_hdd0/GAMES/x\u{7F}"),
        Some("/dev_hdd0/PS3ISO/x"),
        Some("/dev_hdd0//GAMES/x"),
        Some("/etc/passwd"),
    ];

    for path in paths {
        let result = mount_urls::try_build_mount(GameKind::Bd, Some("127.0.0.1:9"), path);
        assert!(
            result.is_err(),
            "a bad BD path was accepted: [{path:?}] -> {:?}",
            result.ok().map(|(_, c)| c)
        );
    }
}

// Ps3Mount.Refuses.BadHosts
#[test]
fn refuses_bad_hosts() {
    let addresses: [Option<&str>; 15] = [
        None,
        Some(""),
        Some(" 127.0.0.1"),
        Some("127.0.0.1 "),
        Some("http://127.0.0.1"),
        Some("127.0.0.1/x"),
        Some("user@127.0.0.1"),
        Some("127.0.0.1?x=1"),
        Some("127.0.0.1#x"),
        Some("127.0.0.1:"),
        Some("127.0.0.1:0"),
        Some("127.0.0.1:99999"),
        Some("127.0.0.1:0x9"),
        Some("::1"),
        Some(":9"),
    ];

    for address in addresses {
        let result = mount_urls::try_build_mount(GameKind::Bd, address, Some("/dev_hdd0/GAMES/x"));
        assert!(
            result.is_err(),
            "a bad console address was accepted: [{address:?}]"
        );
    }
}

// ---- Ps3FollowupChecks: the gate and the FTP download hook ---------------------------------
// The two probe cases (ProbeClosedPortIsFalse, ProbeFakeAnswerIsTrueAndReadOnly)
// open sockets; deferred to the console layer.

fn profile(platform: Platform, address: &str) -> ConsoleProfile {
    ConsoleProfile {
        platform,
        address: Some(address.to_string()),
        ..ConsoleProfile::default()
    }
}

// Ps3Presence.Gate.NoProfileNoPopup
#[test]
fn gate_no_profile_no_popup() {
    // connected_profile delegate returns null.
    assert!(
        !presence::popup_gate(None, None, true),
        "a null profile got a popup"
    );
}

// Ps3Presence.Gate.NotConnectedNoPopup
#[test]
fn gate_not_connected_no_popup() {
    // connected_profile returns null, so the webMAN flag is not read at all.
    let profile = profile(Platform::Ps3, "192.0.2.10");
    assert!(
        !presence::popup_gate(Some(&profile), None, true),
        "a profile that is not connected got a popup"
    );
}

// Ps3Presence.Gate.OtherConsoleNoPopup
#[test]
fn gate_other_console_no_popup() {
    let connected = profile(Platform::Ps3, "192.0.2.10");
    let other = profile(Platform::Ps3, "192.0.2.99");
    assert!(
        !presence::popup_gate(Some(&other), Some(&connected), true),
        "a different console got a popup"
    );
}

// Ps3Presence.Gate.XboxNoPopup
#[test]
fn gate_xbox_no_popup() {
    let connected = profile(Platform::Ps3, "192.0.2.10");
    let xbox = profile(Platform::Xbox360, "192.0.2.10");
    assert!(
        !presence::popup_gate(Some(&xbox), Some(&connected), true),
        "an Xbox profile got a webMAN popup"
    );
}

// Ps3Presence.Gate.WebManAbsentNoPopup
#[test]
fn gate_webman_absent_no_popup() {
    let connected = profile(Platform::Ps3, "192.0.2.10");
    assert!(
        !presence::popup_gate(Some(&connected), Some(&connected), false),
        "webMAN was recorded as absent but the popup gate said yes"
    );
}

// Ps3Presence.Gate.SameConsoleWebManPopup
#[test]
fn gate_same_console_webman_popup() {
    // Connected PS3 with webMAN: a different profile object at the same
    // address (trimmed, any case) gets the popup.
    let connected = profile(Platform::Ps3, "192.0.2.10");
    let same = profile(Platform::Ps3, " 192.0.2.10 ");
    assert!(
        presence::popup_gate(Some(&same), Some(&connected), true),
        "the connected console did not get its popup"
    );
}

// Ps3Presence.FtpHook.ReleasesOnlyItsOwner
#[test]
fn ftp_hook_releases_only_its_owner() {
    // The FTP download hook: a registered service sets it; releasing another
    // owner leaves it; releasing the owner clears it. (The C# static is
    // saved and restored by the check; this model has its own registry.)
    let owner = &PS3_HOOK_OWNER_A as *const _ as usize;
    let other = &PS3_HOOK_OWNER_B as *const _ as usize;

    let mut hook = FtpDownloadHook::new();
    hook.register(owner);
    assert!(
        hook.is_set(),
        "RegisterWithAppHost did not set the download hook"
    );

    let cleared = hook.release(other);
    assert!(
        !cleared && hook.is_set(),
        "releasing another owner cleared the download hook"
    );

    let cleared = hook.release(owner);
    assert!(
        cleared && !hook.is_set(),
        "releasing the owner did not clear the download hook"
    );
}

// Owner stand-ins (two distinct services, as the C# FtpService instances).
static PS3_HOOK_OWNER_A: u8 = 0;
static PS3_HOOK_OWNER_B: u8 = 0;

// ---- HardenedXmlChecks ---------------------------------------------------------------------

const DECLARATION: &str = "<?xml version=\"1.0\" encoding=\"UTF-8\"?>";

// A valid title patch on one line, as the server sends it.
const SAMPLE: &str = concat!(
    "<?xml version=\"1.0\" encoding=\"UTF-8\"?>",
    "<titlepatch titleid=\"BLES00000\" status=\"alive\">",
    "<tag name=\"BLES00000\" popup=\"false\" signoff=\"false\">",
    "<package version=\"01.00\" size=\"1000\" sha1sum=\"aa\" url=\"http://a.example/dl/UP0001-BLES00000_00-A.pkg\" ps3_system_ver=\"03.4000\">",
    "<paramsfo><TITLE>Old Game (Update)</TITLE></paramsfo></package>",
    "<package version=\"01.02\" size=\"2048\" sha1sum=\"bb\" url=\"http://a.example/dl/UP0001-BLES00000_00-B.pkg?x=1\" ps3_system_ver=\"04.8800\">",
    "<paramsfo><TITLE>My Game (Demo)</TITLE></paramsfo></package>",
    "</tag></titlepatch>"
);

// The same content pretty-printed, with whitespace between the elements.
const PRETTY_SAMPLE: &str = concat!(
    "<?xml version=\"1.0\" encoding=\"UTF-8\"?>",
    "\r\n",
    "<titlepatch titleid=\"BLES00000\" status=\"alive\">\r\n",
    "  <tag name=\"BLES00000\" popup=\"false\" signoff=\"false\">\r\n",
    "    <package version=\"01.02\" size=\"2048\" sha1sum=\"bb\" url=\"http://a.example/dl/UP0001-BLES00000_00-B.pkg?x=1\" ps3_system_ver=\"04.8800\">\r\n",
    "      <paramsfo><TITLE>My Game (Demo)</TITLE></paramsfo>\r\n",
    "    </package>\r\n",
    "  </tag>\r\n",
    "</titlepatch>\r\n"
);

// A DOCTYPE with an external entity. The path points nowhere, so a resolver
// that fetched it would only fail.
const DOCTYPE_SAMPLE: &str = concat!(
    "<?xml version=\"1.0\"?>",
    "<!DOCTYPE titlepatch [ <!ENTITY ext SYSTEM \"file:///nonexistent-moddeck-selfcheck/secret.xml\"> ]>",
    "<titlepatch titleid=\"&ext;\" status=\"alive\"/>"
);

/// `AssertSamePatch` against the literal values the legacy XmlSerializer read
/// from the sample (the legacy parse itself is a C#-only reference; the
/// field values it produces are pinned here instead). The C# `Tag.Name`,
/// `Tag.Popup` and `Tag.Signoff` fields are not carried by the shared Rust
/// `TitlePatch` model (the parser never uses them), so they are not asserted.
/// The pinned per-package values the legacy `XmlSerializer` read from the
/// one-line sample (package 0) and from the pretty-printed sample (its only
/// package). The C# `Tag.Name`, `Tag.Popup` and `Tag.Signoff` fields are not
/// carried by the shared Rust `TitlePatch` model (the parser never uses them),
/// so they are not asserted.
struct ExpectedPackage {
    version: &'static str,
    size: &'static str,
    sha1sum: &'static str,
    url: &'static str,
    ps3_system_ver: &'static str,
    title: &'static str,
}

const SAMPLE_PACKAGES: [ExpectedPackage; 2] = [
    ExpectedPackage {
        version: "01.00",
        size: "1000",
        sha1sum: "aa",
        url: "http://a.example/dl/UP0001-BLES00000_00-A.pkg",
        ps3_system_ver: "03.4000",
        title: "Old Game (Update)",
    },
    ExpectedPackage {
        version: "01.02",
        size: "2048",
        sha1sum: "bb",
        url: "http://a.example/dl/UP0001-BLES00000_00-B.pkg?x=1",
        ps3_system_ver: "04.8800",
        title: "My Game (Demo)",
    },
];

const PRETTY_SAMPLE_PACKAGES: [ExpectedPackage; 1] = [ExpectedPackage {
    version: "01.02",
    size: "2048",
    sha1sum: "bb",
    url: "http://a.example/dl/UP0001-BLES00000_00-B.pkg?x=1",
    ps3_system_ver: "04.8800",
    title: "My Game (Demo)",
}];

fn assert_same_patch(
    patch: &moddeck_core::game_updates::TitlePatch,
    what: &str,
    expected: &[ExpectedPackage],
) {
    assert!(
        patch.status.as_deref() == Some("alive"),
        "{what}: titlepatch status"
    );
    assert!(
        patch.titleid.as_deref() == Some("BLES00000"),
        "{what}: titlepatch titleid"
    );

    let Some(tag) = &patch.tag else {
        panic!("{what}: tag must be present");
    };
    assert_eq!(tag.package.len(), expected.len(), "{what}: package count");

    for (i, want) in expected.iter().enumerate() {
        let package = &tag.package[i];
        assert_eq!(
            package.version.as_deref(),
            Some(want.version),
            "{what}: package {i} version"
        );
        assert_eq!(
            package.size.as_deref(),
            Some(want.size),
            "{what}: package {i} size"
        );
        assert_eq!(
            package.sha1sum.as_deref(),
            Some(want.sha1sum),
            "{what}: package {i} sha1sum"
        );
        assert_eq!(
            package.url.as_deref(),
            Some(want.url),
            "{what}: package {i} url"
        );
        assert_eq!(
            package.ps3_system_ver.as_deref(),
            Some(want.ps3_system_ver),
            "{what}: package {i} ps3_system_ver"
        );
        assert_eq!(
            package.paramsfo.as_ref().and_then(|p| p.title.as_deref()),
            Some(want.title),
            "{what}: package {i} TITLE"
        );
    }
}

// HardenedXml.Factory.Settings
#[test]
fn factory_settings() {
    let settings = hardened_xml::create(1000).expect("Create(1000) refused");
    assert!(settings.dtd_prohibited, "DtdProcessing should be Prohibit");
    assert_eq!(settings.max_characters, 1000, "MaxCharactersInDocument");
    assert!(settings.resolver.is_none(), "XmlResolver should be null");
    assert!(
        hardened_xml::create(0).is_err(),
        "Create(0) should fail (ArgumentOutOfRangeException in the C#)"
    );
}

// HardenedXml.Factory.SmallLimitRefusesSample
#[test]
fn factory_small_limit() {
    let settings = hardened_xml::create(64).expect("Create(64) refused");
    assert!(
        hardened_xml::read_all_error(SAMPLE, &settings).is_some(),
        "a 64-character limit should refuse the sample"
    );
}

// HardenedXml.TitlePatch.MatchesXmlSerializer
#[test]
fn title_patch_matches() {
    let hardened = hardened_xml::try_parse_hardened(SAMPLE).expect("sample did not parse");
    assert_same_patch(&hardened, "sample", &SAMPLE_PACKAGES);

    // GetCleanTitle and ToRows, against the values the legacy result gave.
    assert_eq!(
        get_clean_title(&hardened).as_deref(),
        Some("My Game"),
        "GetCleanTitle"
    );

    let rows = to_rows(&hardened, None);
    assert_eq!(rows.len(), 2, "ToRows: row count");
    assert_eq!(
        rows[0].url, "http://a.example/dl/UP0001-BLES00000_00-B.pkg?x=1",
        "ToRows: row 0 url"
    );
    assert_eq!(rows[0].sha1, "bb", "ToRows: row 0 sha1");
    assert_eq!(
        rows[0].file_name, "UP0001-BLES00000_00-B.pkg",
        "ToRows: row 0 file name"
    );
    assert_eq!(rows[0].version, "1.02", "ToRows: row 0 version");
    assert_eq!(rows[0].size, "2048 bytes", "ToRows: row 0 size");
    assert_eq!(rows[0].min_firmware, "4.88", "ToRows: row 0 min firmware");
    assert_eq!(
        rows[1].url, "http://a.example/dl/UP0001-BLES00000_00-A.pkg",
        "ToRows: row 1 url"
    );
    assert_eq!(rows[1].version, "1.00", "ToRows: row 1 version");
    // C# MinFirmware("03.4000"): trim leading zeros → "3.4000", then cut to
    // (original length − 3) characters → "3.40" (ServicesSelfCheckBatch2 pins
    // "3.40").
    assert_eq!(rows[1].min_firmware, "3.40", "ToRows: row 1 min firmware");
}

// HardenedXml.TitlePatch.PrettyPrintedMatches
#[test]
fn title_patch_pretty_printed_matches() {
    let hardened = hardened_xml::try_parse_hardened(PRETTY_SAMPLE)
        .expect("pretty-printed sample did not parse");
    assert_same_patch(&hardened, "pretty-printed sample", &PRETTY_SAMPLE_PACKAGES);
}

// HardenedXml.TitlePatch.DoctypeRefused
#[test]
fn title_patch_doctype_refused() {
    assert!(
        hardened_xml::try_parse_hardened(DOCTYPE_SAMPLE).is_none(),
        "a document with a DOCTYPE should give null"
    );

    // The same refusal seen at the reader: the DOCTYPE is rejected before any
    // entity is looked up.
    let settings = hardened_xml::create(hardened_xml::TITLE_PATCH_MAX_CHARACTERS)
        .expect("Create(TitlePatchMaxCharacters) refused");
    assert!(
        hardened_xml::read_all_error(DOCTYPE_SAMPLE, &settings).is_some(),
        "XmlReader should refuse a DOCTYPE"
    );
    assert!(
        settings.resolver.is_none(),
        "no resolver, so the external entity cannot be fetched"
    );
}

// HardenedXml.TitlePatch.OversizeRefused
#[test]
fn title_patch_oversize_refused() {
    let limit = hardened_xml::TITLE_PATCH_MAX_CHARACTERS as usize;

    // Split the sample after its declaration, so a comment can be put in
    // front of the root element.
    let body = &SAMPLE[DECLARATION.len()..];
    let small = format!("{DECLARATION}<!--x-->{body}");
    let oversize = format!("{DECLARATION}<!--{}-->{body}", "a".repeat(limit));

    assert!(
        oversize.len() > limit,
        "the test document must be over the limit"
    );
    assert!(
        hardened_xml::try_parse_hardened(&small).is_some(),
        "a small document should parse"
    );
    assert!(
        hardened_xml::try_parse_hardened(&oversize).is_none(),
        "a document over the limit should give null"
    );
}

const NEWS_DOCTYPE_FEED: &str = concat!(
    "<?xml version=\"1.0\"?>",
    "<!DOCTYPE rss [ <!ENTITY ext SYSTEM \"file:///nonexistent-moddeck-selfcheck/news\"> ]>",
    "<rss><channel><item><title>&ext;</title></item></channel></rss>"
);

const NEWS_NO_DATE_FEED: &str = "<?xml version=\"1.0\"?><rss><channel><item><title>Title</title><description>Text</description></item></channel></rss>";

// HardenedXml.News.DoctypeRefused
#[test]
fn news_doctype_refused() {
    // A news feed with a DOCTYPE is refused by the parser (no entity is
    // fetched), so the load fails cleanly.
    assert!(
        hardened_xml::parse_news(NEWS_DOCTYPE_FEED).is_err(),
        "a news feed with a DOCTYPE should be refused"
    );
}

// HardenedXml.News.MissingDateIsNoDate
#[test]
fn news_missing_date_is_no_date() {
    let entries = hardened_xml::parse_news(NEWS_NO_DATE_FEED).expect("feed should parse");
    assert_eq!(entries.len(), 1, "news entry count");
    assert_eq!(
        entries[0].published, None,
        "a missing pubDate should give no date (DateTime.MinValue)"
    );
    assert_eq!(entries[0].title.as_deref(), Some("Title"));
    assert_eq!(entries[0].description.as_deref(), Some("Text"));
}

// HardenedXml.News.OversizeRefused
#[test]
fn news_oversize_refused() {
    let body = vec![0u8; hardened_xml::MAX_NEWS_BYTES + 1];
    assert!(
        hardened_xml::read_capped(&body).is_err(),
        "a news body over 5 MB should be refused"
    );
    assert!(
        hardened_xml::read_capped(&body[..hardened_xml::MAX_NEWS_BYTES]).is_ok(),
        "a body exactly at the limit is read"
    );
}

// ---- TlsStrictChecks: the pure predicate cases ---------------------------------------------
// Deferred (socket, TLS fixture and runtime state cases): SelfSignedLoopbackRejected,
// LegacyHostExceptionIsHostScoped, HttpClientHandlerSetsCallbackAndTls12,
// HttpClientSelfSignedLoopbackRejected, StrictPolicyStrictValidatorTls12Only,
// OsCaAcceptsCertMatchingPemBundle, OsCaRejectsNonMatchingPemAndBadErrors,
// BtlsNativeEcdsaChainAgainstCaBundleAccepted, BtlsNativeWrongCaBundleRejected,
// BtlsNativeMissingBundleRejectedWithDetail, BtlsNativeGarbageCertRejected.

const SONY_HOST: &str = "a0.ww.np.dl.playstation.net";

// Tls.Strict.LegacyHost.ExactAndCaseInsensitive
#[test]
fn legacy_host_exact_and_case_insensitive() {
    assert!(
        tls_strict::is_legacy_sony_update_host(Some("a0.ww.np.dl.playstation.net")),
        "exact legacy host not matched"
    );
    assert!(
        tls_strict::is_legacy_sony_update_host(Some("A0.WW.NP.DL.PLAYSTATION.NET")),
        "upper-case legacy host not matched"
    );
    assert!(
        tls_strict::is_legacy_sony_update_host(Some("A0.Ww.Np.Dl.PlayStation.Net")),
        "mixed-case legacy host not matched"
    );
}

// Tls.Strict.LegacyHost.RejectsLookalikes
#[test]
fn legacy_host_rejects_lookalikes() {
    let hosts = [
        None,
        Some(""),
        Some(" a0.ww.np.dl.playstation.net"),
        Some("a0.ww.np.dl.playstation.net.evil.example"),
        Some("evil.a0.ww.np.dl.playstation.net"),
        Some("ww.np.dl.playstation.net"),
        Some("playstation.net"),
        Some("a0.ww.np.dl.playstation.net."),
        Some("a0-ww-np-dl-playstation-net"),
        Some("127.0.0.1"),
        Some("localhost"),
    ];
    for host in hosts {
        assert!(
            !tls_strict::is_legacy_sony_update_host(host),
            "host matched but must not match: <{host:?}>"
        );
    }
}

// Tls.Strict.Accept.NoErrorForEveryHost
#[test]
fn accept_no_error_for_every_host() {
    let hosts = [
        Some(SONY_HOST),
        Some("127.0.0.1"),
        Some("db.modco.ie"),
        Some("api.github.com"),
    ];
    for host in hosts {
        assert!(
            tls_strict::is_accepted_certificate_error(host, tls_strict::SSL_POLICY_NONE),
            "no TLS error rejected for <{host:?}>"
        );
    }
}

// Tls.Strict.Accept.ChainErrorOnlyForLegacyHost
#[test]
fn accept_chain_error_only_for_legacy_host() {
    assert!(
        tls_strict::is_accepted_certificate_error(
            Some(SONY_HOST),
            tls_strict::SSL_POLICY_CHAIN_ERRORS
        ),
        "legacy host chain error rejected"
    );
    assert!(
        tls_strict::is_accepted_certificate_error(
            Some("A0.WW.NP.DL.PLAYSTATION.NET"),
            tls_strict::SSL_POLICY_CHAIN_ERRORS
        ),
        "upper-case legacy host chain error rejected"
    );
}

// Tls.Strict.Reject.OtherErrorsEvenForLegacyHost
#[test]
fn reject_other_errors_even_for_legacy_host() {
    let errors = [
        tls_strict::SSL_POLICY_NAME_MISMATCH,
        tls_strict::SSL_POLICY_NOT_AVAILABLE,
        tls_strict::SSL_POLICY_CHAIN_ERRORS | tls_strict::SSL_POLICY_NAME_MISMATCH,
        tls_strict::SSL_POLICY_CHAIN_ERRORS | tls_strict::SSL_POLICY_NOT_AVAILABLE,
    ];
    for error in errors {
        assert!(
            !tls_strict::is_accepted_certificate_error(Some(SONY_HOST), error),
            "legacy host accepted error {error}"
        );
    }
}

// Tls.Strict.Reject.ChainErrorForOtherHosts
#[test]
fn reject_chain_error_for_other_hosts() {
    let hosts = [
        Some("127.0.0.1"),
        Some("a0.ww.np.dl.playstation.net.evil.example"),
        Some("db.modco.ie"),
        None,
    ];
    for host in hosts {
        assert!(
            !tls_strict::is_accepted_certificate_error(host, tls_strict::SSL_POLICY_CHAIN_ERRORS),
            "chain error accepted for <{host:?}>"
        );
    }
}

// Tls.Strict.Callback.PerRequestScopedToHost
#[test]
fn callback_per_request_scoped_to_host() {
    let legacy = tls_strict::certificate_callback_for(SONY_HOST);
    assert!(
        legacy(tls_strict::SSL_POLICY_CHAIN_ERRORS),
        "legacy callback rejected chain error"
    );
    assert!(
        !legacy(tls_strict::SSL_POLICY_NAME_MISMATCH),
        "legacy callback accepted name mismatch"
    );

    let loopback = tls_strict::certificate_callback_for("127.0.0.1");
    assert!(
        !loopback(tls_strict::SSL_POLICY_CHAIN_ERRORS),
        "loopback callback accepted chain error"
    );
}

// Tls.Strict.ChainFallback.NotSupportedAndCryptoGoToNative
#[test]
fn chain_fallback_not_supported_and_crypto_go_to_native() {
    assert!(
        tls_strict::should_fall_back_to_native_btls(Some(ManagedChainException::NotSupported)),
        "NotSupportedException falls back to native BTLS"
    );
    assert!(
        tls_strict::should_fall_back_to_native_btls(Some(
            ManagedChainException::PlatformNotSupported
        )),
        "PlatformNotSupportedException falls back"
    );
    assert!(
        tls_strict::should_fall_back_to_native_btls(Some(ManagedChainException::Cryptographic)),
        "CryptographicException falls back"
    );
}

// Tls.Strict.ChainFallback.OtherErrorsStillFailClosed
#[test]
fn chain_fallback_other_errors_still_fail_closed() {
    assert!(
        !tls_strict::should_fall_back_to_native_btls(Some(ManagedChainException::InvalidOperation)),
        "InvalidOperationException is not caught here"
    );
    assert!(
        !tls_strict::should_fall_back_to_native_btls(Some(ManagedChainException::Io)),
        "IOException is not caught here"
    );
    assert!(
        !tls_strict::should_fall_back_to_native_btls(None),
        "null is not a fallback"
    );
}

// Tls.Strict.BtlsNative.UnavailableMapsToSkip
#[test]
fn btls_native_unavailable_maps_to_skip() {
    assert!(
        tls_strict::is_native_unavailable(Some(
            "DllNotFoundException: Unable to load shared library 'libmono-btls-shared'"
        )),
        "DllNotFound detail not recognised as unavailable"
    );
    assert!(
        tls_strict::is_native_unavailable(Some(
            "EntryPointNotFoundException: mono_btls_x509_store_new"
        )),
        "EntryPointNotFound detail not recognised as unavailable"
    );
    assert!(
        tls_strict::is_native_unavailable(Some("btls-unavailable: no native store")),
        "btls-unavailable token not recognised"
    );
    assert!(
        !tls_strict::is_native_unavailable(Some("chain verify failed: CERT_HAS_EXPIRED")),
        "an ordinary verify failure was treated as unavailable"
    );
    assert!(
        !tls_strict::is_native_unavailable(None),
        "a null detail was treated as unavailable"
    );
    assert!(
        !tls_strict::is_native_unavailable(Some("")),
        "an empty detail was treated as unavailable"
    );
}

// ---- TransferHookChecks --------------------------------------------------------------------

// PS3Hooks.ProbeAllowsGameFolder
#[test]
fn probe_allows_game_folder() {
    assert!(
        transfer_hooks::console_directory_probe_allowed(Some("/dev_hdd0/game/BLUS30001")),
        "a game folder under /dev_hdd0/game is probed"
    );
}

// PS3Hooks.ProbeRefusesGameFolderItself
#[test]
fn probe_refuses_game_folder_itself() {
    assert!(
        !transfer_hooks::console_directory_probe_allowed(Some("/dev_hdd0/game")),
        "the game folder itself is not probed (ConsolePathGuardChecks :87)"
    );
}

// PS3Hooks.ProbeRefusesTraversal
#[test]
fn probe_refuses_traversal() {
    assert!(
        !transfer_hooks::console_directory_probe_allowed(Some("/dev_hdd0/game/..")),
        "'..' as the last segment is refused (ConsolePathGuardChecks :51)"
    );
}

// PS3Hooks.ProbeRefusesEmpty
#[test]
fn probe_refuses_empty() {
    assert!(
        !transfer_hooks::console_directory_probe_allowed(Some("")),
        "an empty path is refused"
    );
    assert!(
        !transfer_hooks::console_directory_probe_allowed(None),
        "a null path is refused"
    );
}

// PS3Hooks.UploadAllowsPackagePath
#[test]
fn upload_allows_package_path() {
    assert!(
        transfer_hooks::console_upload_remote_path_allowed(Some("/dev_hdd0/packages/Game.pkg")),
        "a package file path is allowed (ConsolePathGuardChecks :33)"
    );
}

// PS3Hooks.UploadRefusesTraversal
#[test]
fn upload_refuses_traversal() {
    assert!(
        !transfer_hooks::console_upload_remote_path_allowed(Some(
            "/dev_hdd0/packages/../game/x.pkg"
        )),
        "'..' in a file path is refused (ConsolePathGuardChecks :49)"
    );
}

// PS3Hooks.UploadRefusesDoubleSlash
#[test]
fn upload_refuses_double_slash() {
    assert!(
        !transfer_hooks::console_upload_remote_path_allowed(Some("//dev_hdd0/packages/x.pkg")),
        "a double leading slash is refused (ConsolePathGuardChecks :58)"
    );
}

// PS3Hooks.UploadRefusesEmpty
#[test]
fn upload_refuses_empty() {
    assert!(
        !transfer_hooks::console_upload_remote_path_allowed(Some("")),
        "an empty remote path is refused"
    );
    assert!(
        !transfer_hooks::console_upload_remote_path_allowed(None),
        "a null remote path is refused"
    );
}

// ---- Warnings4bChecks (pure cases) ---------------------------------------------------------
// Deferred (loopback socket cases): Http500IsUnreachable, TimeoutIsUnreachable,
// UpAndMaintenanceBodies.

// Warnings4b.ShowWarningNonBlocking
#[test]
fn show_warning_non_blocking() {
    // In non-blocking mode ShowWarning writes one notice line instead of
    // showing a dialog.
    assert_eq!(
        warnings4b::non_blocking_warning_line("Title", "Message"),
        "TOOL-NOTICE: Title: Message",
        "ShowWarning in non-blocking mode writes one notice line"
    );
}

// Warnings4b.StartupStatusTimeout15s
#[test]
fn startup_status_timeout_15s() {
    assert_eq!(
        warnings4b::DEFAULT_TIMEOUT_SECONDS,
        15,
        "the startup status check default timeout (Q-011)"
    );
}

// Warnings4b.ServerStatusGate
#[test]
fn server_status_gate() {
    use warnings4b::ServerStatus;

    // Only an explicit maintenance signal may request exit (D-63).
    assert!(
        ServerStatus::Up != ServerStatus::Maintenance
            && ServerStatus::Maintenance != ServerStatus::Unreachable
            && ServerStatus::Up != ServerStatus::Unreachable,
        "ServerStatus members must be distinct"
    );

    // An unreachable server must not show maintenance or exit: the call-site
    // expression is "unreachable != ServerStatus.Maintenance" = true.
    let offline = warnings4b::maintenance_gate_decide(true, true);
    assert!(
        !offline.request_exit && !offline.show_maintenance_message,
        "an unreachable server must not show maintenance or exit"
    );

    // An explicit maintenance signal must show the message and request exit:
    // "maintenance != ServerStatus.Maintenance" = false.
    let down = warnings4b::maintenance_gate_decide(true, false);
    assert!(
        down.request_exit && down.show_maintenance_message,
        "an explicit maintenance signal must show the message and request exit"
    );
}

// ---- ConsoleFileWriteChecks ----------------------------------------------------------------
// Every write runs with no FTP client, so no socket is opened and no file is
// written: each write must fail before any network call. The real FTP calls
// are console-layer code.

// ConsoleFileWrite.NoFileServiceWhenDisconnected
#[test]
fn no_file_service_when_disconnected() {
    let connection = Connection::new();
    assert!(
        !connection.is_connected(),
        "A new connection reports connected."
    );
    assert!(
        connection.file_service().is_none(),
        "FileService is not null while disconnected."
    );
}

// ConsoleFileWrite.DeleteFailsWithoutSession
#[test]
fn delete_fails_without_session() {
    let rules = Ps3ConsoleFileServiceRules;

    let result = rules.delete(None);
    assert_eq!(
        result.unwrap_err(),
        WriteFault::NoFtpConnection,
        "Delete folder"
    );

    let result = rules.delete(None);
    assert_eq!(
        result.unwrap_err(),
        WriteFault::NoFtpConnection,
        "Delete file"
    );
}

// ConsoleFileWrite.RenameFailsWithoutSession
#[test]
fn rename_fails_without_session() {
    let rules = Ps3ConsoleFileServiceRules;

    let result = rules.rename(None, Some("BLUS30002"));
    assert_eq!(
        result.unwrap_err(),
        WriteFault::NoFtpConnection,
        "Rename folder"
    );
}

// ConsoleFileWrite.CreateFolderFailsWithoutSession
#[test]
fn create_folder_fails_without_session() {
    let rules = Ps3ConsoleFileServiceRules;

    let result = rules.create_folder(None);
    assert_eq!(
        result.unwrap_err(),
        WriteFault::NoFtpConnection,
        "Create folder"
    );
}

// ConsoleFileWrite.UploadFailsWithoutSession
#[test]
fn upload_fails_without_session() {
    let rules = Ps3ConsoleFileServiceRules;

    let result = rules.upload(None);
    assert_eq!(
        result.unwrap_err(),
        WriteFault::NoFtpConnection,
        "Upload file"
    );
}

// ConsoleFileWrite.RenameRejectsPathAsName
#[test]
fn rename_rejects_path_as_name() {
    let rules = Ps3ConsoleFileServiceRules;

    let result = rules.rename(None, Some("a/b"));
    assert_eq!(
        result.unwrap_err(),
        WriteFault::Refused,
        "RenameAsync accepted a name with a slash."
    );
    assert!(
        rename_name_problem(Some("a/b")).is_err()
            && rename_name_problem(Some("")).is_err()
            && rename_name_problem(None).is_err(),
        "empty names and None are refused too"
    );
    // Audit 056: the name is an FTP RNTO target — CR/LF and other control
    // characters would inject commands into the control stream.
    assert!(rename_name_problem(Some("a\r\nDELE b")).is_err());
    assert!(rename_name_problem(Some("a\u{0}b")).is_err());
    assert!(rename_name_problem(Some("\u{1f}x")).is_err());
    assert!(rename_name_problem(Some("   ")).is_err());
    assert!(rename_name_problem(Some("valid_name.sprx")).is_ok());
}

// ConsoleFileWrite.RemoteGuardOffByDefault
#[test]
fn remote_guard_off_by_default() {
    let guard = RemoteEntryGuard::new(false);
    let rules = Ps3ConsoleFileServiceRules;

    let result = guard.delete(&rules, None, Some("/dev_hdd0/game"), true);
    assert_eq!(
        result.unwrap_err(),
        WriteFault::NoFtpConnection,
        "Guard off, shallow delete"
    );
}

// ConsoleFileWrite.RemoteGuardRefusesShallowWhenOn
#[test]
fn remote_guard_refuses_shallow_when_on() {
    let guard = RemoteEntryGuard::new(true);
    let rules = Ps3ConsoleFileServiceRules;

    let result = guard.delete(&rules, Some(FtpClient), Some("/dev_hdd0/game"), true);
    assert_eq!(
        result.unwrap_err(),
        WriteFault::Refused,
        "Guard on did not refuse /dev_hdd0/game."
    );
}

// ConsoleFileWrite.RemoteGuardAllowsFolderUnderGameWhenOn
#[test]
fn remote_guard_allows_folder_under_game_when_on() {
    let guard = RemoteEntryGuard::new(true);
    let rules = Ps3ConsoleFileServiceRules;

    let result = guard.delete(&rules, None, Some("/dev_hdd0/game/BLUS30001"), true);
    assert_eq!(
        result.unwrap_err(),
        WriteFault::NoFtpConnection,
        "Guard on, game folder delete"
    );
}

// ---- extra module-level pure rules the checks above rely on --------------------------------

#[test]
fn console_file_service_helpers() {
    // NameOf: the entry name of a console path, trailing slashes trimmed.
    assert_eq!(name_of("/dev_hdd0/game/BLUS30001/"), "BLUS30001");
    assert_eq!(name_of("/dev_hdd0/game/BLUS30001"), "BLUS30001");
    assert_eq!(name_of("/dev_hdd0/tmp/a.txt"), "a.txt");

    // GetDrives: the PS3 mounts a file manager is useful on.
    let drives = ps3_drives();
    assert_eq!(
        drives.first().map(String::as_str),
        Some("/dev_hdd0/"),
        "the internal drive is listed first"
    );
    assert!(
        drives.contains(&"/dev_bdvd/".to_string()),
        "the disc drive is listed"
    );
    assert!(
        drives.contains(&"/dev_usb000/".to_string()),
        "the USB ports are listed"
    );
    assert_eq!(drives.len(), 6 + 4, "six fixed mounts and four USB ports");
}
