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

## Third increment (A/B/C/D)
D: explicit schedule edits capture previous/current start/end (including unknown), actual completion requires explicit start and monotonic time, optional planned start at actual start; initial registration stays immutable. Existing v1 JSON receives additive fields only for previously eligible records; APP-038 old importer ignores additions until a separate compatibility update. Changes-only legacy records stay local until explicitly started, avoiding unsupported v1 rows. Observed elapsed start-to-completion is not active work duration. No tracking or export of titles/memos, no Google timing metadata transmission. A: compact collapsed timing details on event edit; context menu completion only after start. B: conservative simple quoted Japanese unit suffix formats, reject malformed/unsupported formats. C: auto-task conflict is not replayed; recheck authorization, ownership, cancellation and exact payload after token refresh, before write. No new automatic-retry authorization or actual communication. Further work: historical timing corrections, cross-app aggregation, test actual source workbooks and Windows UI.

## v0.1.37 candidate preparation
Third increment 381414cecfd76545eb01d7c670759054999a861b passed all five jobs on both push #48605419664 and PR #48605438315. Bump desktop assembly/file version, offline and web installers, installer downgrade guard and CI candidate names/checks together. Current public evaluation remains v0.1.36 until explicit publication; candidate generation is not distribution. New schema is additive; old app rollback after writing newer data is not a guaranteed lossless downgrade. Back up locally before updating; no real data in tests. No signature or physical communication acceptance yet.

## v0.1.42以降の追加候補（B/C）
B: 予定貼り付けで厳密なTSV引用符、明確な先頭見出し、全角の構造値・時刻の正規化を扱う。年なし・数値日付・曖昧な見出しは推測しない。名列は確定済み全シートの結果を一覧化し、未対応シートへ切替えても結果・採否を保持。シート列を複数シート時のみ表示。C: 自動タスクのキューを明示操作と区別し、送信直前（認証更新後も）に自動同期設定・送信先を再照合。失効したものは送らない。手動再確認は従来通り。自動再送・永続ペイロード・権限拡大は未導入。合成検証のみ、実機・通信検収別。

### 複数シートの採否保全
列対応・所属補完・転置・取り込み解除は変更したシートだけの手動修正/採否を失効させる。他のシートの保留・除外を維持し、全体の重複・既存差異は再分類する。マスタ変更や元データの再読込は従来通り全体を初期化。未対応/読取不可シート数を結果と最終確認に表示し、未対応シートを暗黙登録しない。合成WPFスモークで他シートの設定変更後の保留維持と確定ボタン状態を検査。
追加：空欄/読取不可だけの元データは既存プレビューを置き換えない。列対応済み等の未登録作業を新しい表で上書きする場合には明示確認する。別シートの列対応確定後も保留が維持され、空欄置換を拒否する合成スモークを追加。

## 次期まとまり：Excel取り込みの確認品質
予定ファイルの可視シート見本（最大12行×12列、文字列120字、表示不能を明示）と列選択。全列・行の自動推測はしない。予定貼付/ファイルで追加・既存・要確認・見出しの件数を明示し、プレビュー後に元データまたは保存済みGoogle候補が変化したら再確認を要求。名列の複数領域切替は前の入力をダイアログ内の下書きに保持し、全領域の検証後のみ確定。選択範囲で見出しを認識できなければ先頭行をデータとして提示（列の本人確認は維持）。通信・保存形式・権限変更なし。

### 共通資産との適合性（2026-12-13）
[TECH_ASSETS](https://github.com/moyashimisosoup/app-factory/blob/main/docs/TECH_ASSETS.md) / [AI Bridge #64](https://github.com/moyashimisosoup/app-factory/issues/64) / [WIN #61](https://github.com/moyashimisosoup/app-factory/issues/61) を照合。DATAは抽出候補として合成Excelと確認契約を継続、QUALITYは既存の固定版CIを維持。WINは現行更新/Setupを置換せず既存採用済み監査を維持、署名・移行は別検収。AI Bridgeはローカルの入力案→プレビュー→本人確認の考え方のみ適合、外部AI adapter/送信はAGENTSの制約により保留。SYNCの汎用再送は現行Google同意境界と異なるため導入しない。コードコピー・新権限なし。

追加仕上げ：週間時間割の置換案もプレビュー後のデータ変化で失効、確認後にも再照合。予定表ファイルは必須列の重複・時刻列の重複・不正開始行がある間プレビュー不可。貼付予定のWPFスモークで外部状態変化時の登録拒否と再確認を検査。

## v0.1.44配布候補
v0.1.43公開後の初回検証はオフライン用ハーネス取り違えで失敗、[独立公開更新検査](https://github.com/yama-books/komu-desk/actions/runs/49034691857) が成功。再発防止として `tests/KomuDesk.Update.Integration` はオフライン候補検査（3引数）、`tests/KomuDesk.Update.PublicIntegration` は公開版発見・取得・起動検査（1引数）に固定。候補CIで双方を旧版コードに対してビルドするが、公開用は実行しない。公開ワークフローは後者のみ、旧版ソースと固定digestを確認し、実公開版検査を実行する。既存の隔離環境ガード・既存データ拒否・合成データ限定は維持。


## AI連携の適用境界（2026-12-13）
本人方針：AI経由の名列取り込みは対象外。時間割・予定表は採用候補。
- AI経由の名列の入力・取得・分析・検索・出欠変更は対象外。通常のローカル名列取り込みは従来通り。
- 時間割・予定表は、非機密の入力案をローカルで受け取る方式から評価する候補。既存の列対応・確認・差分・失効・確定処理を再利用し、AI案を直接保存しない。
- 入力案の種類を明示し、許可フィールド以外・個人名・生徒ID・出欠・備考等を含むデータは対象外。自動検査だけで機密性を保証しない。本人が内容を確認してから通常UIで確定する。
- 入力案の受信とアプリからAIへの情報提供を別権限とする。既存校務データの外部AI送信・直接MCP接続・Google書込の自動発火・新通信権限は対象外。非機密の合成資料によるローカル評価を先行候補とする。
- [AI Bridge #64](https://github.com/moyashimisosoup/app-factory/issues/64) の確認契約を参照。現時点では設計方針のみ、実装・実データ利用・配布承認ではない。AGENTS.md の現行制約を維持する。

### AI非依存の入力規格候補
[外部生成データ取り込み規約 v1](EXTERNAL_IMPORT_CONTRACT.md) と [英文変換依頼文](EXTERNAL_IMPORT_PROMPTS.md) を先行整備。現行予定TSVと完全週間時間割XLSXを再利用し、新JSON/MCP/APIは必要性が判明するまで保留。時間割の全置換・欠測扱い・個人情報の境界を明示。合成E2E、実機確認、UIへのコピー導線は未実施。

### 外部入力候補の区切り（PR #63）
合成コアと時間割3段階UIのCI全6成功（49051242731）。予定貼付に任意の変換依頼文を追加し、入力・確認・登録・通信契約は維持。最新CI、実機、実際の別AI変換、配布は未確認。追加AI機能の導入ありきにせず、通常Excelの読み取り品質、日常UI、Google同期の実用性、APP-038受信互換性へ優先を戻す。

## 通常Excel品質：結合セル・日付欠落の保護
PR候補。週間・日別固定形式と年間予定、任意列指定の予定Excelで、選択範囲と重なる結合を座標付きで拒否する。範囲外の飾り結合は維持。結合の自動展開は同一授業/複数時限や複数行事の意味を推測するため未採用。日付の欠落した日別授業行・年間予定行を黙って無視しない。原本非変更、マクロ/外部リンク/数式評価なし。既存名列取り込み・書式対応・通常入力・通信は変更しない。合成回帰試験追加、CIと実原本の検収は別。次は表示形式・数式キャッシュ・予定の特殊時刻の境界を検討。

### 日付・時刻の型と精度の保護（PR #64）
結合セル/欠落対策のPR CI #49071644361 は全6成功。セル型・数値書式を保持し、日付欄の年なし数値文字列・時刻/経過時間書式・不正styleを拒否する。1900/1904日付系、明示ISO日付型（時刻なしまたは00:00:00）、年を含む日本語日付・全角構造値を扱う。予定時刻は時刻書式またはGeneralの数値分数、あるいは明示時刻文字列（秒00のみ追加許容）を分単位で正確に登録し、秒の丸め・経過時間・日付時刻の切り捨て・割合・数値文字列の推測は行わない。数式は保存キャッシュのみ、空文字キャッシュと欠損を区別。日付の任意カスタム書式の完全解釈・数式再計算・原本への書込なし。合成17項目追加、最新CI未確認。名列取り込みの表示値処理は既定styleも認識するが取り込み契約は維持。実原本の適合・実機は別検収。

### Excel取り込みの修正導線（PR #64）
日付・時刻対策 push #49084686288 / PR #49084692827 各6成功。任意列の予定ファイルで問題箇所をセル番地・項目別に表示し、複数の不正項目を同時検出。正常な日付/名称/時刻は要確認行でも表示するが登録対象外。要確認行のみ表示できる絞り込みは表示限定であり、確定対象は全プレビューの追加行のまま。元Excelの再読込は既存列対応・開始行を可能な限り維持し、消えた列は未選択とし、古い確認を破棄。シート一覧そのものの変更はファイルを開き直す必要あり。週間時間割のエラーに番地を追加。原本の修正は本人がExcelで行う。自動修正・原本書換・通信なし。合成コア6件追加。WPFの実操作は未検収、最新CI未確認。

## 日常カレンダーの表示日・一覧期間
PR #64 main CI #49106688663 全6成功を確認。月セル選択時に日付欄も同期（再構築による二重イベントを抑止）。月/週/日から一覧へ移る際、選択日が範囲外なら選択日を起点に以前の期間幅を保持。日付指定・今日・一覧送りでも既存の期間幅を維持（一覧の今日/今週/今月プリセットは従来通り）。開始/終了の逆転、欠落、366日超をインラインで表示して確定不可。月末隣接セルをクリックした瞬間はダブルクリック導線維持のため月グリッドを再構築しない。合成UI3操作検査を拡張。保存・通信・既存予定/実績の変更なし。実機/DPI検収、最新CI、配布は別。

## v0.1.45-preview 配布候補（2026-12-14）
PR #65 push #49107797716 / PR #49107835156 各6成功、main f782075621d93ca76efef10124d98c49ddd0b872へ統合・tree一致。公開版v0.1.44のタグ実体5d20fcf07140569b5b24f7a79fff3ac195379dc0を旧更新コードに固定。外部入力の置換先に別学年・不明学年・規格外時限が存在する場合は確認前に拒否する追加保護と合成4検査を追加。版番号・アセンブリ・オフライン/Web Setup・降格保護・CI候補名・独立公開/オフライン更新検査の版を揃える。候補CIでは公開更新ハーネスはビルドのみ。公開版は変更しない。本人のWindows実機・原本Excel・実AI変換・通信監査・署名は未検収。APP-038連携は受信側既存PR #6に差分記録済み、受信コードは未変更。

### v0.1.45限定移行
旧同期タスク名の一時的な移行導線を追加。詳細と次版削除条件は [DAILY_UI_ROSTER_TASK_MARKS.md](DAILY_UI_ROSTER_TASK_MARKS.md)。現行の送信条件・競合・最小権限の維持。追加合成試験・CI待ち。公開・実機・実通信は未実施。

## 次期開発：通常Excel週間時間割の置換確認
v0.1.45候補PR #66（c6e3f8e）push/PR全6成功・649コア合格、main cbf3f1e16ccd103984c3969d52f8cc1598b99882統合tree一致。公開v0.1.44維持。次期改善ブランチで既存の外部入力と同じ単一学年・6時限の保護を通常Excelにも適用。対象版に別学年・学年不明・範囲外の授業があればプレビューを拒否、複数学年は手動編集。対象版初期未選択、全42枠の現配置と実際に作成した案を差分比較し、追加・授業変更・空き化を区別。変更のみ表示は表示限定。明示確認とデータ変更による失効を維持。合成コア5件・WPF操作回帰追加。保存形式/実績/通信/原本変更なし。v0.1.45配布対象と分離、CI未確認。通常Excelの空白と欠測を区別できない限界は残る。
