# APP-034 v0.1.31 acceptance
Candidate only. Existing public release v0.1.30; no main merge or new release without distribution approval. CI uses fictional data.
## Release artifacts
- Exact verified update ZIP and SHA256SUMS.txt, tag v0.1.31-preview.
- Full offline KOMU-DESK-Setup.exe and SETUP-SHA256.txt.
- Small KOMU-DESK-Web-Setup.exe and WEB-SETUP-SHA256.txt. Pin its downloaded offline installer to same release tag and exact SHA256 computed in CI. Not an evergreen launcher: use newest versioned web installer from Releases. Does not access school data. Build source installer/KOMU-DESK-Web.iss. Inno built-in HTTPS download page and digest check: https://jrsoftware.org/inno-setup/documentation/topic_isxfunc_createdownloadpage.htm
- No Authenticode signer configured; warnings possible. Do not disable Defender or SmartScreen. App Factory signing separate.
## Hosted CI evidence
All core, Windows, exact ZIP, installer jobs must pass for exact HEAD; inspect actual hashes/sizes, artifact readback. Existing offline install/shortcut/reinstall/uninstall preservation; add web launcher compile/size and silent invocation refusal. No actual network download from unpublished release; no false success.
## Physical acceptance (fictional data first)
1. Existing v0.1.30 installation: update after approved publication, verify v0.1.31, restart and safe retained data; offline update check/cancel/network error must not freeze. Verify old installer does not downgrade. Clean second PC: offline setup and web setup, chosen path, menu/desktop/autostart, cancel download/child, bad digest refusal, firewall and proxy; uninstall keeps data. 
2. Real-format anonymized Excel: full sheet tabs, drag/Shift/scroll, merged/hidden cells, multiple ranges, xlsm no macros, error isolation. No real records sent to AI or GitHub.
3. Daily workflow: 7 groups, selected filters, totals agreement, Google read only and editing disabled; offline all local functions.
4. Fictional name list and attendance: kana/kanji, IME composing Enter vs confirmation, ambiguous selection, repeat Enter idempotent, undo; snapshot and explicit gaps, leave reuse, class batch XLSX and clipboard only with OS history/sync disabled. Compare actual scoring-tool import template and column order/format; not yet certified.
5. Recovery: private vault ACL/DPAPI, backup to approved local directory, corruption preserves current and raw predecessor, restore on same Windows user, wrong user fails, reference conflict refuses. New year archive readback and master preservation, no auto promotion, no real records lost. Ordinary JSON backup excludes private vaults; no transactional cross-vault restore. Prior-year roster and recorded attendance are read-only; editing and cross-PC migration not implemented. Ordinary settings/JSON restore cannot change year boundaries when either year has private records or current actuals exist.
6. Physical privacy audit required by M22: verify no private data in outbound traffic, logs, backups and packages; separate processes under same user not OS isolation. Observe actual running app network, including blocked outbound and update/Google initiation during private modal. Synthetic CI is not physical acceptance.
## Remaining decisions
Exact scoring-tool format, actual school roster variations and conversion rules, physical school permission/network audit; signing/license, full historic roster/attendance browsing, long-term leave model, startup settings polish. Never claim real-data acceptance from CI or publish real records.
