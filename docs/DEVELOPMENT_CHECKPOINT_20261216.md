# APP-034 KOMU DESK 開発到達点 — 2026-12-16

公開可能な技術記録。実セッション情報、学校データ、OAuth秘密情報は記載しない。

## 確認済みソースと配布
- v0.1.44-preview: 現行公開版（2026-12-13 07:49:24 JST）。
- v0.1.45候補: [PR #66](https://github.com/yama-books/komu-desk/pull/66) 統合済み。検証対象main: cbf3f1e16ccd103984c3969d52f8cc1598b99882。候補 c6e3f8e8599bf9b6ee58d13a35cd539b68679d6e と統合tree一致（前回確認）。
- [main CI #49564638871](https://github.com/yama-books/komu-desk/actions/runs/49564638871) / [#49564402575](https://github.com/yama-books/komu-desk/actions/runs/49564402575) 各6ジョブ成功。Ubuntu core 649 PASS。最新CI更新 2026-12-15 23:40:40 JST。
- 新版未配布。配布前候補検証と公開後の匿名DL・実更新E2Eは区別。本人Windows・署名・実Excel・実通信監査未検収。

## 統合済みの主な成果
- PR #63: 非機密の予定表/時間割の外部変換支援。英文プロンプトのコピー、既存予定TSV、全42枠明示の時間割TSV、欠測/重複保護、差分と本人確認。AI API不要。名列・出欠・成績のAI取り込み対象外。
- PR #64: Excel結合セル/日付欠落の保護、セル型と日付時刻書式の検証、数式キャッシュ確認、セル番地別エラー、要確認絞込、列対応を保持した再読込。
- PR #65: 選択日と日付欄の同期、月週日一覧間の期間保持、一覧期間の不正値防止。
- PR #66: v0.1.45版番号、インストーラー、v0.1.44からの候補更新検証、外部時間割の単一学年/規格保護、旧タスク表記の今回限定移行。
- 旧タスク表記は【完了タスク】→✓、【タスク】→□。既存同期済みの厳密一致・所有先・観測/日時一致のみ対象、summaryだけ更新、競合上書き・新規作成なし。v0.1.45の実利用・移行後、v0.1.46では専用UIと移行処理を削除する（一般同期は維持）。参照 docs/DAILY_UI_ROSTER_TASK_MARKS.md。
- PR #67: OAuth認証復旧案内、静的ページの公開機構、審査資料。Pages [#49551167087](https://github.com/yama-books/komu-desk/actions/runs/49551167087) 全3成功。公開サイト https://yama-books.github.io/komu-desk/ と privacy.html / terms.html。別途実施報告では External/In production、Branding読戻し、事前登録制限解除済み。Google管理画面の独立再確認・未登録アカウント実認証は未実施。正式審査は未申請。所有権/ブランド、現行3 scope宣言・分類、動画・正式審査は残存。現行client・権限維持。

## 次期候補（未統合）
- [Draft PR #68](https://github.com/yama-books/komu-desk/pull/68)、branch fix/app034-weekly-review-safety、HEAD cd82d823aa646a52630f816dffc3eb61943952f5、base cbf3f1e16ccd103984c3969d52f8cc1598b99882。mergeable=true（今回読取）。
- 通常Excel週間時間割にも単一学年/6時限置換保護を共通化。明示対象版、全42枠の変更前後、変更のみ表示、本人確認、古いプレビュー失効。外部入力も実際の準備済みグループ比較を利用。
- [PR CI #49564948322](https://github.com/yama-books/komu-desk/actions/runs/49564948322) / [push #49564901472](https://github.com/yama-books/komu-desk/actions/runs/49564901472) 各6成功、Ubuntu core 654 PASS（5増）、最新CI更新 2026-12-15 23:40:50 JST。
- 合成CIのみ。複数学年一括/部分置換未対応。通常Excelの空欄と読み落としは区別できない。原本照合必要。v0.1.45配布候補と分離。

## 優先工程
1. v0.1.45配布は検証済み cbf3f1e のコードを基準に、承認範囲・公開ワークフロー・評価制限を確認。PR #68を混ぜず、公開後E2E、匿名DL、実機更新/データ保全/ロールバックと旧表記移行の検収を分ける。
2. PR #68の差分・base・CIを再照合し、次期として統合。DPI/スクロール/キーボード・日常動線を改善。名列3段階UIの分かりやすさを基準にするが日常入力は多段階化しない。
3. Google同期: アカウント切替時の旧リンク・自動同期設定の隔離/失効、連携解除時の履歴管理、競合/復旧。追加scope・自動送信・通信拡大は別承認。審査関連のブラウザ作業は独立管理し、本体開発を止めない。privacyと動作を一致させる。
4. APP-038: 旧受信Draft PR #6と互換性差分の[既存記録](https://github.com/moyashimisosoup/time-estimate-checker/pull/6#issuecomment-7671785105)を参照し最新mainを再確認。旧PR一括マージ不可。合成.NET実出力と受信テスト、完了・予定変更履歴、null/zero、重複・競合を検証。着手遅延と所要時間超過を混同せず、経過時間を実働時間とみなさない。自動紐付け・アップロードなし。
5. 実機検収・学校利用規則・署名・実通信監査。授業時数/出欠/考査/年度切替の既存品質維持。App Factory TECH_ASSETS、Issue #64、Windows Kit、AUTH/AI Bridgeを必要に応じて照合し重複導入しない。

## 安全・参照
AGENTS.md、docs/DESIGN.md、ROADMAP.md、DAILY_ABC_NEXT.md、GUIDED_FLOW_AUDIT.md、ROSTER_IMPORT_THREE_STEPS.md、M20_PHYSICAL_ACCEPTANCE.md、AF_WINDOWS_PACKAGE_AUDIT.md、EXTERNAL_IMPORT_CONTRACT.md、EXTERNAL_IMPORT_PROMPTS.md、GOOGLE_OAUTH_PRODUCTION.md、GOOGLE_OAUTH_CONSOLE_CHECKLIST.md、GOOGLE_OAUTH_VERIFICATION_NEXT.md。
ローカル優先、DPAPI保護、名列・出欠・授業実績の外部送信禁止、既存の限定評価・明示同意・所有カレンダー・安定ID・競合保護を維持する。旧PRの一括統合や実データの投入を行わない。
