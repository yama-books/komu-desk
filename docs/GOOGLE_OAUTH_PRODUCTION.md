# APP-034 Google OAuth 本番化・審査準備
2026-12-15 JST / 設計候補、承認・公開・実通信未実施。対象コード main f782075621d93ca76efef10124d98c49ddd0b872。v0.1.45候補 PR #66 と分離する。

## 目的と判断
利用者ごとのテストユーザー登録をなくし、通常のブラウザ認証→表示カレンダー選択→同期で利用可能にする。KOMU DESKのローカルファースト方針を維持する。Googleアカウントはアプリ全体へのログインではなく任意のCalendar連携に限定する。

- Google Auth Platform > Audience: External / Testing は許可リスト100人、テスト由来の更新トークン期限（Calendarでは通常7日）。External / In production は許可リスト不要。ただし機密/制限付きスコープの未確認警告・累計100新規利用者上限が残り得る。少人数例外は限定運用に留め、一般配布前はブランド及び必要なスコープの審査を完了する。Personal mode、Internal、別プロジェクトへの分散で審査を回避しない。学校Workspace管理者の制限は別。
- 既存配布用OAuthクライアントをConsoleのClientsと配布資産の由来で照合し、開発/本番のプロジェクトを分離する計画を作る。既存利用者への影響、再認証、審査状況を確認するまで現行クライアントの削除・再作成や切替を行わない。OAuthクライアント設定は承認済みの配布工程から供給。Webサーバーの秘密、ユーザートークンを同梱・公開しない。インストール型client secretは機密保持の根拠にしない。
- 本番ステータス変更、ドメイン取得/公開、OAuth審査申請、実アカウント試験、アプリ配布は独立ゲート。現時点でConsoleの実プロジェクト/設定/権限/配布済みクライアント同一性は未照合。

## 先行実績を活用する方針（2026-12-15追記）
基本認証だけを使う別アプリで、GitHub Pagesの紹介・プライバシー・利用条件ページ、BrandingのURL/承認済みドメイン登録、AudienceのPublish app、External/In productionの読戻しが成功した既存運用を参照した。個別のプロジェクト情報・内部記録は公開しない。再利用するのは静的ページの構成、順序、公開後のHTTP確認と設定読戻しであり、OAuth client/secret、別アプリの同意画面、実ユーザーのデータ、審査済み扱いではない。
KOMU DESKの3つのCalendar scopeは基本ログイン権限とは異なる。Google公式の分類とVerification Centerを照合し、必要な審査を別途行う。既存のgithub.io所有環境を利用できる可能性を優先するが、以前のBrandingへの登録成功は、Google Search Consoleの所有権確認やCalendar scope審査合格の証拠ではない。URLの現時点の疎通・Pages設定は未確認。
公開先は第1候補として本Repoの独立した静的Pages（例: https://yama-books.github.io/komu-desk/）、第2候補として本人が管理する既存PagesドメインのKOMU DESK専用ページ。いずれもGoogleの承認済みドメイン入力、Search Console所有権確認、管理者権限、サイト内容と連絡先を先に照合する。新規有料ドメイン取得、別Repo作成、別アプリのページ改変はしない。候補URLは未公開・未疎通であり現行の正式URLとしない。

## 進め方
1. Console [Audience](https://console.cloud.google.com/auth/audience)・[Clients](https://console.cloud.google.com/auth/clients)・[Data Access](https://console.cloud.google.com/auth/scopes)・[Branding](https://console.cloud.google.com/auth/branding)・[Verification Center](https://console.cloud.google.com/auth/verification) を所有者が確認。Calendar API、有効なDesktop client、External、Publishing status、各scope分類、審査状況、100上限の現況、連絡先を記録（実値は公開Repoに書かない）。
2. アプリ紹介、プライバシーポリシー、利用条件を同一の管理ドメインで公開できるよう準備。候補は既存の所有ドメインまたはGitHub Pages（専用ドメイン所有確認の可否をSearch Consoleで実査。github.io共有ドメインの承認可否を仮定しない）。本PRの site-draft は公開用原稿のみ、Pages設定・DNS変更なし。連絡先/管理主体/最終発効日を所有者確認し、公開直前に最新版の動作と照合。
3. 所有者承認後、既存利用者への影響を確認してAudienceのPublish app。未審査状態での広域配布はしない。限定少人数の試験で事前登録不要・認証更新・管理者制限を確認。認証失敗で旧キャッシュや旧セッションを不用意に破棄しない。
4. ブランド審査、結果確認・Publish branding、Data Accessの分類を再確認しVerification Centerから必要なscope審査を申請。一般利用者へ機密性の高い/制限付き権限を要求する前に必要な審査を完了する。少人数例外はGoogle公式条件を満たす場合だけ。必要な公開URL、英語の用途説明、未登録の合成カレンダーで認可/各権限利用を示す限定公開動画を用意。Googleからの追加要求は確認して対応。完了日・成功を予測しない。
5. 同期の簡略化は別の実装PRで行う。通常の3段階と詳細設定の分離、認証設定が同梱されていれば利用者によるJSON設定不要。同期に必要な範囲だけ取得。読取が既定、書込は個別明示選択→完全な再認証（Desktopのincremental authを仮定しない）。中止・拒否・期限切れ・認証エラーは説明と復旧操作を表示する。認証/再認証だけで予定送信しない。カレンダーID/リンクを使ってアカウント切替を推測せず、別アカウント又はクライアントへの切替時に旧同期リンク・自動同期設定を隔離/失効する方式を先に設計する。既存の権限・scope・Google通信許可範囲を変更しない。

## 現行コードと審査用scope説明（英語原稿）
| scope | Justification |
|---|---|
| https://www.googleapis.com/auth/calendar.calendarlist.readonly | List calendars accessible to the user, so the user can select calendars to display. The list includes calendar IDs, names and access roles. No calendar creation or subscription changes. |
| https://www.googleapis.com/auth/calendar.events.readonly | Read event summaries, dates and times for selected calendars within the configured academic year and display them beside locally maintained schedules. Read-only access is the default; calendar list access alone does not expose events. |
| https://www.googleapis.com/auth/calendar.events.owned | Optional, explicit write mode for creating and updating ordinary events and mirroring local tasks as all-day events in selected calendars owned by the user. The app verifies ownership, stable IDs, prior observations and ETags, with no Google Tasks API and no event deletion operation. The scope itself also authorizes deletion; the app does not implement it. Read-only scopes cannot create or update events. |
分類はConsoleの現物を確認。取得の通常projectionは一覧ID/名称/role及び予定ID/summary/start/end/status。書込前照合は対象単発予定のdescription・ETag・主催/参加者有無等の適格性情報も取得する（通常一覧とは区別）。Calendar adapterに学校データのDBアクセスなし。ブラウザPKCE S256/state/loopback、Windows DPAPI CurrentUserの認証・キャッシュ・リンク保護。通常バックアップへの認証・キャッシュ混入禁止。読み取りのみと書込モードの実装を混同しない。

## 審査動画・受入チェック
- 英語のGoogle認可フロー、アプリ名、ブラウザのclient ID（token/秘密・実アカウントの機密情報は映さない）。架空データ、許可済み試験カレンダーのみ。
- 未連携→読取認証→対象選択→取得→ローカル表示。未選択カレンダーを取得しない。再起動時キャッシュ表示と必要時の再認証。
- 書込を希望した場合のみ再認証→所有先選択→架空予定の作成・編集、架空タスクの同期、競合時の保護。参加者/繰返し/削除なし。明示的に許可した自動タスク同期は設定を説明し、取込/復元の暗黙送信なし。
- ローカル連携解除、Googleアカウント側アクセス取消の案内。現コードの解除はcalendar-state.binを消去するがlocal-google-sync.binのリンク保全は別。プライバシーポリシーの削除方法確定前にこの差を検証し、UIのリンク履歴削除/無効化手順を設計。実装未完了を機能として宣伝しない。
- 失効・拒否・ネット切断・アカウント切替・権限取消、他人のカレンダーへの書込不可、合成通信監査、Windows実機、未登録の許可済みアカウントでの認可（限定公開段階のみ）。公開版・候補・実機検証・正式審査の証跡を分ける。
- 実名列、出欠、授業実績、原本、秘密、実セッション情報はRepo/CI/動画に入れない。書込評価版の既存制約を解除しない。

## 共通化候補
App Factory TECH_ASSETS の AUTH にOAuth本番化の運用チェックリスト・scope最小化・Desktop固有の保管/再認証・審査証拠を還元候補として扱う。OAuthプロジェクト、client、ユーザーデータ、権限を全アプリで共用しない。既存AUTH（JWT/gateway）とは用途が異なり、実環境検収前に共通ライブラリやStableとしない。正本へのリンクを利用。

## 公式資料（2026-12-15照合）
- https://developers.google.com/identity/protocols/oauth2/production-readiness/overview
- https://developers.google.com/identity/protocols/oauth2/production-readiness/sensitive-scope-verification
- https://developers.google.com/identity/protocols/oauth2/production-readiness/brand-verification
- https://developers.google.com/identity/protocols/oauth2/policies
- https://developers.google.com/workspace/calendar/api/auth
- https://developers.google.com/identity/protocols/oauth2/native-app
- https://support.google.com/cloud/answer/13464323

追加の公式参照: https://developers.google.com/identity/protocols/oauth2/production-readiness/policy-compliance および https://developers.google.com/identity/verification/authentication-verification 。

## 実装第2段階（2026-12-15）
App FactoryのPAGES_ACTIONS_DEFAULTを参照し、site-draft/oauth の4ファイルだけを明示allowlistで検査・出力する scripts/build_oauth_site.py と専用CIを追加。通常PRはプレビューartifactのみ。mainで明示workflow_dispatch、publish=true、最終原稿のdraft/noindex除去、既存PagesのSource確認、github-pages環境の所有者承認を満たす場合だけ公開ジョブへ進む。現原稿では公開ビルドが失敗する設計。Pages enablement/環境設定は未実施、全Repoを公開artifactにしない。認証UIの通常案内から管理者向けOAuth設定を分離し、既存ユーザーに再認証ラベル、OAuthの固定エラー分類と復旧メッセージを追加。raw応答/秘密/URLを表示しない。合成6ケースで失敗時にCalendar GETしないことを検査。アカウント切替や旧リンク保全、scope、データ保存、送信処理は未変更。PR #66とGooglePanel.csの近接変更を統合時に照合する。Google Cloud実画面の読取は接続サービスの残高不足により未開始。支払い、設定、審査、公開なし。

## 本番化CHECKPOINT（2026-12-15夜）
PR #67統合 main 276b02e、[Pages CI](https://github.com/yama-books/komu-desk/actions/runs/49551167087) 全3成功を確認。公開URL https://yama-books.github.io/komu-desk/ ・privacy.html・terms.html。Muse報告では公開内容確認・Branding 3 URL/承認済みドメイン・Audience External/In production の読戻し成功。テスト登録制限解除済み、未登録アカウント実認証は未実施。Verification Center未検証、ブランド確認要、Data Access未登録のため現表示は確認不要（実際の3 scopeの審査免除を意味しない）。Search Console未確認。旧クライアント維持。公開サイトの直接取得は本セッションで失敗、Google設定も独立再確認していない。次工程は所有権・ブランド、実scope宣言/分類、動画、審査、実認証、既存同期リンク保護。詳細は [実施票](GOOGLE_OAUTH_CONSOLE_CHECKLIST.md) と [所有権確認・動画手順](GOOGLE_OAUTH_VERIFICATION_NEXT.md)。
