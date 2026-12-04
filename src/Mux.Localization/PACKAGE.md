# Mux.Localization

The string catalog and locale services shared by the mux TUI, CLI, desktop app, and local server.

- Twelve locales (`en`, `es`, `pt`, `fr`, `it`, `de`, `zh`, `ar`, `ru`, `ms`, `hi`, `ja`) plus the `qps-ploc` and
  `qps-rtl` pseudo-locales generated from English.
- Stable keys, CLDR plural categories, and positional placeholders.
- Locale resolution from settings, `LC_ALL`, `LC_MESSAGES`, `LANG`, and the operating system culture.
- Locale-aware formatters for numbers, dates, relative time, durations, bytes, and lists.

See `docs/I18N.md` in the mux repository for the rules and the glossary.
