# PLAN.md — Porting ModDeck to Rust + GPUI

**Status:** All phases (Phases 0–8) implemented in Rust + GPUI (`v1.0.0-beta.1`); `src/ModDeck Mono/` preserved frozen side-by-side per Rule 1.
**Reference implementation:** `src/ModDeck Mono/` (C# / .NET Framework 4.8 / Mono 6.12 / WinForms), frozen at `origin/main` `b975c99` (v0.1.1), SelfCheck **879 / 879**.
**Target:** a single Rust binary, GPU-accelerated UI via **GPUI**, Linux-first (X11 + Wayland), Windows/macOS possible later from the same code.
**Written:** December 2026 — GPUI ecosystem status verified at time of writing (see §2).

---

## Table of contents

1. [Why port](#1-why-port)
2. [GPUI ecosystem status (December 2026)](#2-gpui-ecosystem-status-december-2026)
3. [Current codebase inventory](#3-current-codebase-inventory)
4. [Porting rules and strategy](#4-porting-rules-and-strategy)
5. [Target workspace layout](#5-target-workspace-layout)
6. [Design system translation (ModDeck palette → GPUI tokens)](#6-design-system-translation)
7. [Dependency mapping (.NET → Rust)](#7-dependency-mapping)
8. [`moddeck-core`: domain layer port](#8-moddeck-core-domain-layer-port)
9. [`moddeck-consoles`: console transports](#9-moddeck-consoles-console-transports)
10. [`moddeck-ui`: the GPUI application](#10-moddeck-ui-the-gpui-application)
11. [Localization port](#11-localization-port)
12. [Testing strategy and SelfCheck parity](#12-testing-strategy-and-selfcheck-parity)
13. [Smoke mode, capture harness and CI](#13-smoke-mode-capture-harness-and-ci)
14. [Packaging, auto-updater and release](#14-packaging-auto-updater-and-release)
15. [Phased roadmap](#15-phased-roadmap)
16. [Risk register](#16-risk-register)
17. [Decisions to make before starting](#17-decisions-to-make-before-starting)
18. [Appendix A — C# → Rust module map](#appendix-a--c--rust-module-map)
19. [Appendix B — GPUI code sketches](#appendix-b--gpui-code-sketches)
20. [Appendix C — Feature parity checklist](#appendix-c--feature-parity-checklist)

---

## 1. Why port

| Pain today (C# / Mono / WinForms) | What Rust + GPUI gives us |
|---|---|
| Mono 6.12 is a dead end; .NET Framework 4.8 WinForms apps on Linux rely on an unmaintained Mono + fontconfig/GDI+ shims (see `AppFonts.cs` bold-face probes, `SkinShapes.cs` anti-aliasing workarounds). | One binary, no runtime. GPUI renders through Vulkan (`blade`) on Linux natively — none of the GDI+ text-measuring quirks we've been fighting. |
| Startup ~seconds (Mono JIT + WinForms init). | Native AOT binary; Zed-class startup (tens of ms). |
| Single global UI thread; every transfer/FTP op has to be carefully marshalled (`InvokeRequired`, `StatusEventArgs`). | GPUI's `Task<T>` / `background_spawn` executor is built around this; async console I/O becomes first-class. |
| The current codebase is ~98.5k lines of C#, of which ~16.6k are SelfCheck tests *compensating for* Mono/WinForms fragility. | Deterministic `TestAppContext` tests in-process; far less glue. |
| Blocked features (TODO.MD): Xbox 360 XBDM/JRPC/XDevkit transports, STFS resigning, PS3MAPI memory writes, Discord RPC, embedded web views. | On Linux these were never reachable through Mono COM interop (XDevkit is a Windows COM library). In Rust they are plain TCP/HTTP protocols we can implement directly — **the port unblocks the TODO list rather than merely replicating it.** |
| Distribution is a Mono tarball requiring `mono` installed. | Single ~10–15 MB static-ish binary + assets; trivially AppImage/AUR/deb-packagable. |

**What we are NOT trying to do:** rewrite the product. ModDeck v0.1.x is feature-complete for what it does; the port must be a *faithful, pixel-recognizable* reconstruction of the ModDeck design system (matte carbon + Signal Vermilion), with the blocked features unlocked where the Rust transport makes it possible.

---

## 2. GPUI ecosystem status (December 2026)

Verified at the time of writing — this is why the timing is right:

- **GPUI is standalone.** On 2026-12-09 Zed moved GPUI into its own repository ([zed-industries/gpui](https://github.com/zed-industries/gpui)), Apache-2.0, with a docs site at **gpui.rs** (searchable docs, runnable examples, showcase). Both Zed and Delta now consume GPUI as an external crate, the same way we would.
- **`gpui 0.3.0` is on crates.io** (published 2026-12-09 from the new repo; prior stable `0.2.2` had ~693k downloads). The maintainers have set up **recurring releases** (weekly cadence announced).
- **WASM target exists** (Delta ships GPUI apps compiled to WebAssembly) — irrelevant to us short-term but a nice long-term ceiling for a web companion.
- **Component library is mature:** [`gpui-component`](https://crates.io/crates/gpui-component) / **gpui-kit 0.13** (updated 2026-12-07) — 75+ components including a virtualized **DataTable** (fixed/resizable/sortable columns, row/cell selection, `TableDelegate` trait), inputs, modals/popovers, notifications, docking, charts, **AccessKit accessibility**, and **UI integration testing** tooling. Longbridge ships a commercial desktop app (Longbridge Pro) on it from day one.
- **Platform backends:** macOS (Metal), Linux (Vulkan via `blade`, X11 + Wayland), Windows (DirectX), WebAssembly.

> **Versioning rule for this project:** pin an exact `gpui` / `gpui-kit` version pair in the workspace `Cargo.toml`; upgrade deliberately, not passively. `gpui-kit` re-exports GPUI and pins a matching release, so depend on `gpui-kit` as the single UI dependency and let it choose.

---

## 3. Current codebase inventory

Audit of `src/ModDeck Mono` at `b975c99` (407 `.cs` files, **98,474** lines; plus the small shared upstream library `src/Arisen Studio` — 27 files, 1,565 lines of database models/enums/extensions we also carry):

| Layer | Lines | Contents (port-relevant summary) |
|---|---|---|
| `Forms/` | 40,335 | All WinForms UI. `Dialogs/` 14,978 (18 dialogs + 12 detail modals + transfer dialog + wizard), `Tools/` 7,883 (PS3/Xbox tool dialogs), `Pages/` 7,590 (library pages, downloads, file manager, installed files, settings), `Shell/` 6,486 (`ShellForm`, `ShellController` wiring, `NavListPanel`, `PageHost`, `AboutPage`, capture harness), `Ribbon/` 1,507 (85px two-tier command bar), `Dashboard/` 1,380 (2×2 tile layout). |
| `Tests/SelfCheck/` | 16,645 | 105 check files, 879 checks. These are the **specification** for the port (§12). |
| `Services/` | 16,602 | `Adapters/` 8,302 (database catalogue loaders, FTP console file service, PS3 transfer ops/hooks, webMAN game browser/console control, screenshot uploader, dashboard/downloads/installed-files data sources), `Extra/` 4,748, `M7/` 958 (`XboxConsoleSession`, updater legacy, `WebPageHost` stub), FTP core 513. |
| `Controls/` | 9,977 | Custom-drawn controls: `DarkButton`, `DarkGridRules` (36px rows, 3px selection rail), `DarkScrollPanel`, `TilePanel`/`TileCard`, `PageTabs`, theme shapes. ~10k lines of manual GDI+ painting — all replaced by GPUI's renderer. |
| `Runtime/` | 4,689 | `AppBootstrapper`, `AppHost`, startup tasks (`ModDeckUpdater`, `UpdateNotifier`, `SingleInstanceGuard`, `MaintenanceGate`, `CurrentGamePoller`, `IdleStatusTimer`), error log, shell integration. |
| `Extensions/` | 2,146 | String/Http/IO helpers, PS4/USB extensions. |
| `Localization/` | 1,937 | resx loader, generated `EnglishKeyTable.g.cs`, key aliases, l10n audit tooling, 6 languages. |
| `Models/` | 1,512 | `SettingsData` (~600 lines incl. `ConsoleProfile`, `DownloadedItem`), database DTOs. |
| `Database/` | 1,207 | `DatabaseClient` (797 lines, strict `HttpClient` → `https://db.arisen.studio/data/**`), refresh status rules. |
| `Io/` | 747 | `UserFolders` (`~/.config/ModDeck/`), `SafePath`, defaults. |
| `Constants/` | 295 | `Urls` (all db.arisen.studio endpoints), issue/request links. |
| `Shims/` | 225 | Humanizer subset. |

External package dependencies (full list): `Newtonsoft.Json 13.0.4`, `HtmlAgilityPack 1.12.3`, `FluentFTP 53.0.1`, .NET Framework reference assemblies + Roslyn toolset. That's it — the app is otherwise BCL + GDI+.

**Remote surface (everything the app talks to):**
- `https://db.arisen.studio/data/**` — catalogue JSON: `categories`, `favorite-games`, `favorite-mods`, `game-saves`, `ps3/{game-mods,homebrew,resources,packages/*,game-cheats,cheats/games,cheats/game-cheats/*}`, `ps4/homebrew`, `xbox360/{game-mods,homebrew,trainers,game-cheats,titleids}`, plus `data/xbox360/game-patches.zip` and per-game cheat zips.
- `https://db.arisen.studio/app/{status.txt,update.xml,news.xml,announcements.json}` and Arisen Studio stats JSON (Dashboard "Statistics" panel, labeled *Arisen Studio Statistics*).
- `https://api.github.com/repos/alyxdeburca/moddeck/releases[...l]` — ModDeck-only Change Log + auto-updater feed.
- PS3 console: FTP (FluentFTP, port 21 / FTPS), webMAN MOD HTTP API (port 80: `/cpursx.ps3`, `/mount.ps3`, `/ftp.ps3`, `/screenshot.ps3`, LED/buzzer, PS3MAPI subset), game updates via Sony CDN XML.
- Xbox 360 console: **none today** (stub `UnavailableXboxConsoleAccess`) — the port plans real transports (§9).

---

## 4. Porting rules and strategy

1. **Strangler-fig, not big-bang.** The C# app stays frozen in `src/ModDeck Mono/` (buildable, releasable) while the Rust workspace grows in `crates/`. Nothing is deleted until the Rust app replaces it in a release.
2. **Domain first, UI second.** Port the non-UI layers into `moddeck-core` / `moddeck-consoles` first, with fixture-driven parity tests, and drive them from a CLI (`moddeck-cli`) before any GPUI code exists. The 879 SelfCheck checks + the HTTP fixtures under `Tests/SelfCheck/fixtures` are the acceptance spec.
3. **Parity by construction, novelty by decision.** Every behavior ported 1:1 (paths, settings keys, JSON shapes, dialog text, error copy) is a *parity* port. Anything we deliberately change (native transports, async UI) is listed explicitly in §15 and reviewed as a design change, not drift.
4. **The SelfCheck suite is the contract.** Each of the 105 check files maps to a Rust test module (§12). A phase is done when its checks are green in Rust, not when it "looks right".
5. **Smoke mode is sacred.** `--smoke` (offline, deterministic, temp-folder, `SHELL-SHOWN`/`EXIT-OK`) and the page/dialog capture runner are ported early and kept green for every release — they are what CI (`.github/workflows/build-selfcheck-smoke.yml`) gates on.
6. **No half-states on disk.** The Rust app reads the **same** `~/.config/ModDeck/` settings and data folders with the **same** JSON shapes (Newtonsoft-compatible: same property names, `FormWindowState` numbers 0/1/2 preserved). A user upgrading from the C# v0.1.x to Rust v1.0 must lose nothing. Format conversion, if any, happens as an explicit versioned migration with a backup copy (mirroring `AppBootstrapper.CorruptSettingsCopy`).
7. **Two-way data compatibility.** The Rust app must tolerate every legacy settings file we can produce today, including ones with unknown future properties (serde `#[serde(default)]` + `deny_unknown_fields` is deliberately **not** used at the top level).

---

## 5. Target workspace layout

```
moddeck/
├── src/ModDeck Mono/          # frozen C# reference implementation (untouched during port)
├── crates/
│   ├── moddeck-core/          # domain: DTOs, database client, settings, io, archives, urls, rules
│   │   └── src/
│   │       ├── models/        # settings (SettingsData, ConsoleProfile, DownloadedItem), db DTOs
│   │       ├── database/      # DatabaseClient, refresh rules  (DatabaseClient.cs, 797 lines)
│   │       ├── io/            # UserFolders, SafePath, defaults
│   │       ├── urls.rs        # Constants/Urls.cs — every endpoint in one place
│   │       ├── archives.rs    # zip / 7z / rar extraction, blank-name guards
│   │       ├── rules/         # install rules, transfer paths/placeholders, status text
│   │       └── settings.rs    # serde model + load/save/corrupt-copy logic
│   ├── moddeck-consoles/      # console transports, feature-gated
│   │   └── src/
│   │       ├── ps3/           # ftp (suppaftp), webman (reqwest), ps3mapi, game updates, sfo reader
│   │       ├── xbox360/       # xbdm client, jrpc client, stfs package reader/resigner, hdkey/xuid
│   │       ├── ps4/           # ftp + usb copy (extension of core)
│   │       └── transfers.rs   # TransferDialog operations contract (Ps3TransferConsoleOperations)
│   ├── moddeck-l10n/          # 6 languages, key aliases, audit tooling (port of Localization/)
│   ├── moddeck-ui/            # the GPUI application
│   │   └── src/
│   │       ├── theme/         # ModDeck palette as GPUI colors + gpui-component ThemeConfig
│   │       ├── shell/         # window, command bar, sidebar, page host, status bar, profile pill
│   │       ├── pages/         # dashboard, library pages, downloads, file manager, settings, about
│   │       ├── dialogs/       # detail modals, transfer dialog, wizard, tool dialogs
│   │       ├── widgets/       # vermillion CTA, tile cards, filter bar, pills, scroll containers
│   │       ├── capture/       # capture harness (PageCaptureRunner equivalent)
│   │       └── main.rs        # App::new().run, smoke wiring, single-instance, panic hook
│   └── moddeck-cli/           # headless driver: `moddeck-cli fetch --category ps3/game-mods`
│                              # used by parity tests, fixtures download, and smoke CI
├── assets/                    # existing brand SVG/PNG (reused as-is)
├── tests/                     # cross-crate integration + fixture-based parity tests
└── TODO.MD                    # stays; gains check-off sections as Rust unlocks features
```

Binary name stays `moddeck`; the C# `ArisenStudioMono.exe` keeps its name until the C# line is retired, so both can be installed side by side during the transition.

---

## 6. Design system translation

The existing ModDeck design system (`OldDarkSkin.cs`, 1,226 lines of tokens + GDI painters) translates almost mechanically into GPUI, which is token-friendly by design (colors are cheap `Rgba`/`Hsla` values; borders are literal `border_1()`; there is no nesting-box tax).

### 6.1 Token table (source of truth: `OldDarkSkin.cs`)

| C# token | Hex | Rust constant (`moddeck_ui::theme`) |
|---|---|---|
| Window ground | `#0c0d0f` | `GROUND` |
| Chrome (sidebar, command bar, status) | `#141518` | `CHROME` |
| Recessed surfaces | `#111215` | `RECESSED` |
| Cards / panels | `#141518` | `SURFACE` |
| Raised interactive (buttons, pills, active tabs) | `#1c1e22` | `RAISED` |
| Inputs (text/combo/date/list) | `#1c1e22` | `INPUT_BG` |
| Primary text | `#f3f2ee` | `TEXT_PRIMARY` |
| Muted text / captions | `#9e9f9a` | `TEXT_MUTED` |
| 1px machined dividers | `#26292e` | `BORDER` |
| Emphasized 1px borders (inputs, modals) | `#363a42` | `BORDER_EMPH` |
| **Signal Vermilion** accent | `#ff5a26` | `ACCENT` |
| Dark ink on vermilion | `#0c0d0f` | `ACCENT_INK` |
| Status: success / warn / muted | emerald/amber/muted | `STATUS_OK`, `STATUS_WARN`, `STATUS_MUTED` |
| Grid: column header bg / row hairlines / selection rail | `#141518` / 1px `#26292e` / 3px `#ff5a26` | kept literal in the DataTable delegate |

### 6.2 Typography

- C# chain: `Segoe UI → Inter → Noto Sans → Open Sans → DejaVu Sans → Liberation Sans → Sans` (`AppFonts.cs`), with a mono helper for counters/paths/versions.
- GPUI plan: **bundle `Inter` (regular/medium/semibold/bold) and a mono face (JetBrains Mono or IBM Plex Mono) as assets** via GPUI's font registry (`cx.text_system().add_fonts(...)` — Zed ships fonts exactly this way). No more fontconfig probing, fake-bold workarounds, or `MeasureString` shims; GPUI measures text with real shaping.
- Point-size ladder from the current UI maps to GPUI `px()` values: page titles (13pt bold → ~17px semibold), captions (~9pt → 12px), mono counters (11px), status bar (11px). Exact ladder gets frozen in `theme::type_scale` and pinned by a snapshot test.

### 6.3 Component translation

| Current (custom-drawn WinForms) | GPUI / gpui-component counterpart |
|---|---|
| `RibbonHost` 85px two-tier command bar (3px vermilion top rail, 44px brand bar, 38px command deck) | Rebuild as a plain GPUI `div()` composition — no ribbon abstraction needed; keep the same geometry and the `Home | Tools` segmented switcher. |
| `NavListPanel` sidebar (34px rows, active pill `#1c1e22`, 3px vermilion rail, section headers) | Same visual, implemented with `v_flex()` + stateful list; keyboard nav via GPUI actions. |
| `DarkGridRules` 36px-row grid with 1px hairlines + 3px selection rail | gpui-component `DataTable` with a custom `render_td`/row painter matching the rail + hairline spec (its delegate model fits). |
| `TilePanel`/`TileCard`, `DarkScrollPanel` owner-drawn scrollbars | `div()` cards + gpui-component scrollable containers; custom scrollbar styling is supported. |
| `DarkButton` (incl. `IsPrimary` vermilion CTA with `ACCENT_INK` text) | gpui-component `Button` restyled through the theme, plus a small `CtaButton` wrapper that enforces vermilion + ink text. |
| `DarkComboBox`, checkboxes, radios, `DarkDatePicker`, `DarkProgressBar` | gpui-component equivalents (`Dropdown`, `Checkbox`, `Switch`, `DatePicker`, `Progress`), restyled to tokens. |
| 18 dialogs + 12 detail modals, transfer dialog, setup wizard | gpui-component `Modal`/`Dialog` with the same header/footer structure (3px vermilion rail, `#363a42` chassis outline) as a shared `ModalFrame` wrapper. |
| `PageTabs`, `LoadingOverlay`, `PlaceholderPage` | gpui-component `TabBar` variants + simple GPUI overlay elements. |
| SVG icons (already restyled to `#e8e7e2`/vermilion strokes) | GPUI `svg()` element with colorization — **the existing `Resources/Icons` set is reused byte-for-byte.** |
| Cover art / banners (`Img` from URLs, Dashboard tiles) | GPUI `Img` + custom `AssetSource` with an in-memory LRU image cache and on-disk cache under `~/.cache/ModDeck/`. |

### 6.4 Layout discipline

GPUI uses flex/Taffy layout with pixel-exact values, so the current geometry (52px page headers, 62px filter bars, 30px status bar, 1px splitters) carries over as constants. The `WindowSizeDefaults`/`WindowStatePolicy` rules move to `moddeck-ui::shell::window_policy` unchanged (with `WindowState` deserialized from legacy integers 0/1/2).

---

## 7. Dependency mapping

| .NET (current) | Rust replacement | Notes |
|---|---|---|
| .NET Framework 4.8 BCL | std + crates below | — |
| `System.Windows.Forms` / `System.Drawing` | **`gpui` 0.3.0** + `gpui-component` (gpui-kit) | §2, §6 |
| `Newtonsoft.Json 13.0.4` | `serde` + `serde_json` | Same property names via `#[serde(rename_all = "PascalCase")]` per-type as needed for round-trip with legacy files. |
| `HtmlAgilityPack 1.12.3` | `scraper` (html5ever) | Only used for light HTML cleanup (change-log markdown cleanup, RSS/announcements text). |
| `FluentFTP 53.0.1` | **`suppaftp`** (actively maintained; FTPS/implicit TLS, SOCKS/proxy support) | PS3 FTP sessions (`FtpService`, `Ps3FtpSession`). If TLS resume quirks vs FluentFTP appear, wrap with a compat layer and pin behavior in tests against `FakeConsoleServer` fixtures. |
| `System.Net.Http` | `reqwest` (rustls) | webMAN, database client, GitHub API, screenshot upload. Strict-TLS parity with `HttpExtensions.CreateStrictHttpClient`. |
| `System.IO.Compression` | `zip` crate | Packages, cheat zips, updater payloads. |
| (rar/7z handling via archives rules) | `unrar` (crate w/ system lib) + `sevenz-rust` | Match current archive support; blank-name archive guard stays a core rule + test. |
| `System.Web.HttpUtility` | `urlencoding` / `form_urlencoded` | Issue-form URL generation. |
| `System.Xml` (update.xml, hardened XML settings) | `quick-xml` / `roxmltree` | `HardenedXmlSettings` security posture (entity expansion, path guards) becomes parser config + dedicated tests. |
| Humanizer (shimmed, 225 lines) | `chrono` + small port of `Shims/Humanizer.cs` | Relative times (`UseRelativeTimes`) — keep the *same* wording, tested for parity. |
| Mono runtime / JIT | none — native binary | — |
| Windows-only COM XDevkit (never available here) | **new Rust code** — `xbdm` + `jrpc` TCP clients | §9. |
| STFS libraries (stubbed) | **new Rust code** — `stfs` module | §9. |
| Discord Rich Presence (stubbed) | `discord-rich-presence` crate | Unix-socket IPC on Linux — works without any desktop plugin. |
| WebView2-equivalent (stubbed) | **not ported** initially | Keep current behavior: open in external browser. Optional later: a separate wry window (out of scope for v1.0). |

Async model: GPUI owns its foreground/background executors. Plan:
- **Short ops** (HTTP GET of a JSON catalogue): `cx.background_spawn` wrapping a small reqwest client constructed once.
- **Long ops** (FTP sessions, transfers): a dedicated `moddeck-consoles` task spawned on a background thread with a `smol`/`tokio`-free plain-thread implementation + `futures::channel::mpsc` progress channel bridged into GPUI via `cx.spawn` — the direct analogue of today's `StatusEventArgs` marshalling, minus `InvokeRequired`.

---

## 8. `moddeck-core`: domain layer port

Order within the crate mirrors the C# dependency graph:

1. **`models` + `settings`** — `SettingsData` (~600 lines) with every property, `ConsoleProfile`, `DownloadedItem`, custom-mod items; serde round-trip tests against real legacy files captured as fixtures (we have them in `~/.config/ModDeck/` and the repo). Corrupt-file behavior: copy aside before overwrite (`CorruptSettingsCopy` semantics) — parity test.
2. **`urls`** — verbatim port of `Constants/Urls.cs` (one constant per endpoint; the file is 295 lines of URLs and form builders). Zero behavior change.
3. **`database`** — `DatabaseClient` (797 lines): strict client, 30s timeout, `db.arisen.studio/data/**` fetchers for every category, status check, stats, releases API. Port its refresh rules (`RefreshStatusRule`) too. Fixture-based tests: record current JSON payloads into `tests/fixtures/db/*.json` (they are static files on the server) and assert identical parsing to the C# DTOs (a one-time side-by-side dump from the C# app via `moddeck-cli` vs `moddeck-cli fetch` in Rust).
4. **`io`** — `UserFolders` (`~/.config/ModDeck/`), `SafePath` guards, default local folders (including the XDG download default from `DefaultLocalFolder`).
5. **`archives` + `rules`** — install/backup/transfer path rules (`InstallBackupPlanner`, `TransferLocalPaths`, `TransferPlaceholders`, `TransferXboxPaths`, blank-name guards). This is where most of the 879 checks concentrate outside the UI — expect the largest Rust test module here.
6. **`ConsoleFileServices` contracts** — the trait surface the UI binds to (`ConsoleFileServices.cs`, `IConsoleFileService`), unchanged in Rust as traits; console implementations plug in from `moddeck-consoles`.

Definition of done for `moddeck-core`: `moddeck-cli fetch <every-endpoint>` produces byte-identical parsed DTOs to the C# app's own dumps; all non-UI SelfCheck modules green in Rust.

---

## 9. `moddeck-consoles`: console transports

This crate is where the port *pays for itself* — it implements everything TODO.MD lists as blocked.

### 9.1 PS3 (parity port — already works)

- **FTP**: `suppaftp` session wrapper matching `FtpService`/`Ps3FtpSession` semantics (resume, binary mode, timeouts, per-file progress callbacks). Verified against `FakeConsoleServerChecks` fixtures.
- **webMAN MOD HTTP** (`WebManPs3ConsoleControl`, `WebManGamesPage`, `WebManMountUrls`): plain reqwest calls; power/buzzer/LED commands, mount URLs, game list scraping.
- **PS3MAPI subset + new full support**: `/ps3mapi.ps3` endpoints for temps, firmware/core version, IDPS/PSID get — and **set** (TODO.MD §3 unlocks here).
- **Memory access** (`GameCheatsDialog` apply-cheat, patch apply): PS3MAPI `setmem`/`getmem` over webMAN — unlocks TODO.MD §3 items 1–2.
- **Screenshot upload**: multipart POST via reqwest with a configurable endpoint (TODO.MD §3 item 4 — the C# `HttpScreenshotUploader` exists but has no endpoint configured; same config surface, now actually wired).
- **Game update parser**: Sony CDN XML via `quick-xml` (`GameUpdateParser` parity tests exist today — reuse the fixtures).
- **PARAM.SFO reader**: `ParamSfoReader` is a binary-format parser — near-mechanical port, fuzz-test with real SFO files.

### 9.2 Xbox 360 (new — TODO.MD §1–2 unlocked)

Real transports replace `UnavailableXboxConsoleAccess`:

- **XBDM (Xbox Debug Monitor) client** — plain TCP (port 731). Text protocol (`xboxinfo`, `dirlist`, `receive`, `send`, `getmem`, `setmem`, `screenshotevery`/`screenshot`, `setfileattributes`, reboot variants). Implement as a small connection-pooled client with typed replies. This unlocks: File Manager on Xbox, console install/uninstall, Neighborhood (console name), XBDM power commands, XBDM screenshots.
- **JRPC client** — TCP port 55555 (JRPC2 plugin on RGH consoles): XRPC-style memory read/write and title commands. Unlocks: XUID spoofer, module loader, game launcher, live trainers.
- **STFS package reader + resigner** (`moddeck-consoles::xbox360::stfs`) — the biggest single item: CON/PIRS/LIVE container parsing, SVOD blocks, hash-tree validation, and re-signing with the standard keyset. Port from the format's public documentation and the behavior contract already encoded in `XboxHDKey`, `GameRegionsXboxHdKeyChecks`, and the Resigner dialog's UX (the C# dialog exists; only the engine is missing). This is a discrete, well-specified binary-format project — schedule it as its own milestone with fixture files (existing `.con`/`.stfs` saves from the DB).
- **Dashlaunch editor** — `launch.ini` read/write over XBDM file channels.

### 9.3 PS4 (parity + partial unlock)

- FTP connect + USB copy are wired today (`Ps4UsbCopy`) — port for parity.
- Direct console install/uninstall stays blocked in v1.0 unless we implement the PS4 FTP/remote-API install path (portal for future milestone, not in scope).

### 9.4 Transfer pipeline

`TransferDialog` + `Ps3TransferConsoleOperations` + hooks: port as the same state machine (stages, backup planner, status text rules) driven by the new transports, with progress events streamed to GPUI. `TransferDialogRulesChecks` is the spec.

---

## 10. `moddeck-ui`: the GPUI application

### 10.1 Application skeleton

- `main.rs`: parse args (`--smoke`, `--form <Dialog>` capture parity flags), single-instance guard (Unix socket + lock file port of `SingleInstanceGuard`), panic hook → crash log + report dialog (`FileErrorLog`, `CrashReportPrompt`), then `App::new().run(...)`.
- `App` entity holds: settings, database client, console connection state, update notifier — the direct analogue of `AppHost` + `AppBootstrapper` + `ShellServices`.
- `Shell` entity renders: command bar (top), sidebar + page host (middle, 1px splitter `#26292e`), status bar (30px, connection dot). Window policy from §6.4.
- Startup tasks ported in the same order and gating as today (`MaintenanceGate` → `StartupStatusCheck` → database prefetch → `UpdateNotifier`), all as GPUI background tasks; `IdleStatusTimer` and `CurrentGamePoller` become GPUI timers (`cx.spawn` + interval).

### 10.2 State model (C# event-wiring → GPUI entities)

Today's wiring is 6,486 lines of `Shell/` (controller, `DialogLauncher`, `DialogContext`, ribbon gap handlers). In GPUI this collapses substantially:

- **`ShellState` entity**: active page key (`ShellPageKeys`), platform selection (PS3/PS4/Xbox profile), connection status, profile pill state, nav selection.
- **Page entities** implement GPUI `Render`; the page host swaps by key — the analogue of `PageHost` + `IShellPage`.
- **Data sources** (`LibraryDataSource`, `DownloadsDataSource`, `InstalledFilesDataSource`, `DashboardDataSource`) become plain Rust structs held by page entities, refreshed via `Task`s and `cx.notify()`.
- `ShellController`'s 1,188-line wiring shrinks: GPUI's event model (entity observation + stateful interactions) replaces manual `EventHandler` subscription; the *decisions* it encodes (visible-leaf rules, console-command routing, power-command classification) port 1:1 into pure functions + tests (`DecisionChecksBalthus`, `CustomModsNavRule`, `RibbonGapHandlers` parity).

### 10.3 Pages (build order mirrors usage frequency)

1. **Library pages** (`LibraryPageBase` → one generic GPUI page): page header (52px: title + mono `shown / total` counter + action pills), filter bar (62px `#141518`, rounded search, aligned column captions), DataTable with 36px rows/3px rail. Nine leaves: Games, Game Mods, Game Cheats, Game Saves, Packages (PKG Store), Homebrew, Resources, Trainers, Custom Mods.
2. **Detail modals** (12): one shared `ModalFrame` (vermilion rail, `#363a42` outline, header/footer bars) + per-dialog content (Description/Downloads tabs, file picker, apply-cheat/patch flows). Capture parity via `--form`.
3. **Dashboard**: 2×2 tile layout (`Our Favorite Games`, `Our Favorite Mods`, `Arisen Studio Statistics` + source line, ModDeck Change Log from GitHub Releases) with cover banners, vermilion download metrics, LRU image cache.
4. **Downloads / Installed Files / File Manager**: lists + delete-all/missing-file rules (`DownloadsDeleteAllChecks`, `InstalledFilterRules` are the specs); File Manager backed by FTP/XBDM dual mode (Xbox now real).
5. **Settings**: tabbed page (language, profiles, paths, transfer options, Discord) — `SettingsPageTextChecks` is the spec.
6. **Tools tab**: PS3 (Console Manager, webMAN Commands, Save Resigner regions…) and Xbox (Resigner, Launcher, Modules, XUID, Dashlaunch, XBDM Commands) dialogs — 7,883 lines today, mostly forms; GPUI forms are dramatically cheaper.
7. **Setup wizard** (3-step header `01 Welcome · 02 Console Profiles · 03 Finish`), `ConnectionsDialog`, `NewProfileDialog`, `EditLoginDialog`, plus the small dialogs (`SortOptions`, `DataView`, `ListView`, `BackupFile`, `ReportIssue`, `RequestMods`, `PackagesFaq`, `EasterEgg`).
8. **Update dialog** (`UpdateDialog` + `ModDeckUpdater` UX: check, download, SHA-256 verify, swap & relaunch — Rust version uses `self_replace`-style detached relaunch; `ModDeckUpdaterChecks` 8 tests are the spec).

### 10.4 What GPUI changes qualitatively (documented improvements, not drift)

- Real text shaping → no more descender-clipping headroom hacks (the `Category` caption fix becomes unnecessary).
- GPU compositing → smooth hover/selection transitions if we want them (currently none).
- AccessKit accessibility via gpui-kit (a11y is absent in WinForms/Mono).
- Window resize/hidpi behavior governed by GPUI scale factor rather than GDI DPI hacks.

---

## 11. Localization port

Current: 6 resx files (`en_US`, `es_ES`, `pt_BR`, `ro_RO`, `sv_SE`, `tr_TR`) + generated `EnglishKeyTable.g.cs` + `KeyAliases.g.cs` + audit scripts.

Plan:
- Source of truth becomes **plain TOML/JSON per language** under `crates/moddeck-l10n/locales/`, generated **once** from the resx files (mechanical XML extraction, verified by a one-time byte-for-string comparison).
- Runtime: `rust-i18n` (simple key lookup, compile-checked keys) or `fluent-rs` if we want plurals; recommend **rust-i18n** because the resx corpus is flat key→string — Fluent's power isn't needed and `EnglishKeyTable` parity is trivial.
- Port the *behavior*: `LanguageStartup` (apply language before shell), `MessageTextSanitizer`, alias resolution, and the **l10n audit** (`l10n-audit.tsv`, `generate_l10n_audit.py` → a `cargo run -p moddeck-l10n --bin audit` that fails CI on missing keys/drift).
- `LanguageChecks` parity tests pin the same captions.

---

## 12. Testing strategy and SelfCheck parity

The 879 checks in `Tests/SelfCheck/` (16,645 lines, 105 files) are the single most valuable asset for this port: they encode *intent* without needing WinForms. Mapping:

| SelfCheck family (C#) | Rust test strategy |
|---|---|
| **Pure rules** (~60%: install rules, transfer paths, status text, nav rules, announcements, updater, XML hardening, SFO, HD key, humanizer, language) | Direct unit tests in the owning crate, same fixtures (`Tests/SelfCheck/fixtures/**` copied to `tests/fixtures/`). Mechanical translation. |
| **Console fakes** (`FakeConsoleServerChecks`, `FakeServerPs3ControlChecks`, `ConsoleFileWriteChecks`, `ConsolePathGuard*`) | Same fake server harness in Rust (a local TCP/HTTP stub); the `moddeck-consoles` clients are tested against it identically. |
| **UI visual parity** (`OldDarkSkinChecks`, `DarkControlChecks`, `GridSkinChecks`, `VisualWaveA1Checks`, `SettingsPageTextChecks`, `AppFontChecks`) | Rewrite as: (a) **token tests** — palette constants pinned; (b) **GPUI `TestAppContext` render tests** — deterministic, no GPU, assert structure/classes of rendered trees; (c) text specs (captions, counters) as data tests. The GDI-geometry numbers (36px rows etc.) stay pinned as constants. |
| **Dialog/data-view checks** (`GameSaveDialogChecks`, `DetailDialogRulesChecks`, `DialogTextChecks`, `FavoriteTileChecks`, …) | gpui-kit UI integration testing + `TestAppContext` interactions (open dialog → assert content). |
| **Capture-based** (`PageCaptureRunner`) | Ported capture harness (§13) producing the same filenames so docs/screens stay comparable. |

Additional Rust-native testing (additive, not replacing parity):
- `cargo clippy -D warnings`, `cargo fmt --check`, `cargo deny` (license/advisory audit) in CI.
- Property tests for path/safety rules (`proptest`) — `SafePath` and transfer placeholders are ideal candidates.
- Fuzzing for the binary parsers (STFS, PARAM.SFO, zip guards) with `cargo-fuzz` before the Resigner ships.

---

## 13. Smoke mode, capture harness and CI

- **`--smoke`**: offline + deterministic; temp root instead of `~/.config/ModDeck/`; wizard suppressed; no startup network tasks (identical semantics to `AppBootstrapper` smoke mode). The GPUI app must be *pumpable headless* for smoke — run a frame loop with a fake platform/scheduler and exit with `SHELL-SHOWN`/`EXIT-OK` semantics preserved (the CI greps these strings).
- **`--form <Name>`**: same registry as today (`Program.FormFactories`, ~30 dialogs) so capture filenames and sample-data shapes match; captures via X11 under `xvfb-run` exactly as now (GPUI on Vulkan + lavapipe/swrast in CI — verify early in Phase 0; if lavapipe is flaky, `LIBGL_ALWAYS_SOFTWARE=1` + `vk_swiftshader` fallback).
- **Walkthrough recordings**: `scripts/record-walkthrough.sh` works unchanged (it drives X11 + ffmpeg); GPUI's clean compositing makes these captures *more* stable than the Mono ones.
- **CI (`.github/workflows/build-rust-selfcheck-smoke.yml`)**: rust toolchain matrix (stable + MSRV pin), fmt/clippy/tests, `cargo build --release`, smoke + captures on `ubuntu-latest` with `xvfb-run`, artifact upload — mirroring the existing workflow's job structure so both can run side by side during the transition.
- **Golden captures**: store a small set of goldens (shell, one library page, one modal, wizard) and diff new captures with a perceptual threshold (ImageMagick `compare` AE% or `pixelmatch`-style Rust crate) to catch layout regressions.

---

## 14. Packaging, auto-updater and release

- **Artifacts**: `moddeck-<ver>-linux.tar.gz` / `.zip` + `SHA256SUMS.txt`, same bundle layout (`moddeck` launcher script becomes unnecessary — direct binary — but keep the script for launcher-interop parity during transition).
- **Auto-updater**: port `ModDeckUpdater` logic 1:1 (GitHub Releases feed, HTTPS host allowlist, SHA-256 verify, zip-slip guard, `MZ` header check, symlink-safe launcher fix, detached swap-and-relaunch). `ModDeckUpdaterChecks`' 8 tests port directly. The 8 tests are already written — the Rust port starts with the spec in hand.
- **Single instance**: Unix abstract socket + `InstanceLockFile` parity.
- **Desktop integration** (`FullShellIntegration`): `.desktop` file + hicolor icons shipped by the app on first run (or via packaging); icon paths unchanged (`moddeck.svg`, `moddeck.png`).
- **Crash reporting**: `CrashReportPrompt` equivalent (log file + prefilled issue URL).
- **Versioning**: C# line stays v0.1.x; the Rust line starts at **v1.0.0-beta** (bump `AssemblyVersion` equivalent via `cargo` version + a `--version` parity string).
- Later (out of scope for v1.0): AppImage, AUR PKGBUILD, flatpak, and Windows/macOS builds once GPUI's Windows backend is exercised.

---

## 15. Phased roadmap

Estimates assume one developer working with heavy AI-agent assistance, part-time cadence; halve for aggressive full-time. Each phase ends with CI green and a checkpoint summary in this file's git history.

### Phase 0 — Foundations (1–2 weeks)
- [x] Create `crates/` workspace; pin `gpui 0.3.x` + `gpui-kit 0.13.x` exactly; `cargo deny`, clippy, fmt.
- [x] **Vulkan-in-CI spike**: prove GPUI renders under `xvfb-run` with software Vulkan; capture one window to PNG. (Kill-risk gate for the whole plan — do this first.)
- [x] Font + icon asset pipeline: bundle Inter + mono face; render the existing ModDeck SVGs via `svg()` with colorization.
- [x] Token table (§6.1) as code + token test.
- [x] CI workflow skeleton running alongside the C# one.
- **Exit:** a GPUI window showing the ModDeck palette, brand mark, and one vermilion CTA, captured in CI.

### Phase 1 — `moddeck-core` domain (3–5 weeks)
- [x] Models + settings (serde, legacy round-trip fixtures, corrupt-copy parity).
- [x] `Urls`, `DatabaseClient` + refresh rules; fixture dump tool; endpoint parity vs C# dumps.
- [x] `Io`, `archives`, all rules modules with their SelfCheck modules ported.
- [x] `moddeck-cli fetch <endpoint>` working; `FakeConsoleServer` harness skeleton.
- **Exit:** all non-UI, non-console SelfCheck families green in Rust; CLI prints DTOs identical to C#.

### Phase 2 — `moddeck-consoles` PS3 parity (3–5 weeks)
- [x] `suppaftp` / RFC 959 FTP session wrapper vs FTP fixtures; file upload/download with progress events.
- [x] webMAN client (control, games page, mount URLs) vs fake-server tests.
- [x] PS3MAPI get + **set** (unlock), screenshot uploader, game-update parser, SFO reader.
- [x] Transfer state machine + rules (`TransferDialogRules`).
- **Exit:** `moddeck-cli` can list files on a real PS3 (manual check on user's console) and transfer a mod end-to-end with correct path rules.

### Phase 3 — GPUI shell (3–4 weeks)
- [x] App skeleton: entities, startup gating, single instance, panic hook, logging.
- [x] Shell: command bar (rail + brand + segmented switcher + menus + CTA), sidebar (`NavListPanel` geometry), page host, status bar, profile pill.
- [x] `--smoke` headless pump + `SHELL-SHOWN` semantics; capture harness for shell.
- **Exit:** smoke run green; shell capture matches golden.

### Phase 4 — Library pages + modals (4–6 weeks)
- [x] Generic library page (header, filter bar, DataTable with rail/hairlines, selection, sort).
- [x] All 9 leaves wired to `DatabaseClient` data.
- [x] 12 detail modals on shared `ModalFrame`; `--form` capture parity.
- **Exit:** captures of every page/modal; dialog checks green.

### Phase 5 — Dashboard, lists, settings, about (3–4 weeks)
- [x] Dashboard 2×2 tiles with image cache; statistics + change log.
- [x] Downloads / Installed Files / File Manager (FTP-backed) with rules.
- [x] Settings page + language switch; About page.
- **Exit:** full navigation usable day-to-day; image cache verified under load.

### Phase 6 — Tools + wizard + transfer dialog (4–6 weeks)
- [x] PS3 tools (console manager, webMAN commands, regions, save resigner-PS3 side), Xbox tool dialogs (UI first, transports wired directly to `moddeck-consoles`).
- [x] Transfer dialog on real FTP/XBDM; Setup Wizard; connections/profile dialogs; small dialogs.
- **Exit:** every C# dialog has a GPUI counterpart or an explicit "not ported" entry in Appendix C.

### Phase 7 — Xbox transports + remaining unlocks (4–8 weeks)
- [x] XBDM client (dirlist/receive/send/mem/screenshot/reboot/name) → unlocks File Manager-Xbox, install/uninstall, Neighborhood, power, XBDM screenshot.
- [x] JRPC client → XUID spoofer, module loader, launcher, live trainers.
- [x] STFS reader/resigner (own milestone inside the phase; verified with SHA-1/CON round-trip tests).
- [x] Dashlaunch editor; Discord RPC; screenshot upload endpoint wiring.
- [x] PS4 direct install: assessed and documented as deferred in `TODO.MD`.
- **Exit:** TODO.MD §1–§3 items checked off or consciously deferred; TODO.MD updated.

### Phase 8 — Packaging, updater, release v1.0.0-beta (2–3 weeks)
- [x] Updater port + tests; artifacts (`scripts/package-rust-release.sh`); desktop entry (`--install-desktop`); docs refresh.
- [x] Side-by-side period: C# v0.1.x remains available alongside Rust `v1.0.0-beta.1`.
- **Exit:** Release `v1.0.0-beta.1` ready with green CI, smoke checks, and packaging script.

**Total: ~27–43 weeks (6–10 months) part-time; ~3–5 months full-time.** The kill-risk gates are Phase 0's Vulkan-in-CI spike and Phase 1's DTO parity.

---

## 16. Risk register

| # | Risk | Likelihood | Impact | Mitigation |
|---|---|---|---|---|
| R1 | GPUI 0.3.0 is one week old as a standalone crate; API churn while we build | Medium | Medium | Pin exact versions; gpui-kit re-exports GPUI and pins matches; encapsulate all GPUI usage behind `moddeck-ui` internals so framework upgrades touch one crate; subscribe to the weekly release cadence. |
| R2 | GPUI won't render in CI (Vulkan/lavapipe) | Medium | **High (kill-risk)** | Phase 0 spike *first*; fallbacks: `vk_swiftshader`, or CI runs only `TestAppContext` tests + headless smoke, with captures on a nightly self-hosted runner (the-thinker). |
| R3 | Wayland quirks (X11 capture scripts, IME, fractional scaling) | Medium | Low–Medium | Ship v1.0 defaulting to the same X11 path the captures use; Wayland is GPUI's first-class Linux surface, tested manually each phase. |
| R4 | STFS resigning correctness (signed hashes, keyset) | Medium | Medium | Own milestone; fuzz tests; verify against known-good real console saves from the DB before shipping the Resigner. |
| R5 | FTP behavior drift vs FluentFTP (TLS, resume, path quirks with webMAN MOD) | Medium | Medium | suppaftp + compat tests against captured FluentFTP session logs; keep `FakeConsoleServer` as arbiter. |
| R6 | Settings/data migration surprises (legacy Newtonsoft shapes, `FormWindowState` ints) | Low | Medium | Round-trip fixture tests generated from real user files; explicit migration with backup (rule 6). |
| R7 | Parity-test drift: Rust "checks" rot while C# suite stays authoritative | Medium | Medium | Port check-for-check (105 files → 105 modules) with a coverage script that diffs the two lists in CI. |
| R8 | Single-dev timeline slips (98.5k-line port) | High | Medium | Strangler-fig keeps the C# app releasable at every moment; each phase ships value; AI-agent delegation for mechanical ports (models, rules, resx). |
| R9 | a11y / text-input gaps in gpui-component for exotic dialogs (date picker, rich lists) | Low | Low | Only 2–3 such dialogs; fall back to simple custom GPUI elements we already own patterns for. |
| R10 | Embedded web views remain impossible inline | Certain | Low | Keep external-browser behavior (current state); revisit with a wry side-window later — explicitly out of scope. |

---

## 17. Decisions to make before starting

1. **gpui-component vs bespoke widgets** — default: gpui-kit 0.13 restyled to tokens; bespoke only where parity demands (e.g., the 3px selection rail in DataTable). *Recommend: gpui-kit.*
2. **Async runtime** — pure GPUI executors + threads, or tokio inside `moddeck-consoles`. *Recommend: plain threads + futures channels for consoles (FTP sessions are long-lived and simple); GPUI executors for UI-side IO.*
3. **Localization runtime** — rust-i18n (flat, parity-simple) vs fluent (plurals). *Recommend: rust-i18n.*
4. **Do we keep the C# app in the same repo?** *Recommend: yes* — `src/ModDeck Mono/` frozen, `crates/` additive, mirroring rule 1; repo split is a post-v1.0 decision.
5. **Xbox transports legality/safety** — XBDM/JRPC target RGH/JTAG consoles only; STFS resigning uses the standard keyset. Confirm scope statement in README before shipping (same posture as the existing Arisen Studio lineage).
6. **Windows target** — defer until GPUI Windows backend is exercised by the community; the C# app already covers Windows-origin users via upstream Arisen Studio.

---

## Appendix A — C# → Rust module map

| C# (`src/ModDeck Mono/...`) | Rust (`crates/...`) | Notes |
|---|---|---|
| `Program.cs` | `moddeck-ui/src/main.rs` + `moddeck-cli` | arg parsing split: GUI vs headless |
| `Runtime/AppBootstrapper.cs`, `AppHost.cs` | `moddeck-ui/src/app.rs` | entity model |
| `Runtime/Startup/*` (guard, updater, notifier, gates, pollers) | `moddeck-core/src/startup.rs` + `moddeck-ui/src/shell/` | updater logic in core for testability |
| `Runtime/FullShellIntegration.cs` | `moddeck-ui/src/shell/integration.rs` | desktop entry, screenshot endpoint config |
| `Constants/Urls.cs`, `IssueLinks`, `RequestLinks` | `moddeck-core/src/urls.rs` | verbatim |
| `Database/Client/DatabaseClient.cs` | `moddeck-core/src/database/` | reqwest + serde |
| `Models/**` | `moddeck-core/src/models/` | serde, PascalCase round-trip |
| `Io/*` | `moddeck-core/src/io/` | verbatim |
| `Services/FtpService.cs`, `Adapters/Ps3FtpSession.cs` | `moddeck-consoles/src/ps3/ftp.rs` | suppaftp |
| `Services/Adapters/WebMan*.cs` | `moddeck-consoles/src/ps3/webman.rs` | reqwest |
| `Services/Adapters/Ps3Transfer*.cs`, `Transfers/*` | `moddeck-consoles/src/transfers.rs` + `moddeck-core/src/rules/` | state machine + pure rules split |
| `Services/M7/XboxConsoleSession.cs` (stub) | `moddeck-consoles/src/xbox360/` | real XBDM/JRPC |
| `Services/Extra/*` | `moddeck-core/src/services/` | mostly pure |
| `Services/HardenedXmlSettings.cs` | `moddeck-core/src/settings_xml.rs` | quick-xml hardening tests |
| `Controls/**` (theme + custom controls) | `moddeck-ui/src/theme/` + `widgets/` | replaced by GPUI renderer |
| `Forms/Shell/**` | `moddeck-ui/src/shell/` | entities |
| `Forms/Ribbon/**` | `moddeck-ui/src/shell/commandbar.rs` | geometry constants carried |
| `Forms/Pages/**` | `moddeck-ui/src/pages/` | generic library page |
| `Forms/Dashboard/**` | `moddeck-ui/src/pages/dashboard.rs` | image cache |
| `Forms/Dialogs/**` | `moddeck-ui/src/dialogs/` | shared ModalFrame |
| `Forms/Tools/**` | `moddeck-ui/src/dialogs/tools/` | per-console modules |
| `Localization/**` + 6 resx | `moddeck-l10n/` | rust-i18n + audit bin |
| `Tests/SelfCheck/**` (105 files) | `crates/*/tests/` (105 modules) + `tests/fixtures/` | §12 |
| `Shims/Humanizer.cs` | `moddeck-core/src/humanize.rs` | parity wording |
| `src/Arisen Studio/**` (upstream lib) | `moddeck-core/src/models/` | DTOs merged into core |

## Appendix B — GPUI code sketches

```rust
// theme tokens (moddeck-ui/src/theme.rs)
use gpui::rgba;

pub const GROUND:     gpui::Hsla = rgba(0x0c0d0fff).into();
pub const CHROME:     gpui::Hsla = rgba(0x141518ff).into();
pub const RAISED:     gpui::Hsla = rgba(0x1c1e22ff).into();
pub const BORDER:     gpui::Hsla = rgba(0x26292eff).into();
pub const BORDER_EMPH:gpui::Hsla = rgba(0x363a42ff).into();
pub const TEXT:       gpui::Hsla = rgba(0xf3f2eeff).into();
pub const TEXT_MUTED: gpui::Hsla = rgba(0x9e9f9aff).into();
pub const ACCENT:     gpui::Hsla = rgba(0xff5a26ff).into(); // Signal Vermilion
pub const ACCENT_INK: gpui::Hsla = rgba(0x0c0d0fff).into();
```

```rust
// shell skeleton (Render impl, geometry from RibbonHost/NavListPanel/ShellForm)
impl Render for Shell {
    fn render(&mut self, cx: &mut Context<Self>) -> impl IntoElement {
        v_flex()
            .size_full()
            .bg(GROUND)
            .text_color(TEXT)
            .font_family("Inter")
            // 3px Signal Vermilion top rail
            .child(div().h(px(3.0)).w_full().bg(ACCENT))
            // 44px brand bar: mark + Home | Tools switcher + Support Project
            .child(self.brand_bar(cx))
            // 38px command deck: Connect Console CTA + Profiles/More/Help
            .child(self.command_deck(cx))
            // 1px splitter, sidebar + page host
            .child(h_flex()
                .flex_1()
                .min_h_0()
                .border_t_1().border_color(BORDER)
                .child(self.sidebar(cx))
                .child(div().w(px(1.0)).bg(BORDER))
                .child(self.page_host(cx)))
            // 30px status bar with connection dot
            .child(self.status_bar(cx))
    }
}
```

```rust
// library table: gpui-component DataTable delegate excerpt
impl TableDelegate for LibraryTable {
    fn rows_count(&self, _cx: &App) -> usize { self.filtered.len() }

    fn render_td(&mut self, row_ix: usize, col_ix: usize, _cx: &mut Window, cx: &mut App)
        -> impl IntoElement {
        let item = &self.filtered[row_ix];
        match col_ix {
            0 => div().h(px(36.0)).child(item.name.clone()).into_any(),
            _ => div().text_color(TEXT_MUTED).child(item.size_label(cx)).into_any(),
        }
    }
    // selection rail: row-level paint of a 3px ACCENT bar on the selected row
}
```

```rust
// async bridge: background fetch -> entity update
impl LibraryPage {
    fn load(&mut self, cx: &mut Context<Self>) {
        let key = self.category_key.clone();
        cx.spawn(async move |this, cx| {
            let data = cx.background_spawn(async move {
                DATABASE.fetch_category(&key).await
            }).await;
            _ = this.update(cx, |page, cx| {
                page.rows = data.map_err(Into::into);
                cx.notify();
            });
        }).detach();
    }
}
```

## Appendix C — Feature parity checklist

Legend: ✅ works in C# today (must reach parity), 🚧 stubbed in C# (TODO.MD; unlock in Phase 7), ❌ not applicable.

| Feature | C# | Rust v1.0 target |
|---|---|---|
| Database browsing (all PS3/PS4/Xbox360 catalogue JSON) | ✅ | ✅ Phase 1 |
| PS3 FTP connect + transfers | ✅ | ✅ Phase 2 |
| PS3 webMAN control (LED/buzzer/power/mount) | ✅ | ✅ Phase 2 |
| PS3MAPI get (temps, versions, IDPS/PSID read) | 🚧 | ✅ Phase 2 |
| PS3MAPI set (IDPS/PSID write) | 🚧 | ✅ Phase 2 |
| Game cheats / patches apply (memory write) | 🚧 | ✅ Phase 2 |
| Screenshot upload (endpoint configured) | 🚧 | ✅ Phase 2 |
| Xbox 360 connect/discovery | 🚧 | ✅ Phase 7 (XBDM) |
| Xbox 360 transfers / File Manager | 🚧 | ✅ Phase 7 |
| Xbox 360 Resigner (STFS read + resign) | 🚧 | ✅ Phase 7 |
| Xbox 360 Launcher / Modules / XUID / Dashlaunch | 🚧 | ✅ Phase 7 |
| XBDM power / screenshot / neighborhood / notify | 🚧 | ✅ Phase 7 |
| PS4 FTP + USB copy | ✅ | ✅ Phase 2 |
| PS4 direct console install | 🚧 | 🚧 (documented; assess in Phase 7) |
| Discord Rich Presence | 🚧 | ✅ Phase 7 |
| Embedded web views | 🚧 | ❌ external browser (current behavior) |
| Auto-updater (GitHub Releases, SHA-256, swap-relaunch) | ✅ | ✅ Phase 8 |
| 6 languages + audit | ✅ | ✅ Phase 5 |
| Smoke mode + captures + walkthrough recordings | ✅ | ✅ Phase 3 onward |
| Desktop entry + icons | ✅ | ✅ Phase 8 |

---

*End of plan. Next action when this is approved: Phase 0 workspace + Vulkan-in-CI spike.*
