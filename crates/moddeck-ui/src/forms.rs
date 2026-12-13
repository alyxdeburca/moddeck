//! Reusable editable GPUI [`InputState`] pool powering every dialog, tool form,
//! Settings path editor, and File Manager bar (Milestone 2).
//!
//! Whenever a modal opens (or Settings → Paths is visited), [`FormInputs::seed_for_dialog`]
//! or [`FormInputs::seed_for_settings`] initializes the slots `f[0..6]` with the
//! current values and placeholders so users can genuinely type, select, copy, and
//! paste into every form across ModDeck.

use gpui_kit::base::v_flex;
use gpui_kit::component::input::{Input, InputState};
use gpui_kit::{App, Context, Entity, Window, div, prelude::*, px};
use moddeck_core::settings::SettingsData;

use crate::shell::ModDeckShell;
use crate::state::ActiveDialog;
use crate::theme::{self, FONT_MONO, type_scale};

pub struct FormInputs {
    pub f: [Entity<InputState>; 6],
    pub fm_path: Entity<InputState>,
    pub fm_arg: Entity<InputState>,
}

impl FormInputs {
    pub fn new(window: &mut Window, cx: &mut Context<ModDeckShell>) -> Self {
        let make =
            |placeholder: &'static str, window: &mut Window, cx: &mut Context<ModDeckShell>| {
                cx.new(|cx| InputState::new(window, cx).placeholder(placeholder))
            };
        Self {
            f: [
                make("", window, cx),
                make("", window, cx),
                make("", window, cx),
                make("", window, cx),
                make("", window, cx),
                make("", window, cx),
            ],
            fm_path: make("/dev_hdd0/ or Hdd1:\\", window, cx),
            fm_arg: make("Local file path, folder name, or new name...", window, cx),
        }
    }

    pub fn set_slot(&self, idx: usize, value: &str, window: &mut Window, cx: &mut App) {
        if let Some(slot) = self.f.get(idx) {
            let val = value.to_string();
            slot.update(cx, |inp, cx| inp.set_value(val, window, cx));
        }
    }

    pub fn get(&self, idx: usize, cx: &App) -> String {
        self.f
            .get(idx)
            .map(|e| e.read(cx).value().to_string())
            .unwrap_or_default()
    }

    pub fn set_fm_path(&self, path: &str, window: &mut Window, cx: &mut App) {
        let val = path.to_string();
        self.fm_path
            .update(cx, |inp, cx| inp.set_value(val, window, cx));
    }

    pub fn fm_path_value(&self, cx: &App) -> String {
        self.fm_path.read(cx).value().to_string()
    }

    pub fn fm_arg_value(&self, cx: &App) -> String {
        self.fm_arg.read(cx).value().to_string()
    }

    pub fn clear_fm_arg(&self, window: &mut Window, cx: &mut App) {
        self.fm_arg
            .update(cx, |inp, cx| inp.set_value("", window, cx));
    }

    /// Populates `f[0..6]` from the opened [`ActiveDialog`]'s current field values.
    pub fn seed_for_dialog(&self, dlg: &ActiveDialog, window: &mut Window, cx: &mut App) {
        match dlg {
            ActiveDialog::NewProfile {
                name,
                host,
                port,
                username,
                password,
                ..
            } => {
                self.set_slot(0, name, window, cx);
                self.set_slot(1, host, window, cx);
                self.set_slot(2, port, window, cx);
                self.set_slot(3, username, window, cx);
                self.set_slot(4, password, window, cx);
            }
            ActiveDialog::EditLogin {
                username, password, ..
            } => {
                self.set_slot(0, username, window, cx);
                self.set_slot(1, password, window, cx);
            }
            ActiveDialog::Ps3ConsoleManager {
                idps_input,
                psid_input,
                notify_input,
                ..
            } => {
                self.set_slot(0, idps_input, window, cx);
                self.set_slot(1, psid_input, window, cx);
                self.set_slot(2, notify_input, window, cx);
            }
            ActiveDialog::Ps3BootPlugins { .. } => {
                self.set_slot(0, "/dev_hdd0/plugins/", window, cx);
            }
            ActiveDialog::Ps3TakeScreenshot { endpoint, .. } => {
                self.set_slot(0, endpoint, window, cx);
            }
            ActiveDialog::GameUpdatesFinder { title_id, .. } => {
                self.set_slot(0, title_id, window, cx);
            }
            ActiveDialog::XboxConsoleManager { notify_input, .. } => {
                self.set_slot(0, notify_input, window, cx);
            }
            ActiveDialog::XboxDashlaunch {
                default_path,
                plugins,
                ..
            } => {
                self.set_slot(0, default_path, window, cx);
                for i in 0..5 {
                    let val = plugins.get(i).map(|(_, v)| v.as_str()).unwrap_or("");
                    self.set_slot(i + 1, val, window, cx);
                }
            }
            ActiveDialog::XboxGameLauncher {
                xex_path,
                directory,
                ..
            } => {
                self.set_slot(0, xex_path, window, cx);
                self.set_slot(1, directory, window, cx);
            }
            ActiveDialog::XboxSaveResigner {
                file_path,
                profile_id,
                console_id,
                device_id,
                ..
            } => {
                self.set_slot(0, file_path, window, cx);
                self.set_slot(1, profile_id, window, cx);
                self.set_slot(2, console_id, window, cx);
                self.set_slot(3, device_id, window, cx);
            }
            ActiveDialog::XboxModuleLoader { module_path, .. } => {
                self.set_slot(0, module_path, window, cx);
            }
            ActiveDialog::XboxNeighborhood { console_name, .. } => {
                self.set_slot(0, console_name, window, cx);
            }
            ActiveDialog::XboxXuidSpoofer {
                address_hex,
                xuid_hex,
                ..
            } => {
                self.set_slot(0, address_hex, window, cx);
                self.set_slot(1, xuid_hex, window, cx);
            }
            ActiveDialog::XboxHdKey { key_input, .. } => {
                self.set_slot(0, key_input, window, cx);
            }
            ActiveDialog::NewCustomMod {
                name,
                category,
                version,
                description,
                file_path,
            } => {
                self.set_slot(0, name, window, cx);
                self.set_slot(1, category, window, cx);
                self.set_slot(2, version, window, cx);
                self.set_slot(3, description, window, cx);
                self.set_slot(4, file_path, window, cx);
            }
            _ => {}
        }
    }

    /// Seeds `f[0..6]` when viewing Settings → Transfers & Paths.
    pub fn seed_for_settings(
        &self,
        settings: &SettingsData,
        screenshot_endpoint: &str,
        window: &mut Window,
        cx: &mut App,
    ) {
        self.set_slot(0, &settings.path_downloads, window, cx);
        self.set_slot(1, screenshot_endpoint, window, cx);
        self.set_slot(2, &settings.boot_plugins_file_path, window, cx);
        self.set_slot(3, &settings.package_install_path_ps3, window, cx);
        self.set_slot(4, &settings.launch_ini_file_path, window, cx);
        self.set_slot(5, &settings.aurora_folder_path, window, cx);
    }
}

/// Labeled editable input row styled with ModDeck caption typography.
pub fn labeled_input(label: &'static str, state: &Entity<InputState>) -> gpui_kit::Div {
    v_flex()
        .w_full()
        .gap_1()
        .child(
            div()
                .font_family(FONT_MONO)
                .text_size(px(type_scale::MICRO))
                .text_color(theme::text_muted())
                .child(label),
        )
        .child(Input::new(state))
}
