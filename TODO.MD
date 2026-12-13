# ModDeck — Feature Status (`TODO`)

This file originally tracked buttons, menu items, and dialogs that were stubbed or blocked under the legacy Linux/Mono WinForms build (`src/ModDeck Mono/`). As of the **Rust + GPUI port (`v1.0.0-beta.1`, Phases 0–8)**, native Rust TCP/HTTP/IPC transports have unlocked sections 1, 2, 3, and 5 below.

---

## 1. Xbox 360 Console Connection, Discovery & Transfers
*(Unlocked in Rust via native `moddeck-consoles::xbox360::xbdm` TCP port 731 client implementing `ConsoleFileService`.)*

- [x] **Home → `Connect Console` (Xbox 360 profile)** — Native XBDM connection (`XbdmClient::connect`).
- [x] **Library → `Install` / `Uninstall` on Xbox 360 console** — Native `TransferPipeline` running over `XbdmClient` (`sendfile`/`getfile`/`mkdir`/`delete`).
- [x] **Sidebar → `File Manager` (Xbox 360 profile)** — Live Xbox 360 directory listing (`dirlist`), drive enumeration (`drivelist`), navigation, and deletion over XBDM.
- [ ] **LAN broadcast auto-scan for Xbox consoles** — Manual profile IP entry is live; UDP subnet broadcast scan remains a post-v1.0 convenience item.

---

## 2. Xbox 360 Tools & XBDM Commands (`Tools` Tab)
*(Unlocked in Rust via `moddeck-consoles::xbox360::{xbdm, jrpc, stfs, dashlaunch}`.)*

- [x] **Tools → `Save Resigner` (Xbox Game Save Resigner)** — Native Rust STFS (`CON `/`PIRS`/`LIVE`) parser, SHA-1 header recalculator, and Profile/Console/Device ID resigner (`moddeck-consoles::xbox360::stfs` + `moddeck-cli xbox-resign`).
- [x] **Tools → `Xbox Launcher` (Xbox Game Launcher)** — Launches `.xex` titles over XBDM `magicboot`.
- [x] **Tools → `Modules` (Xbox Module Loader)** — Loads `.xex` modules via JRPC2 (`XexLoadImage`).
- [x] **Tools → `XUID Spoofer`** — Writes 16-hex XUID directly into Xbox 360 memory via JRPC2/XBDM `setmem`.
- [x] **Tools → `Dashlaunch` (Xbox Dashlaunch Editor)** — Lossless round-trip `launch.ini` parser, editor, and XBDM sync (`LaunchIni::read_from_console` / `write_to_console`).
- [x] **Tools → `Xbox Manager` Power (`Soft Reboot`, `Cold Reboot`, `Shutdown`)** — Live XBDM power commands.
- [x] **Tools → `Xbox Screenshot`** — Framebuffer capture over XBDM `screenshot`.
- [x] **Tools → `Neighborhood`** — Read/update console name via XBDM `dbgname`.
- [x] **Tools → `XNotify`** — On-screen HUD notification via JRPC2 `consolefeatures`.

---

## 3. PS3 Memory, PS3MAPI & Screenshot Upload Features
*(Unlocked in Rust via `moddeck-consoles::ps3::{webman, screenshot_upload}`.)*

- [x] **Library → `Game Cheats` & `Game Patches` memory access** — PS3MAPI `getmem` / `setmem` (`/getmem.ps3mapi`, `/setmem.ps3mapi`) implemented and tested.
- [x] **Tools → `PS3 Manager` (PS3 Console Manager)** — Live webMAN/PS3MAPI support for:
  - **CELL / RSX Temperatures & Fan %** readout (`/cpursx.ps3`)
  - **Firmware Version** readout (`/ps3mapi.ps3`)
  - **Set IDPS (`Set Console ID`)** (`/setidps.ps3mapi?idps1=...&idps2=...`)
  - **Set PSID** (`/setidps.ps3mapi?psid1=...&psid2=...`)
- [x] **Tools → `PS3 Shot` → `Upload Image`** — Configurable HTTPS multipart screenshot uploader (`upload_screenshot`) wired into `Ps3TakeScreenshot`.

---

## 4. PS4 Console Transfers

- [ ] **Library → `Install` / `Uninstall` directly on PS4 console** — Assessed for Phase 7 and intentionally deferred past v1.0 (requires remote PKG installer API on the PS4). PS4 FTP browsing (`Ps4FtpSession`) and safe local USB copy (`copy_to_usb`) are fully implemented and tested.

---

## 5. Desktop Shell, Settings & Embedded Web Views

- [x] **Settings → `Integrations` → `Discord Rich Presence`** — Native Linux Unix-socket Discord IPC client (`$XDG_RUNTIME_DIR/discord-ipc-0..9`, `moddeck-consoles::discord`) wired into page navigation and profile switches.
- [ ] **Embedded Web Views (`M7Services.WebPages`)** — Intentionally not ported inline (PLAN.md §7 / R10); external links and submission forms open cleanly in the system browser via `xdg-open`.
