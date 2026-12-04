# APP-034 M9 · Visual finish
Base: released v0.1.17-preview. Candidate v0.1.18-preview.
- Desktop: Japanese headings, smaller brand artwork, calm white task cards with an overdue tint, weekly date strip, agenda/task priority preserved. Dedicated mini mode remains next-lesson-only. Completed tasks remain stored, hidden by default, revealed by a completion-count toggle.
- Calendar: management window 1180x790 subject to work area, 112-DIP month cells (formerly 92), top-aligned day content, today mark, detail below when narrow. Native date picker popup scales 1.18 on sufficiently tall work areas.
- Original WPF vector icons: calendar, month, tasks, settings, spreadsheet, timetable, counts, update, printer, chevron. Existing cat PNG/tray ICO and other original PNGs preserved. The native control templates use vector paths rather than new bitmap sheets. Remaining pictorial assets can be reviewed separately.
- Rounded check box with native toggle/keyboard semantics; noneditable ComboBox template retains native Popup and ItemsPresenter, editable controls retain native template. High contrast uses native controls.
- Task completion commits first, then a 145ms check pop and 190ms row height/opacity collapse; no task deletion. Subsequent layout moves naturally upward. OS animation setting and high contrast respected. Restore completed tasks via existing checkbox/editor. No new network/storage behavior.
- Development terms reduced in normal UI; evaluation/unsigned warning retained for safety. Existing update approval unchanged.
- Hosted smoke tests use fictional data. Physical Japanese IME, accessibility/contrast, motion feel and installed version update remain acceptance.
