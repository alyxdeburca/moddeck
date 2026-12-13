# ModDeck — Feature Status (`TODO`)

This file originally tracked buttons, menu items, and dialogs that were stubbed or blocked under the legacy Linux/Mono WinForms build (`src/ModDeck Mono/`). As of the **Rust + GPUI port (`v1.0.0-beta.1`)**, native Rust TCP/HTTP/IPC transports and interactive GPUI forms have unlocked every functional console and desktop feature across sections 1–5 below (only embedded WebViews remain intentionally external via `xdg-open`).

---

## 1. Xbox 360 Console Connection, Discovery & Transfers
*(Unlocked in Rust via native `moddeck-consoles::xbox360::xbdm` TCP port 731 client and `moddeck-consoles::discovery`.)*

- [x] **Home → `Connect Console` (Xbox 360 profile)** — Native XBDM connection (`XbdmClient::connect`).
- [x] **Library → `Install` / `Uninstall` on Xbox 360 console** — Native streaming `TransferPipeline` (`execute_transfer_streaming` / `execute_uninstall`) running over `XbdmClient` (`sendfile`/`getfile`/`mkdir`/`delete`) with live progress and installed-mod tracking.
- [x] **Sidebar → `File Manager` (Xbox 360 profile)** — Live Xbox 360 directory listing (`dirlist`), drive enumeration (`drivelist`), address bar, upload, download, mkdir, rename, and delete over XBDM.
- [x] **LAN console auto-scan (PS3 / PS4 / Xbox 360)** — Parallel TCP subnet discovery (`moddeck-consoles::discovery::scan_lan_subnet` + `moddeck-cli scan`), wired directly into `Connections` and `SetupWizard` for one-click profile creation.

---

## 2. Xbox 360 Tools & XBDM Commands (`Tools` Tab)
*(Unlocked in Rust via `moddeck-consoles::xbox360::{xbdm, jrpc, stfs, dashlaunch}` with editable GPUI `FormInputs`.)*

- [x] **Tools → `Save Resigner` (Xbox Game Save Resigner)** — Native Rust STFS (`CON `/`PIRS`/`LIVE`) parser, embedded file table listing & extraction (`list_stfs_files` / `extract_stfs_file`), L0 hash-table & header SHA-1 recalculator (`resign_stfs_in_place`), console profile auto-detection (`XbdmClient::list_profiles`), and CLI (`moddeck-cli xbox-resign`).
- [x] **Tools → `Xbox Launcher` (Xbox Game Launcher)** — Launches `.xex` titles over XBDM `magicboot` with editable XEX path and working directory.
- [x] **Tools → `Modules` (Xbox Module Loader)** — Lists loaded `.xex` modules via XBDM (`XbdmClient::list_modules`) and loads new modules via JRPC2 (`XexLoadImage`).
- [x] **Tools → `XUID Spoofer`** — Writes 16-hex XUID directly into Xbox 360 memory via JRPC2/XBDM `setmem`.
- [x] **Tools → `Dashlaunch` (Xbox Dashlaunch Editor)** — Lossless round-trip `launch.ini` parser, full editable `Default` + `plugin1`–`plugin5` + `noupdater`/`liveblock` toggle editor, and XBDM sync (`LaunchIni::read_from_console` / `write_to_console`).
- [x] **Tools → `Xbox Manager` Power (`Soft Reboot`, `Cold Reboot`, `Shutdown`)** — Live XBDM power commands.
- [x] **Tools → `Xbox Screenshot`** — Framebuffer capture over XBDM `screenshot`.
- [x] **Tools → `Neighborhood`** — Read/update console name via XBDM `dbgname`.
- [x] **Tools → `XNotify`** — On-screen HUD notification with selectable icon via JRPC2 `consolefeatures`.

---

## 3. PS3 Memory, PS3MAPI & Screenshot Upload Features
*(Unlocked in Rust via `moddeck-consoles::ps3::{webman, screenshot_upload}`.)*

- [x] **Library → `Game Cheats` & `Game Patches` memory access** — Live PS3MAPI process listing (`/ps3mapi.ps3` / `list_processes`), database cheat entry fetching (`fetch_ps3_game_cheats`), and interactive `getmem` / `setmem` patching directly from the Mod Details modal.
- [x] **Tools → `PS3 Manager` (PS3 Console Manager)** — Live webMAN/PS3MAPI support for:
  - **CELL / RSX Temperatures & Fan %** readout (`/cpursx.ps3`)
  - **Firmware Version** readout (`/ps3mapi.ps3`)
  - **Set IDPS (`Set Console ID`)** (`/setidps.ps3mapi?idps1=...&idps2=...`)
  - **Set PSID** (`/setidps.ps3mapi?psid1=...&psid2=...`)
  - **Buzzer / LED / Notify / Power controls** with editable inputs and selectors
- [x] **Tools → `PS3 Plugins` & `Backups` & `PKGs` & `Game Updates`** — Live FTP editor for `/dev_hdd0/boot_plugins.txt`, local backup file inspection/restore/delete, `/dev_hdd0/packages` inspection/delete, and Sony CDN game update XML lookup + download (`fetch_ps3_game_updates`).
- [x] **Tools → `PS3 Shot` → `Upload Image`** — Configurable HTTPS multipart screenshot uploader (`upload_screenshot`) wired into `Ps3TakeScreenshot` and editable in Settings.

---

## 4. PS4 Console Transfers
*(Unlocked in Rust via `moddeck-consoles::ps4::{Ps4FtpSession, Ps4RemotePkgClient, LocalPkgServer, copy_to_usb}`.)*

- [x] **Library → `Install` / `Uninstall` directly on PS4 console** — Native PS4 Remote Package Installer client (`Ps4RemotePkgClient` on `:12800`: `install_from_urls`, `install_local_pkg` via built-in HTTP/1.1 `Range` server `LocalPkgServer`, `get_task_progress`, `uninstall_game`/`patch`/`dlc`, plus `moddeck-cli ps4-install`), alongside `Ps4FtpSession` File Manager CRUD and safe local USB copy (`copy_to_usb`).

---

## 5. Desktop Shell, Settings & Embedded Web Views

- [x] **Settings → `Integrations` → `Discord Rich Presence`** — Native Linux Unix-socket Discord IPC client (`$XDG_RUNTIME_DIR/discord-ipc-0..9`, `moddeck-consoles::discord`) wired into page navigation, profile switches, and the 15s live `CurrentGamePoller`.
- [x] **Shell & UX Parity** — Full editable `FormInputs` across all modals and Settings paths, virtualized `uniform_list` library tables (7,000+ PKG rows at 120 FPS), Favorites star toggle & filter, live 6-language UI translation, one-click `Apply & Relaunch Now` auto-updater, and global keyboard shortcuts (`Ctrl+F`, `F5`, `Escape`).
- [ ] **Embedded Web Views (`M7Services.WebPages`)** — Intentionally not ported inline (PLAN.md §7 / R10); external links and submission forms open cleanly in the system browser via `xdg-open`.
