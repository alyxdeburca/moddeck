//! Humanizer shim (Rust port of `src/ModDeck Mono/Shims/Humanizer.cs`).
//!
//! Only the members the C# tree calls, with the same best-effort formats the
//! shim documented (UNVERIFIED against the real package in the original too —
//! the wording is pinned by tests here instead).

/// `Enum.Humanize()`: the `[Description]` text when present, otherwise the
/// PascalCase name split into words. The Rust side passes the values in
/// (`description`, `name`), since Rust has no runtime enum attributes.
pub fn humanize_enum(description: Option<&str>, name: &str) -> String {
    match description {
        Some(d) => d.to_string(),
        None => split_pascal_case(name),
    }
}

/// `string.Humanize()`: returns the input unchanged (the shim deliberately
/// does not split, so folder names built from `GameSaveItemData.Platform`
/// keep their current text). Null becomes empty.
pub fn humanize_string(value: Option<&str>) -> String {
    value.unwrap_or_default().to_string()
}

/// `ShimStringHumanize.SplitPascalCase`: a space before an upper-case letter
/// that follows a lower-case one.
pub fn split_pascal_case(text: &str) -> String {
    let mut out = String::with_capacity(text.len() + 4);
    let chars: Vec<char> = text.chars().collect();
    for (i, c) in chars.iter().enumerate() {
        if i > 0 && c.is_uppercase() && chars[i - 1].is_lowercase() {
            out.push(' ');
        }
        out.push(*c);
    }
    out
}

/// `DateTime.Humanize()` — relative text. Pure: the caller passes `now` so
/// tests are deterministic. `now` and `value` are unix timestamps (seconds).
pub fn humanize_relative(value_unix_secs: i64, now_unix_secs: i64) -> String {
    let span = now_unix_secs - value_unix_secs;
    let is_future = span < 0;
    let span = span.abs();

    let phrase = relative_phrase(span);
    if phrase == "just now" {
        return phrase;
    }
    if is_future {
        format!("in {phrase}")
    } else {
        format!("{phrase} ago")
    }
}

fn relative_phrase(span_secs: i64) -> String {
    const MINUTE: i64 = 60;
    const HOUR: i64 = 3600;
    const DAY: i64 = 86_400;
    const MONTH: i64 = 30 * DAY;
    const YEAR: i64 = 365 * DAY;

    if span_secs < MINUTE {
        "just now".to_string()
    } else if span_secs < HOUR {
        count(span_secs / MINUTE, "minute")
    } else if span_secs < DAY {
        count(span_secs / HOUR, "hour")
    } else if span_secs < MONTH {
        count(span_secs / DAY, "day")
    } else if span_secs < YEAR {
        count(span_secs / MONTH, "month")
    } else {
        count(span_secs / YEAR, "year")
    }
}

fn count(amount: i64, unit: &str) -> String {
    let plural = if amount == 1 { "" } else { "s" };
    format!("{amount} {unit}{plural}")
}

/// `DateTime.ToOrdinalWords()` — the shim's simplest behavior: a plain long
/// date, no ordinal words. Formats "d MMMM yyyy".
pub fn to_ordinal_words(unix_secs: i64) -> String {
    let days = unix_secs.div_euclid(86_400);
    let (y, m, d) = civil_from_days(days);
    const MONTHS: [&str; 12] = [
        "January",
        "February",
        "March",
        "April",
        "May",
        "June",
        "July",
        "August",
        "September",
        "October",
        "November",
        "December",
    ];
    format!("{d} {} {y}", MONTHS[(m - 1) as usize])
}

/// `ByteSize` — stores the raw byte count; `humanize` scales by 1024 up to EB
/// and formats with the given .NET format (default "0.##", which prints zero
/// as "0"; the explicit "#"/"#.##" formats print an empty number for zero —
/// the known gap the C# checks pin).
#[derive(Debug, Clone, Copy, PartialEq, Eq)]
pub struct ByteSize(pub i64);

impl ByteSize {
    pub fn humanize(&self, format: Option<&str>) -> String {
        let hash_style = format.is_some_and(|f| f.starts_with('#'));
        let units = ["B", "KB", "MB", "GB", "TB", "PB", "EB"];

        let mut value = self.0 as f64;
        let mut unit = 0;
        while value.abs() >= 1024.0 && unit < units.len() - 1 {
            value /= 1024.0;
            unit += 1;
        }

        // "0.##" prints zero as "0"; "#" prints an empty number for zero.
        let number = if value == 0.0 && hash_style {
            String::new()
        } else {
            format_dot_two_trimmed(value)
        };
        format!("{number} {}", units[unit])
    }
}

/// .NET "0.##": two decimals, trailing zeros and the dot trimmed.
fn format_dot_two_trimmed(value: f64) -> String {
    let text = format!("{value:.2}");
    if text.ends_with(".00") {
        return text[..text.len() - 3].to_string();
    }
    if text.ends_with('0') {
        return text[..text.len() - 1].to_string();
    }
    text
}

fn civil_from_days(days: i64) -> (i64, u32, u32) {
    let z = days + 719_468;
    let era = z.div_euclid(146_097);
    let doe = z.rem_euclid(146_097);
    let yoe = (doe - doe / 1460 + doe / 36_524 - doe / 146_096) / 365;
    let y = yoe + era * 400;
    let doy = doe - (365 * yoe + yoe / 4 - yoe / 100);
    let mp = (5 * doy + 2) / 153;
    let d = (doy - (153 * mp + 2) / 5 + 1) as u32;
    let m = if mp < 10 { mp + 3 } else { mp - 9 } as u32;
    (if m <= 2 { y + 1 } else { y }, m, d)
}
