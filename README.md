# KOMU DESK（校務デスク）

Local-first Windows desktop planner for teachers: timetable, calendar, lesson counts and tasks.

今日の授業・予定・タスクをデスクトップの片隅に表示し、年間の授業時数管理と連動する教員向けアプリ。モノクロを基本とし、学年・クラスのバッジのみ任意の色を使用します。

## 設計方針
- Windows向け。時間割・年間予定・授業計上・進度・名列・出欠・タスク・帳票はローカル処理。
- 外部通信は任意の Google Calendar 読み取り連携・必要なOAuth・任意のGitHub Releases更新。評価版の限定送信は明示設定・所有カレンダー・送信確認等の条件付きで、機密データのない試用環境のみ。Google Tasks、外部AI、テレメトリ、クラウド保存なし。
- 既存Excelを読み取り専用で取り込み、授業数を再計算。原本・実データ・個人情報は公開しない。
- オフラインで主要機能が完結することを必須とする。

## 設計文書
- [基本設計](docs/DESIGN.md)
- [授業計上エンジン・データモデル](docs/LESSON_ENGINE.md)
- [Excel移行・通信境界](docs/IMPORT_AND_PRIVACY.md)
- [更新仕様](docs/UPDATE.md)
- [UI・操作設計](docs/UI_SPEC.md)
- [開発ロードマップ](docs/ROADMAP.md)
- [開発・安全規則](AGENTS.md)

## インストール（v0.1.29評価候補）
日本語セットアップで配置先、スタートメニュー、デスクトップ・自動起動を設定します。管理者権限不要のユーザー単位、既存ZIP更新方式継続。未署名の候補、実機検収と公開は別工程。[インストーラー仕様](docs/INSTALLER.md)。

## 状態
2026-12-14：公開評価版 v0.1.44-preview。次期 v0.1.45-preview 候補は外部作成時間割・予定表変換支援、Excel読取と修正導線、カレンダー日付・一覧期間保持を改善。候補のCI・配布は別工程。[開発記録](docs/DAILY_ABC_NEXT.md)。実機・通信検収は別工程です。

2026-11-24：App Factory [Issue #23](https://github.com/moyashimisosoup/app-factory/issues/23) からPublicリポジトリを生成し、初期設計を保存。実装、CI、配布、Windows実機確認は未実施。ソース公開とアプリ配布は別工程。

次はWindows上の軽量なオフライン常駐技術の比較試作。公開Repoに実データを保存しない。
