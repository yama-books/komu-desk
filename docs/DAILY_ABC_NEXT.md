# APP-034 next daily A/B/C workstreams
Base: v0.1.36 public evaluation, main 60925f2373778078b5db695e33602e7cc7032f88. Candidate changes only; release version not incremented or published in this pass. Existing open legacy PRs are not merged or modified.

## A — Daily interaction
Agenda list search clear is enabled only for nonempty query; detail and attendance actions follow the selected row, with contextual guidance and keyboard/double-click navigation. Attendance only for confirmed/estimated/remaining lesson rows. Keep existing entry names for compatibility. Further work: screen-by-screen inventory, redundant frames/actions, focus, compact layout, and physical Windows usability inspection. Do not introduce unnecessary permanent controls.

## B — Excel display values
Fixed-layout weekly and legacy daily label fields and annual event titles use saved visible labels, with unsupported formats/cache errors rejected rather than guessed. Structural day/period codes and date serials remain typed. Required hidden sheet/column or populated fixed-layout hidden row blocks import (do not silently shift periods or cancel lessons); hidden annual-event rows excluded. Source remains read-only. Synthetic tests cover zero padding and hidden rows. Remaining: generic event import path and real file comparison, Excel custom/conditional formats, locale/date formats, merged cells, and unsupported cases; never claim full Excel rendering fidelity.

## C — Sync recovery
Existing bulk review has optional pending-only filter: existing enabled pending links on selected owned calendar only, excludes new/conflict/disabled and other calendars, retains stable event ID and initial date. Confirmation required for the current displayed payload. Pending-only review must not change default destination or default enablement. Recheck owner before queue transmission. No background or restart-triggered transmission introduced. No real Google calls in development.
Future design: durable consent-bound payload/version fingerprint (only allowed DTO, encrypted), explicit separate opt-in for retry policy, backoff and bounded retry, owner/account and ETag checks at send, cancel/disable/restore invalidation, local-save-first, no retry on auth/permission/conflict, no silent replay of legacy pending links. Require synthetic coverage and physical communication/privacy audit before any policy expansion. Existing manual recovery remains safe default.

## Integration
A/B/C are separate commits/files on one candidate branch to avoid competing version/CI edits. Release and real-device verification remain separate. 

## Second increment
A: global search clear follows input. C: pending/conflict counts from live linked local items, direct pending-only review from settings, status badge distinguishes read cache from unsent items. No network on opening/reviewing. B: generic Excel event imports visible title values and visible rows, blocks hidden/helper sheet and mapped hidden columns, normalizes valid typed time, clears failed paste preview. Synthetic hidden sheet/column/row and zero-padding checks. Full format fidelity and physical validation remain open. No changes to retry authorization boundary.
