# Google OAuth 本番化 実施票（未実行）
APP-034 / PR #67。秘密値・実アカウント名・個別のプロジェクトIDはこの公開票に記載しない。

| 順番 | 実行内容 | 合格証拠 | 現況 |
|---|---|---|---|
| 1 | 現行配布用Desktop clientとCloudプロジェクトを照合 | Clients画面と配布構成の一致を所有者が確認 | 未確認 |
| 2 | Brandingのアプリ名、サポート連絡先、開発者連絡先を確定 | 所有者承認 | 未確認 |
| 3 | Pagesの公開先、所有権、既存サイトへの影響を確認 | Search Consoleで対象ドメインを確認できること | 未確認 |
| 4 | 紹介・privacy・termsを公開 | HTTPS匿名アクセス200、相互リンク、実機能と記述一致 | 原稿のみ |
| 5 | Brandingに3 URLと承認済みドメインを設定 | 保存後の読戻し | 未実施 |
| 6 | AudienceのExternal/In production設定 | 確認操作・再読込後の本番表示 | 未実施 |
| 7 | Data Accessの実scope分類とVerification Centerの要件確認 | scope別理由・動画・審査状態 | 未確認 |
| 8 | 必要なブランド/データアクセス審査 | Googleの確認済み状態・対象scope一致 | 未申請 |
| 9 | 事前登録なしの許可済み試験アカウントで認証・取得 | 実機の結果、同意画面、失敗時保全、通信監査 | 未実施 |

順番6と7–8はGoogleの実画面に従う。本番切替と一般配布許可は別。未審査での試験は公式例外に合致する場合のみ。Google側の設定変更、Pages公開、動画提出、実認証は所有者の承認範囲で行う。既存OAuthを削除・再作成しない。書込試用制限を解除しない。

## 判定の区別
- テストユーザー登録不要：Audience本番の読戻しと対象アカウントでの実試験。
- 未確認警告なし：実際に要求するscopeの審査状態と新規利用者の同意画面で確認。
- 学校アカウント利用可：Workspace管理者規定に基づく確認。
- 再認証の負担軽減：Testing由来の期限がなくなることと、トークン失効・取消などの別要因を区別。
- 一般配布可能：上記に加えアプリの通信/アカウント切替/データ保全の検収と配布承認。

公式情報: [状態](https://developers.google.com/identity/protocols/oauth2/production-readiness/overview) / [ブランド](https://developers.google.com/identity/protocols/oauth2/production-readiness/brand-verification) / [機密性の高いスコープ](https://developers.google.com/identity/protocols/oauth2/production-readiness/sensitive-scope-verification) / [Calendar権限](https://developers.google.com/workspace/calendar/api/auth)。

実装追加：PR内の専用OAuthページ検査CIはdraft artifactまで。最終公開は所有者による連絡先・原稿・ドメイン確認後にmainで手動実行。Pages Sourceの変更は別承認。