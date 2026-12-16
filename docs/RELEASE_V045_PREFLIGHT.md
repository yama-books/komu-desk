# v0.1.45-preview 配布実行票（未公開）
2026-12-16 JST。公開は別承認。PR #68を混入させない。
- 固定配布対象 c6e3f8e8599bf9b6ee58d13a35cd539b68679d6e、統合済み cbf3f1e16ccd103984c3969d52f8cc1598b99882、tree f5e209a8b8201ab37a2fc79c6a73981650ec812c 一致。
- push 49558383372 / PR 49558400023 各6ジョブ成功、649コア合格。main #49584043337 全6成功。
- CI artifact 16886319336（更新候補）/16887199094（Setup）、期限 2027-01-14 UTC。artifact archive digest と内包ファイル digest は別。
- read-only preflight は exact SHA/CI/統合tree/6配布ファイルのSHA256を確認、Release/タグを作らない。
- 正式公開操作は本workflowがmainに存在し、所有者の明示承認のもと workflow_dispatch を main で実行、approval に v0.1.45-preview を入力する。pushではpublish jobを実行しない。既存release/tagを置換しない。公開後は匿名6資産・v0.1.44からの独立更新E2Eを行う。
- 旧タスク表記移行は本人操作。実機・原本Excel・実通信・署名未検収。校務データの本番利用を認めるものではない。
