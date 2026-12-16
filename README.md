<p align="center">
  <img src="assets/moddeck-banner.svg" alt="ModDeck by ModCo — Native console mod manager" width="100%">
</p>

# ModDeck

**ModDeck** is a native cross-platform desktop mod manager and console utility suite built by **[ModCo](https://modco.ie/)** in **Rust + GPUI** for **PlayStation 3**, **PlayStation 4**, and **Xbox 360**.

- **Website & downloads:** [modco.ie/deck](https://modco.ie/deck)
- **Catalogue:** 22,470+ indexed console mods, packages, homebrew, trainers, saves, and cheats via `db.modco.ie`
- **Installers:** Standalone single-file downloads for **Linux** (`.AppImage`), **macOS Apple Silicon** (`.dmg`), and **Windows** (`-setup.exe`) on [GitHub Releases](https://github.com/alyxdeburca/moddeck/releases/latest)

## Features

- **Unified Library & Transfers:** Browse, filter, inspect, favorite, download, and install mods by game, category, system type, region, version, and status, with direct LAN transfer and backup workflows.
- **PlayStation 3 (CFW / HEN):** Game Mods (SPRX / EBOOT), PKG Store with RAP licences, Homebrew, Resources, Game Saves, 883-game PS3MAPI Game Cheats, and webMAN MOD utilities over FTP and HTTP.
- **PlayStation 4 (GoldHEN):** Stream catalogued or local `.pkg` files directly to GoldHEN Remote Package Installer (`:12800`) or stage onto USB storage.
- **Xbox 360 (RGH / JTAG):** Game Mods, Homebrew, Aurora Trainers over XBDM + JRPC2, DashLaunch `launch.ini` editor, XUID Game Spoofer, Xbox HD Key calculator, and local STFS Save Resigner.
- **Console File Manager:** Dual-pane drive browser across `/dev_hdd0` and `Hdd1` with upload, download, rename, delete, and backup actions.
- **Native Rust + GPUI:** GPU-accelerated interface with built-in self-updater, 6 embedded languages, and zero Mono / Electron runtime dependencies.

## Workspace Layout

- `crates/moddeck-core` — database client (`db.modco.ie`), settings, localization, transfer/backup rules, STFS / Xbox HD key / PS3 update parsers.
- `crates/moddeck-net` — FTP, webMAN MOD, PS3MAPI, GoldHEN RPI, XBDM, and JRPC2 console protocol clients.
- `crates/moddeck-ui` — GPUI desktop application (`moddeck`).
- `crates/moddeck-cli` — command-line catalogue, diagnostics, and l10n audit tool (`moddeck-cli`).
- `docs/` — ModCo (`modco.ie`) and ModDeck (`modco.ie/deck`) static site.

## Building from Source

```bash
cargo test --workspace
cargo build --workspace --release
```

On Linux, install X11/Vulkan/font development packages (`pkg-config`, `libfontconfig1-dev`, `libfreetype6-dev`, `libxkbcommon-dev`, `libxkbcommon-x11-dev`, `libxcb1-dev`, `libxcb-render0-dev`, `libxcb-shm0-dev`, `libxcb-xfixes0-dev`, `libvulkan1`).

## Licence

ModDeck is free, open-source software licensed under the **GNU Affero General Public License v3.0**; see [`LICENSE.md`](LICENSE.md).
