# APP-034 M12 calendar entry and interaction
Candidate v0.1.21-preview, based on M11 v0.1.20 candidate; public baseline v0.1.19.
- New/edit event start time: editable native ComboBox (15-minute choices, 00:00–23:45), arbitrary minute typed, H:mm and HH:mm accepted, canonical HH:mm persisted; invalid ranges rejected, all-day remains blank. Bulk event/bell/special bell input also normalizes short hours; imported format rules unchanged.
- Context menus for list rows, month event chips and day cells, week entries and day detail: local edit/delete (confirmation), task edit/complete/restore/delete, lesson detail/time change/attendance, Google read-only detail. New entry actions use existing inline draft. Existing edit dialog retained; no new Google writes.
- Native DatePicker named parts retained with rounded outer frame, centered date text and icon, consistent day-number geometry. High contrast native fallback.
- Core normalization tests and fictional form/context/picker checks; actual pointer, DPI, IME and visual acceptance on physical device pending. No release or main merge by default.
