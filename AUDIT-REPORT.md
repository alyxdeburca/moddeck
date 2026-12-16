# ModDeck + ModCo Full Audit Report

**Scope:** `modco.ie` website (`docs/`) and the Rust workspace (`moddeck-core`, `moddeck-consoles`, `moddeck-ui`, `moddeck-cli`), CI, packaging, portability, and repo hygiene.
**Method:** 100 independent read-only audit agents (DeepSeek V4.1 Flash, low thinking) over the tree at `bd5991b` — 35 website slices, 15 core, 15 consoles, 15 UI/CLI, 20 CI/packaging/portability/security — findings cross-verified and deduplicated.
**Full raw reports:** [audit_web_001_035.md](audit_web_001_035.md) · [audit_core_036_060.md](audit_core_036_060.md) · [audit_consoles_061_075.md](audit_consoles_061_075.md) · [audit_ui_ci_076_100.md](audit_ui_ci_076_100.md)

## Totals

| Severity | Finding groups | Notes |
|---|---|---|
| Critical | 2 | Both block a v1.0 release |
| High | 33 slices affected | Security + correctness; see below |
| Medium | ~97 deduplicated | Robustness, a11y, packaging, hygiene |
| Low | 41 | Polish |

5 website false positives were caught and filtered during cross-verification.

---

## Critical (fix before any release)

### C1 — `.resx` parser corrupts every localized string ([049])
`crates/moddeck-core/src/l10n.rs:254-310` — `Event::Text` appends to the value buffer whenever `data_name.is_some()`, including whitespace between elements and **all `<comment>` content**. All six embedded resx files are pretty-printed, so every parsed value carries leading/trailing indentation, and the 14 keys per language that have `<comment>` leak translator notes into user-visible text (`LABEL_BACK` → `"\n    Back\n    Example: …"`). `ResxTextResolver::resolve` does not trim; `moddeck-ui`'s `.trim()` masks the outer whitespace but not the comment text. Related **High**: XML entities are never unescaped (`&amp;&amp;`, `&lt;a&gt;` render literally; `sanitize_plain` only decodes when a literal `<` is present).
**Fix:** Track "inside `<value>`" state; ignore text outside it; unescape entities with `quick_xml::escape::unescape`; add resx fixture tests asserting exact strings.

### C2 — `safe_path::canonical()` strips drive letters on Windows ([098])
`crates/moddeck-core/src/safe_path.rs:90-125` — `canonical()` discards `Component::Prefix` and rebuilds from `PathBuf::from("/")`, so `C:\Users\A\Downloads` becomes `/Users/A/Downloads`. All containment guards (`is_inside`, `ensure_under_root`, `child_path`) compare drive-less paths: **paths on different drives collapse into the same namespace and containment checks can pass incorrectly**; the root check is `/`-only. Affects `downloads.rs`, `app_install.rs`, `runtime_rules.rs` updater staging.
**Fix:** Preserve `Prefix`/`RootDir` when rebuilding; implement a Windows-aware root check; add Windows-target unit tests.

---

## High (security & correctness)

### Website (`docs/`)

| # | Finding | Fix |
|---|---|---|
| W1 | **Stored DOM XSS** — GitHub release `tag_name` interpolated into `innerHTML` (`modco-live.js:59`, also :29 audit 029); git refs allow `<img src=x onerror=…>`-style payloads | Build nodes with `textContent`, never `innerHTML` for remote data |
| W2 | **Public leak of internal QA artifacts** — `docs/deck/.taste-skill/` (37 screenshots, `report.json` with `/home/alyx/...` paths, internal branch names) is published via Pages (`.nojekyll` present, not gitignored) | `git rm -r --cached docs/deck/.taste-skill/`, ignore the pattern |
| W3 | **Mixed-version download cards** — version text updates before per-platform assets resolve; partial releases leave stale installer links/SHA256SUMS (`modco-live.js:56-82`) | Resolve all assets first; only then update the version |
| W4 | Preview crossfade race — `crossfadeTo` early-returns before bumping `swapSeq`; stale `load` listener swaps the wrong screenshot (`modco-live.js:226-251`) | Bump `swapSeq` unconditionally; verify src at commit |
| W5 | Hub ARIA violation — interactive pills are focusable inside `role="img"` + `aria-hidden="true"` layer (`modco-live.js:365-409`, `index.html:284`) | Expose an accessible control layer |
| W6 | Responsive overlay overflow at 320–1023px (`index.html:115-163`); deck tablist keyboard/`aria-controls` mismatch (`system.js:116-147`); `diagram.js` `destroy()` races (fonts.ready, queued rAFs rebuild after teardown) | Wrap/min-size header+footer rows; wire tabs through click handlers; add a destroyed flag |

### `moddeck-core`

| # | Finding | Fix |
|---|---|---|
| R1 | **Updater host allowlist bypass** — `host_of` splits the authority on `/ ? #` but not `\`; `https://evil.example\@github.com/…` passes while `reqwest` resolves `evil.example` (`runtime_rules.rs:1012-1015`) | Parse with `url::Url`, check `scheme()`/`host_str()`, reject `\`, control chars, userinfo |
| R2 | **Delete All escapes the downloads root via symlinks** — `list_all_files` follows symlinked dirs; `ensure_under_root` is lexical → deletes outside the root; symlink cycles OOM (`downloads.rs:118-123`, `safe_path.rs:271-280`) | `symlink_metadata`, skip/match symlinks, track visited (dev+ino) |
| R3 | **Windows zip-slip bypass** — `archives.rs:59-94` misses `".. "` (trailing-space stripping), reserved device names, ADS colon names (device names *are* rejected in `safe_path.rs` — align them) | Windows-aware segment validation shared with `safe_path` |
| R4 | **Remote panic on non-ASCII `ps3_system_ver`** — byte-boundary slice in `min_firmware` (`game_updates.rs:283-284`) on data from a CDN fetched with TLS verification disabled (`webman.rs:332`) | Slice on char boundaries; validate ASCII; enable TLS |
| R5 | **PS4 USB copier follows symlinks** — `std::fs::copy` can overwrite host files outside the USB root via a malicious device (`app_install.rs:708-717`) | Reject symlink destinations (`symlink_metadata`), revalidate each destination inside `copy` |
| R6 | **Serde `null` aborts entire catalogue feeds** — `#[serde(default)]` doesn't cover explicit `null`; one `"Field": null` kills the whole endpoint parse (C# is tolerant) (`models.rs:390+`) | `null_to_default` deserializer / `Option` + helpers; null fixtures |
| R7 | `boot_plugins.txt` written non-atomically — crash mid-write corrupts the user's plugin list (`ps3_tools.rs:242-250`) | Temp file + sync + atomic rename |
| R8 | Single-instance lock cleanup rejects garbage lock files (dead PID can't be reclaimed) (`window_policy.rs:283-300`) | Treat unparseable lock files as stale |

### `moddeck-consoles`

| # | Finding | Fix |
|---|---|---|
| K1 | **FTP PASV SSRF** — data connection trusts the server-supplied IP, enabling LAN probing/redirection (`ps3/ftp.rs:164,452-460`); also `download_file` truncates the local file before RETR succeeds (`:330-337`) | Require PASV IP == `peer_ip`; download to temp + rename |
| K2 | **`extract_title_id` panic** on non-ASCII 9-byte game segments from `/games.ps3` (`webman.rs:511-518`); all webMAN bodies read unbounded | ASCII-checked byte slices; cap response sizes |
| K3 | **PARAM.SFO memory amplification** — keys can scan to EOF; 4096 entries × ~3 MiB ≈ 12 GiB from a 1 MiB file (`ps3/sfo.rs:88-117`) | Bound the key scan to the key table; per-key cap |
| K4 | **Screenshot upload URL guard bypass** — `http://127.0.0.1@evil.example/` passes the prefix check; redirects can downgrade to http (`screenshot_upload.rs:29-63`) | Parse with `Url`, strict scheme/host/userinfo checks, disable downgrade redirects |
| K5 | **PS4 package server unbounded** — `0.0.0.0` listener, thread-per-connection, unbounded `read_line`, no write timeout (`ps4.rs:225-298`) | Bound request size/threads/deadlines; bind LAN only |
| K6 | **XBDM status-line panic** on non-ASCII (`xbdm.rs:119-126`); `upload_file` doesn't verify sent length / corrupts stream on cancel (`:413-445`) | ASCII byte parsing; enforce `sent == total` |
| K7 | **JRPC2 module loader is nonfunctional** — sends `type=8` (a return-type code) with address 0; the fake server's blanket `200- OK` masks it (`jrpc.rs:110-121`, `xbox360_fake_server_checks.rs:226`) | Implement the real XeLoadImage feature contract; make the fake server strict |

### `moddeck-ui` / packaging

| # | Finding | Fix |
|---|---|---|
| U1 | **Blocking network I/O on the UI thread** — webMAN/XBDM/FTP calls run synchronously, and `session.lock()` is held across 12–15 s network calls (up to 300 s during transfers): UI freezes on any stalled console (`shell.rs:163-166,249-285,737-843`, `state.rs:650-687`) | `background_spawn` everything; never hold the mutex across I/O |
| U2 | **Profile deletion corrupts active state** — index shifts leave `active_profile_idx` dangling/wrong; no confirmation (`settings_about.rs:261-280`) | Recompute by identity; confirm before delete |
| U3 | **macOS DMG arch mislabeling** — `ARCH` never validated against the binary; Intel users could get arm64-only DMGs (`package-macos-dmg.sh:7-81`) | `lipo -archs` check; resolve per-arch target dir |
| U4 | **Windows `cmd /C start` injection** — URL metacharacters break out; Rust quoting doesn't protect against `cmd.exe` (`desktop.rs:148-151`) | Use `ShellExecuteW`/`rundll32 url.dll,FileProtocolHandler` |

---

## Medium (97 deduplicated — themes)

- **Windows portability cluster (audit 098, and others):** `USERPROFILE` vs `HOME` in `safe_path::user_profile_folder` (fail-closed deletes on Windows); `resolve_user_data_root` → `/ModDeck` root when env is empty; Windows-invalid filename chars (`< > " | ? *`, trailing dots/spaces, `CON`/`NUL`) accepted in several cleaners; `XDG_DATA_HOME` ignored by desktop integration; GNU-only `readlink -f` in the updater script; `.desktop` `Exec` `%`-escaping; `CFBundleVersion` must be numeric on macOS.
- **Predictable shared `/tmp` paths** for update staging and PS3/Xbox screenshots (symlink races) — use per-user 0700 dirs (`tempfile`).
- **Hardened XML wrapper bypassed** for Sony game updates (`webman.rs:336` calls `game_updates::try_parse` directly) — route through `hardened_xml::try_parse_hardened`.
- **Website perf/hygiene:** ~2.2 MB of orphan screen/poster/video assets, PNG-only screenshots (no WebP/AVIF), missing `srcset`, `robots.txt`/`sitemap.xml` missing, no CSP header/meta, GitHub-API failure path silent on the deck page, stale QA snapshot in the published tree, reduced-motion resets dead code.
- **a11y/UX:** theme fade covers only a subset of surfaces; diagram keyboard focus leaks playback; ARIA label reuse on remount; hover-zoom pulsing under pointer.
- **Protocol clients:** missing timeouts/abort on live fetches; STFS/XBDM/JRPC edge cases (declared-length enforcement, bounded reads).
- **Parsing:** `get_update_list_url` lacks title-ID validation; `min_firmware` mis-slices on multi-zero prefixes; `row_passes` tokenizes unconditionally on `(All)` filters.

## Low (41)

Cosmetic and polish items (copy typos, redundant asserts, log wording, metadata ordering) — listed per slice in the stream files.

---

## Verified clean (highlights)

- **No `unsafe` Rust** anywhere in the audited crates; no secrets in the tree; all endpoints pinned to `https://db.modco.ie` / GitHub.
- Zip extraction enforces entry count + decompressed-byte caps; webMAN request builders percent-encode user data; FTP/XBDM reject `..`, CR/LF, NUL in commands/paths.
- l10n key tables generated verbatim from C# with coverage checks; test suites have strong negative-case matrices (fixed-epoch time tests, keyvault/region vectors, JSON round-trip parity, corruption quarantine).
- Discord IPC is frame-capped with bounded timeouts on Unix; PS4 USB copy planner rejects traversal/dot segments.

## Recommended fix order

1. **C1 + C2** (block release), then R1–R8 and the consoles cluster K1–K7 — all small, mechanical, test-covered fixes.
2. **U1** (UI-thread I/O) — the one structural change; schedule as its own slice.
3. Website W1–W3 (XSS, artifact leak, download mismatch) are one-hour fixes each; W2 also removes ~1.1 MB from the published site.
4. Sweep mediums by theme (Windows portability batch, /tmp batch, web perf batch).
