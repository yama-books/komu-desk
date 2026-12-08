# M19/M20 follow-up design (2026-12-07)
User requested standard academic boundary automation, per-course exams, required settings in one list, and Google write policy improvement. NOT implemented yet. 
## M19 academic rules
- Exact normalized configurable event names: first term starts at 授業開始 (April 始業式 alone does not start regular counting). Each 期末考査開始 stops ordinary lessons inclusive; next 始業式 resumes ordinary lessons, configurable inclusive/exclusive. Final term ends at year boundary. Midterm has separate rules and no long closure. Do not treat absent boundaries, conflicting or ambiguous calendar events as holidays; show candidate intervals and unresolved state. Recognize local and explicitly chosen Google calendar only; deduplicate equal dates and labels. Preview and confirm first use, then optional automatically applied derived rules with traceable provenance; no external write.
- Distinguish normal/closed/exam, individual manual date/period overrides, confirmed actuals remain authoritative; attendance keys/history protected, unknown exam dates never auto-generate. Compute derived day state in shared LessonEngine for calendar, counts, ledger and attendance. Explicit exam assignments by teaching group (subject + class), date and period, optional countable flag per school rule; use existing exam profile times, allow a separate exam bell choice and conflict validation. Do not add normal slots during exam days. Confirm changes against prior attendance and counts.
- One "必須設定" page: academic year/terms, registered grades/classes, teaching groups & weekly timetable, required exam availability/assignment grid, auto boundary preview and unresolved flags, roster optional and local only. Completion labels derived from validated data, not arbitrary percentages. 
## M20 Google policy
User approved direction to revise read-only rule on 2026-12-07. AGENTS permits only conditional future M20 implementation; current application remains read-only. Proposed opt-in write only selected writable Google calendars, separate scope consent, explicit per-event preview/confirmation, conflict control and error recovery, no automatic outbound transfer of rosters, attendance, lessons, local tasks or school DB, no bulk/recurring/delete in initial scope. No write to user's live calendar authorized by code-development approval. Verify official current API scope and policy, token isolation, mocked requests, no live writes in CI. Implementation and distribution remain separate gates. Existing read-only operation and offline fallback preserved.

### Official API references checked 2026-12-07
- https://developers.google.com/workspace/calendar/api/auth — prefer calendar.events.owned for initial own-calendar editing; do not request broad calendar access. Shared calendar writing requires separate permission design.
- https://developers.google.com/workspace/calendar/api/guides/version-resources — retrieve event etag and If-Match; 412 conflict requires reload and explicit user review, never overwrite blindly.
- https://developers.google.com/workspace/calendar/api/v3/reference/events/patch — patch only user-edited allowed event fields; preserve unrelated properties. For initial release, normal single events owned by user, no attendees/recurrence/deletion/bulk; do not silently suppress notifications or change event ownership.
- https://developers.google.com/workspace/calendar/api/v3/reference/events — use event ID/calendar ID and validated htmlLink for browser fallback; never parse a display title as a remote identifier.

## M22 名列取り込みとの共通設定
学年・組の安定ID、名称/別名、学年ごとの組規則、登録不足の同画面解消を [ROSTER_IMPORT_M22.md](ROSTER_IMPORT_M22.md) と共用する。M19では基本設定画面の責務を確定し、個人名列解析・暗号化書込みはM22に分離。Google連携への個人情報送信禁止は維持。

### M19/M22共通マスタ追補（2026-12-08）
既存IDを保全し、管理用学年番号（既定1〜6）・組番号（学年内1〜n）と表示名/別名を分ける。全学年共通の組設定を既定とし、例外学年のみ個別設定。共通変更の差分確認・参照済みクラスのID保持をM22と共用。M20通信に名列を渡さない専用DTO境界と模擬通信カナリア検査を公開条件とする。詳しくは ROSTER_IMPORT_M22.md §§10–12。

## 統合設計への接続
共通マスタ・学期境界の状態と優先順位・考査割当・Google変更からの再承認・検証順序は [SCHOOL_WORKFLOW_DESIGN.md](SCHOOL_WORKFLOW_DESIGN.md) §§2–7 を参照。詳細な安全条件は本書とAGENTSを保持。現行LessonEngineとAttendance.Columnsの既存キー/実績保全が必須。
