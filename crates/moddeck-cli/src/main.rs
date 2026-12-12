//! Headless ModDeck driver (Phase 0 skeleton). Real subcommands
//! (`fetch`, `dump-fixtures`, parity checks) land with moddeck-core in Phase 1.

fn main() {
    println!(
        "moddeck-cli v{} ({}, Rust port phase 0 skeleton)",
        env!("CARGO_PKG_VERSION"),
        moddeck_core::APP_NAME
    );
}
