# ModDeck — Not-Implemented UI Features (`TODO`)

This file tracks buttons, menu items, and dialogs that currently appear in the ModDeck UI but are not yet implemented (stubbed, disabled, or failing with a "not available in this build" message) on Linux/Mono.

---

## 1. Xbox 360 Console Connection, Discovery & Transfers
*(Blocked on an XDevkit / JRPC / XBDM Linux/Mono transport — currently backed by `UnavailableXboxConsoleAccess`.)*

- [ ] **Home → `Connect Console` (Xbox 360 profile)** — Refuses with *"Connecting to this console type is not available yet."* (`WebManConsoleConnection.cs`)
- [ ] **Home → `Profiles` → `Scan Xbox Consoles`** & **Setup Wizard → `Scan` (Xbox)** — Returns no profiles and reports *"Xbox console scan is not available in this build."* (`ShellController.cs`, `SetupWizardDialog.cs`)
- [ ] **Library → `Install` / `Uninstall` on Xbox 360 console** (`Game Mods`, `Homebrew`, `Trainers`, `Game Saves`, `Custom Mods`) — Refuses with *"Installing to an Xbox 360 is not available in this build. It needs the Xbox development kit library (XDevkit)..."* (`Ps3TransferConsoleOperations.cs`). *(Local downloads and USB trainer copy work; direct console transfer does not.)*
- [ ] **Sidebar → `File Manager` (Xbox 360 profile)** — Remote console file listing and transfer are unavailable (`XboxConsoleFileServiceUnavailable`).

---

## 2. Xbox 360 Tools & XBDM Commands (`Tools` Tab)
*(Forms open, but their console actions hit `UnavailableXboxConsoleAccess` or `UnavailableStfsPackageFactory`.)*

- [ ] **Tools → `Modding Tools` → `Resigner` (Xbox Game Save Resigner)**
  - Opening / resigning STFS save packages fails (*"Xbox 360 STFS package support is not available in this build. No STFS library is connected."*).
  - **`Add Profile From Console`** fails (no Xbox console transport).
- [ ] **Tools → `Modding Tools` → `Launcher` (Xbox Game Launcher)** — Launching titles on console fails (`UnavailableXboxConsoleAccess`).
- [ ] **Tools → `Modding Tools` → `Modules` (Xbox Module Loader)** — Listing, loading, and unloading modules on console fails (`UnavailableXboxConsoleAccess`).
- [ ] **Tools → `Modding Tools` → `XUID` (Xbox XUID Game Spoofer)** — Reading/writing console memory to spoof XUID fails (`UnavailableXboxConsoleAccess`).
- [ ] **Tools → `Modding Tools` → `Dashlaunch` (Xbox Dashlaunch Editor)** — Reading/saving `launch.ini` from the console fails (`UnavailableXboxConsoleAccess`).
- [ ] **Tools → `XBDM Commands` → `Power` (`Shutdown`, `Soft Reboot`, `Hard Reboot`)** — Reports *"not available"* (`WebManConsoleConnection.RunCommandAsync` only handles PS3 webMAN).
- [ ] **Tools → `XBDM Commands` → `Screenshot` (Xbox Take Screenshot)** — Capturing screenshots from Xbox 360 fails (`UnavailableXboxConsoleAccess`).
- [ ] **Tools → `XBDM Commands` → `Neighborhood` (Xbox Neighborhood Editor)** — Reading/changing console name fails (`UnavailableXboxConsoleAccess`).
- [ ] **Tools → `XBDM Commands` → `Notify`** — Prompts for text, then reports *"not available"* (no XBDM notify implementation).

---

## 3. PS3 Memory, PS3MAPI & Screenshot Upload Features

- [ ] **Library → `Game Cheats` → `Apply Cheat`** — Fails with *"Applying a cheat needs a connection to the console, which is not available in this build."* (`DialogContext.ApplyCheat` is `null`; requires PS3MAPI / memory-write client).
- [ ] **Game Patches Dialog → `Apply Patch`** — Fails with *"Applying a patch needs a connection to the console, which is not available in this build."* (`DialogContext.ApplyPatch` is `null`; requires PS3MAPI / memory-write client).
- [ ] **Tools → `Modding Tools` → `Console` (PS3 Console Manager)** — LED and Buzzer work over webMAN, but PS3MAPI-only actions fail with `NotSupportedException` (`WebManPs3ConsoleControl.cs`):
  - **CELL / RSX Temperatures** readout
  - **Firmware Version / Firmware Type / Core Version** readout
  - **Set IDPS (`Set Console ID`)**
  - **Set PSID**
- [ ] **Tools → `webMAN Commands` → `Screenshot` → `Upload Image`** (and Xbox `Take Screenshot` → `Upload Image`) — `HttpScreenshotUploader` has no configured upload endpoint (`ScreenshotUploadOptions` is empty in `FullShellIntegration.cs`), so clicking **Upload** fails as not configured.

---

## 4. PS4 Console Transfers

- [ ] **Library → `Install` / `Uninstall` directly on PS4 console** — Refuses with *"Installing to a PS4 is not part of the PS3 transfer adapter, so nothing was changed on the console."* (`Ps3TransferConsoleOperations.cs`). *(PS4 FTP connect and local USB copy for PS4 applications are wired, but direct console install/uninstall is not.)*

---

## 5. Desktop Shell, Settings & Embedded Web Views

- [ ] **Home → `More` → `Discord Presence`** & **Settings → `Discord` tab** (`Always Show Presence`, `Show Current Game Playing`) — Disabled / reverts toggle with *"Discord presence is not available in this build."* (`DiscordAvailable = false`; no Linux Discord Rich Presence IPC client wired).
- [ ] **Embedded Web Views (`M7Services.WebPages`)** — No WebView2 equivalent on Linux/Mono (`UnavailableWebPageHost`); web forms open in the external browser instead of inline.
