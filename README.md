<p align="center">
  <img src="assets/moddeck-banner.svg" alt="ModDeck — Independent Linux / Mono Console Mod Manager" width="100%">
</p>

# ModDeck

> **Independent Community Project — Not Affiliated with Arisen Studio**
>
> **ModDeck** is an independent, unofficial Linux/Mono rewrite and port. It is **not** affiliated with, endorsed by, or maintained by the official Arisen Studio project or its authors. Please do not direct ModDeck bug reports or support requests to the official Arisen Studio channels — open issues on [`alyxdeburca/moddeck`](https://github.com/alyxdeburca/moddeck/issues) instead.

**ModDeck** is a native Linux / Mono desktop mod manager and console utility suite for **PlayStation 3** and **Xbox 360**.

## Highlights

- **Main Features:** Browse, filter, inspect, and install mods by game, category, system type, region, version, and status — with FTP / USB transfer workflows and backup support.
- **PlayStation 3:** PKG Store packages, Homebrew, community Resources, Games, Game Saves, Game Cheats, and webMAN / console tools.
- **Xbox 360:** Game Trainers, Homebrew, Game Saves, Game Cheats, Save Resigner, XUID Game Spoofer, and DashLaunch / console utilities.
- **Linux / Mono First:** Rebuilt with stock WinForms controls and a custom dark skin (`OldDarkSkin`) without Windows-only DevExpress or WebView2 dependencies.

## CI & Verification

Builds and automated checks run via GitHub Actions ([`.github/workflows/build-selfcheck-smoke.yml`](.github/workflows/build-selfcheck-smoke.yml)):

1. `SelfCheck` build inside `mono:6.12`
2. Offline self-check runner (including TLS fixture verification under `xvfb`)
3. `Release` build and headless `--smoke` checks
4. Page, dialog, and live-catalogue capture verification

## Origin & Licence

- `src/Arisen Studio Mono/` contains the independent Linux/Mono port (internal C# namespaces and project filenames are retained for build and self-check compatibility).
- `src/Arisen Studio/` contains 41 upstream files from [`ohhsodead/arisen-studio`](https://github.com/ohhsodead/arisen-studio) that the port links against (models, database client definitions, extensions, language resources, and utility icons). Those files remain the work of the upstream authors and are redistributed under the upstream **GNU Affero General Public License v3.0** — see [`LICENSE-UPSTREAM.md`](LICENSE-UPSTREAM.md).

Nothing in this repository is an official release of Arisen Studio.
