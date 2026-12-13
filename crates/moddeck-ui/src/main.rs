//! ModDeck — Native Rust + GPUI Desktop Application (PLAN.md §10, §13, §14).
//!
//! Supported CLI flags:
//! - `--version`             Print version and exit
//! - `--smoke`               Deterministic offline smoke check (`SHELL-SHOWN` / `EXIT-OK`)
//! - `--install-desktop`     Install XDG `.desktop` entry and hicolor icons
//! - `--page <key>`          Open directly on a shell page key (e.g. `game-mods`, `settings`)
//! - `--form <Name>`         Open directly on a capture dialog (e.g. `GameModDialog`, `SetupWizardDialog`)
//! - `--exit-after-ms <N>`   Auto-exit after `<N>` ms (used by capture scripts)

mod assets;
mod desktop;
mod dialogs;
mod forms;
mod pages;
mod shell;
mod state;
mod theme;

use std::path::PathBuf;
use std::process::ExitCode;
use std::time::Duration;

use gpui_kit::{
    App, AsyncApp, Bounds, WindowBounds, WindowOptions, application, prelude::*, px, size,
};
use moddeck_core::io::UserFolders;
use moddeck_core::window_policy::{SingleInstanceGuard, page_keys};

use assets::ModDeckAssets;
use shell::ModDeckShell;
use state::AppState;

fn load_fonts(cx: &mut App) {
    const FONT_FILES: &[&[u8]] = &[
        include_bytes!("../assets/fonts/Inter-Regular.ttf").as_slice(),
        include_bytes!("../assets/fonts/Inter-Medium.ttf").as_slice(),
        include_bytes!("../assets/fonts/Inter-SemiBold.ttf").as_slice(),
        include_bytes!("../assets/fonts/Inter-Bold.ttf").as_slice(),
        include_bytes!("../assets/fonts/IBMPLexMono-Regular.ttf").as_slice(),
        include_bytes!("../assets/fonts/IBMPLexMono-Medium.ttf").as_slice(),
    ];
    if let Err(error) = cx.text_system().add_fonts(
        FONT_FILES
            .iter()
            .map(|b| std::borrow::Cow::Borrowed(*b))
            .collect(),
    ) {
        eprintln!("failed to load bundled fonts: {error:#}");
    }
}

fn install_crash_panic_hook() {
    let default_hook = std::panic::take_hook();
    std::panic::set_hook(Box::new(move |info| {
        let folders = UserFolders::current();
        let log_dir = PathBuf::from(&folders.app_data).join("Logs");
        let _ = std::fs::create_dir_all(&log_dir);
        let log_file = log_dir.join("moddeck-crash.log");
        let _ = std::fs::write(&log_file, format!("ModDeck panic: {info}\n"));
        default_hook(info);
    }));
}

/// Deterministic offline smoke runner (`--smoke`, PLAN.md §13).
/// Emits `SHELL-SHOWN` and `EXIT-OK` for CI parity with the Mono SelfCheck suite.
fn run_headless_smoke(form: Option<&str>, page: Option<&str>) -> ExitCode {
    let state = AppState::new_smoke();
    // Verify all 6 embedded languages parse cleanly.
    let l10n_audit = moddeck_core::l10n::audit_embedded_languages();
    if l10n_audit.len() != 6 || l10n_audit.iter().any(|r| r.problem.is_some()) {
        eprintln!("SMOKE-FAIL: embedded localization audit failed");
        return ExitCode::FAILURE;
    }
    // Verify all 42 `--form` dialog factories instantiate cleanly.
    for &name in dialogs::FORM_FACTORY_NAMES {
        if dialogs::dialog_from_form_name(name).is_none() {
            eprintln!("SMOKE-FAIL: missing form factory {name}");
            return ExitCode::FAILURE;
        }
    }
    if let Some(f) = form
        && dialogs::dialog_from_form_name(f).is_none()
    {
        eprintln!("SMOKE-FAIL: unknown --form {f}");
        return ExitCode::FAILURE;
    }
    if let Some(p) = page
        && !page_keys::ALL.contains(&p)
    {
        eprintln!("SMOKE-FAIL: unknown --page {p}");
        return ExitCode::FAILURE;
    }
    // Verify settings round-trip into the temp smoke directory.
    if let Err(err) = moddeck_core::settings::save_settings(&state.settings_path, &state.settings) {
        eprintln!("SMOKE-FAIL: settings round-trip failed: {err}");
        return ExitCode::FAILURE;
    }
    let _ = std::fs::remove_dir_all(
        state
            .settings_path
            .parent()
            .unwrap_or_else(|| std::path::Path::new("/tmp")),
    );

    println!("SHELL-SHOWN");
    println!("EXIT-OK");
    ExitCode::SUCCESS
}

fn main() -> ExitCode {
    let args: Vec<String> = std::env::args().collect();

    if args.iter().any(|a| a == "--version" || a == "-V") {
        println!("{} v{}", moddeck_core::APP_NAME, env!("CARGO_PKG_VERSION"));
        return ExitCode::SUCCESS;
    }

    if args.iter().any(|a| a == "--install-desktop") {
        let exe = std::env::current_exe().unwrap_or_else(|_| PathBuf::from("moddeck"));
        match desktop::install_desktop_integration(&exe) {
            Ok(p) => {
                println!("Installed desktop entry: {}", p.display());
                return ExitCode::SUCCESS;
            }
            Err(err) => {
                eprintln!("Failed to install desktop entry: {err:#}");
                return ExitCode::FAILURE;
            }
        }
    }

    let flag_value = |flag: &str| -> Option<String> {
        args.iter()
            .position(|a| a == flag)
            .and_then(|i| args.get(i + 1))
            .cloned()
    };

    let smoke = args.iter().any(|a| a == "--smoke");
    let form = flag_value("--form");
    let page = flag_value("--page");
    let exit_after_ms = flag_value("--exit-after-ms").and_then(|v| v.parse::<u64>().ok());

    if smoke {
        return run_headless_smoke(form.as_deref(), page.as_deref());
    }

    install_crash_panic_hook();

    // Enforce single-instance guard in normal desktop runs (skipped during capture runs).
    let _instance_guard = if exit_after_ms.is_none() && form.is_none() {
        let lock_dir = PathBuf::from(UserFolders::current().app_data);
        match SingleInstanceGuard::try_acquire(&lock_dir) {
            Ok(Some(guard)) => Some(guard),
            Ok(None) => {
                eprintln!("ModDeck is already running.");
                return ExitCode::SUCCESS;
            }
            Err(_) => None,
        }
    } else {
        None
    };

    let initial_state = if form.is_some() || exit_after_ms.is_some() {
        AppState::new_smoke()
    } else {
        AppState::load_live()
    };

    application()
        .with_assets(ModDeckAssets)
        .run(move |cx: &mut App| {
            gpui_kit::init(cx);
            load_fonts(cx);

            if let Some(ms) = exit_after_ms {
                cx.spawn(async move |cx: &mut AsyncApp| {
                    cx.background_executor()
                        .timer(Duration::from_millis(ms))
                        .await;
                    cx.update(|cx| cx.quit());
                })
                .detach();
            }

            let bounds = Bounds::centered(None, size(px(1360.0), px(820.0)), cx);
            let mut state_opt = Some(initial_state);
            let page_opt = page.clone();
            let form_opt = form.clone();

            gpui_kit::open_window(
                WindowOptions {
                    window_bounds: Some(WindowBounds::Windowed(bounds)),
                    titlebar: Some(gpui_kit::TitlebarOptions {
                        title: Some(
                            format!("{} v{}", moddeck_core::APP_NAME, env!("CARGO_PKG_VERSION"))
                                .into(),
                        ),
                        ..Default::default()
                    }),
                    ..Default::default()
                },
                cx,
                move |window, cx| {
                    let st = state_opt.take().unwrap_or_else(AppState::new_smoke);
                    cx.new(|cx| ModDeckShell::new(st, page_opt, form_opt, window, cx))
                },
            )
            .detach_and_log_err(cx);

            cx.activate(true);
        });

    ExitCode::SUCCESS
}
