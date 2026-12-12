<p align="center">
  <img src="assets/moddeck-banner.svg" alt="ModDeck: Independent Linux and Mono console mod manager" width="100%">
</p>

# ModDeck

**ModDeck** is a native Linux and Mono desktop mod manager and console utility suite for **PlayStation 3** and **Xbox 360**, **based on [Arisen Studio](https://github.com/ohhsodead/arisen-studio)** and powered by the Arisen Studio mod database.

> **Based on Arisen Studio — Independent Community Port**
>
> **ModDeck** is an independent, unofficial Linux and Mono port based on [`ohhsodead/arisen-studio`](https://github.com/ohhsodead/arisen-studio). It is **not** affiliated with, endorsed by, or maintained by the official Arisen Studio project or its authors. Open ModDeck bug reports and support questions on [`alyxdeburca/moddeck`](https://github.com/alyxdeburca/moddeck/issues) rather than official Arisen Studio channels.

## What it does

- **Main Features:** Browse, filter, inspect, and install mods by game, category, system type, region, version, and status, with FTP and USB transfer workflows and backup support.
- **PlayStation 3:** PKG Store packages, Homebrew, community Resources, Games, Game Saves, Game Cheats, and webMAN console utilities.
- **Xbox 360:** Game Trainers, Homebrew, Game Saves, Game Cheats, Save Resigner, XUID Game Spoofer, and DashLaunch console utilities.
- **Linux and Mono native UI:** Rebuilt with stock WinForms controls and a custom dark skin (`OldDarkSkin`), with no Windows-only DevExpress or WebView2 dependencies.

## CI and Verification

Builds and automated checks run via GitHub Actions ([`.github/workflows/build-selfcheck-smoke.yml`](.github/workflows/build-selfcheck-smoke.yml)):

1. `SelfCheck` build inside `mono:6.12`
2. Offline self-check runner (including TLS fixture verification under `xvfb`)
3. `Release` build and headless `--smoke` checks
4. Page, dialog, and live-catalogue capture verification

## Origin and Licence

- `src/ModDeck Mono/` contains the independent Linux/Mono port (internal C# namespaces and project filenames are retained for build and self-check compatibility).
- `src/Arisen Studio/` contains 41 upstream files from [`ohhsodead/arisen-studio`](https://github.com/ohhsodead/arisen-studio) that the port links against (models, database client definitions, extensions, language resources, and utility icons). Those files remain the work of the upstream authors and are redistributed under the upstream **GNU Affero General Public License v3.0**; see [`LICENSE-UPSTREAM.md`](LICENSE-UPSTREAM.md).

Nothing in this repository is an official release of Arisen Studio.
