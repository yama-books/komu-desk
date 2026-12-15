# APP-034 所有権確認・審査準備（2026-12-15）
## 所有権
Google公式のOAuthブランド審査では、承認済みドメインの所有権をSearch Consoleで確認する。URL-prefixプロパティならHTMLファイルまたはHTMLタグで確認できる。DomainプロパティにはDNS確認が必要。GitHub Pagesのgithub.io DNSを管理する前提を置かない。

1. Museは同じGoogle CloudプロジェクトのOwner/Editor権限を持つ本人アカウントでSearch Consoleを開く。URLプレフィックス https://yama-books.github.io/ を第一候補とし、指定の確認ファイル名と内容、またはmetaタグを取得。公開用検証トークンのみ、ログイン資格情報は共有しない。
2. GitHub APIで yama-books/yama-books.github.io の存在を照合したが404（不存在またはアクセス不可）。ルートサイトの新規作成・公開は承認されていない。既存のユーザーサイトの有無・権限・設定をMuseで確認し、ある場合は公開構成を保持して確認ファイルのみ追加。なければ、ユーザーサイト新規作成の必要性と影響を提示し承認を得る。
3. プロジェクトサイト https://yama-books.github.io/komu-desk/ のURLプレフィックス所有確認は現Repoだけで行える候補だが、ホスト全体の所有権確認を代替できるとは断定しない。Google Consoleでブランド要件を満たすか実測する。既存公開ワークフローは4ファイル固定、HTML確認ファイルは勝手に追加せず、Google発行の実ファイル名が得られてから明示allowlistを更新する。
4. Google指定URLに匿名アクセスして内容一致、Search Consoleの所有権確認成功を読戻し、Verification Centerの理由表示が解消したか確認する。所有権確認とブランド審査合格を分ける。確認ファイルは維持する。既存のPagesプロジェクトは変更しない。

公式: https://support.google.com/webmasters/answer/9008080?hl=ja / https://developers.google.com/identity/protocols/oauth2/production-readiness/brand-verification / https://docs.github.com/en/pages/getting-started-with-github-pages/what-is-github-pages

## Scope宣言・動画準備
現行の認証コードで読み取り2種と任意の所有カレンダー編集1種を使用。Data Accessに現行実scopeを宣言し、Console表示の分類を記録する（実行時scope追加や権限拡大はしない）。審査用理由は GOOGLE_OAUTH_PRODUCTION.md。書込試用制限は保持する。

撮影台本（英語ナレーション、合成データのみ・本人許可済み検収環境）：
- 0:00 Open KOMU DESK. This Windows app organizes a teacher's local schedule. Google Calendar is optional.
- 0:20 Start read-only authorization in the system browser. Show the app name and requested permissions, mask account identifiers and avoid recording tokens, credentials or redirect parameters.
- 0:50 Select a fictional calendar. Explain that the list permission is used only to select calendars.
- 1:10 Sync and show a fictional event in the schedule. Explain that event reading is limited to selected calendars and the configured school year.
- 1:40 Optional write-mode authorization. Show explicit consent, the owned test calendar, one fictional event create/update and one task represented as an all-day event. Explain that no Google Tasks API or event deletion is implemented. If the actual approved test build cannot perform this safely, stop and record the gap; do not stage fake success.
- 2:40 Demonstrate disconnect, local retention/deletion behavior and explain Google account access revocation. Do not claim sync-link erasure unless implemented.
- 3:00 End. Show the published homepage and privacy policy. Do not include real student information, attendance, grades, calendars or secrets.

Video recording, scope registration and submission are not completed. Confirm exact required language and recording requirements in Verification Center before recording. Submit only when branding, scopes, video and current app behavior agree. Preserve written approval gates for actual account usage and submission.
