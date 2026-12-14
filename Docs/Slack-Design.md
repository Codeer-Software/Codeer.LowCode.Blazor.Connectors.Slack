# Slack ｜ CLBメンション通知の仕様・設計

**名前**　`Codeer.LowCode.Blazor.Connectors.Slack`。配信用NuGetは `Codeer.LowCode.Blazor.Connectors.Slack.Server` を提案する。初版の利用場面は「CLBのリッチテキストで自分がメンションされ、Slackの個人DMから対象レコードを開く」。Slackをデータソース一覧に追加する操作は不要。

## 現行実装で変える箇所

`RichTextField` は通常保存・自動保存の成功後に、新たに追加された利用者を計算して `MentionNotifyRequest` を別要求で送る。`MentionApi` は保存済み本文、書込み・閲覧権限、利用者の有効性などを確認し、メールを応答後に送信する。現行の送信待ちはメモリ上にあり、新規メンションであることをサーバーだけで再判定するための旧本文やイベントIDは要求に無い。現行メールを呼ぶだけではSlack専用ユーザーも、再送の区別も扱えない。[RichTextField](https://github.com/Codeer-Software/Codeer.LowCode.Blazor.Extras/blob/7b2a75fc09105402b6205a31e3601f01bef21e12/Source/Codeer.LowCode.Blazor.Extras/Fields/RichTextField.cs)／[MentionApi](https://github.com/Codeer-Software/Codeer.LowCode.Blazor.Extras/blob/7b2a75fc09105402b6205a31e3601f01bef21e12/Source/Codeer.LowCode.Blazor.Extras.Server/Mention/MentionApi.cs)

StarterのCookieホストは `ExtrasApiTable` で `MentionApi` を組み立てている。ここを接続点にする。M365の `TeamsNotifier` はホストから明示的に呼ぶ1件配信の部品。Slackもこの粒度にそろえ、メール・Teams・Slackの選択はExtras／ホスト側が受け持つ。[Starterの登録](https://github.com/Codeer-Software/Codeer.LowCode.Blazor.Starter/blob/97f3d87304132d96a59c25f85f068edb52190894/Source/Hosts/Cookie/LowCodeApp.Server/Extras/ExtrasApiTable.cs)／[既存のTeams通知](https://github.com/Codeer-Software/Codeer.LowCode.Blazor.Connectors.M365/blob/041212c6a884922851a98f307ba7adcc5c860282/Docs/Teams.md)

| 層 | 変更案と責務 |
|---|---|
| Extrasのフィールド設定 | 新しい通知先設定を任意追加。未指定は現行のメール設定に従う。Slack単独・メール併用を選択できる。教材・既存デザインを読み込んでも保存時に設定を書き換えない |
| RichTextField／MentionApi | メールひな型の有無とチャネル共通の通知判定を分ける。認可済みCLB利用者IDを確定してからメールアドレス・Slack ID・Teams IDを各配送先で解決。宛先やSlackトークンをブラウザから受け取らない |
| ホスト | マルチテナントの `TenantId + 接続名` から設定を解決。同一テナントの `CLB利用者ID → (Slack Team ID, Slack member ID)` を一意に設定。受信者のレコード閲覧権限を確認できない場合はDMを送らない |
| Slack.Server | 提案API `SlackNotifier.SendAsync(SlackNotification, CancellationToken)`。DMを開いて投稿。`Sent / Failed / Unknown` と内部理由コード、成功時に `channel, ts`。トークンはサーバーに限定。M365への参照なし |

**配送先ごとの資格条件。** 自分自身、無効な利用者、本文にいないID、権限を持たない送信者を除外。メール未登録もSlack IDがあればDM可能。初版のSlackは個別メンションのみ。「全員」の展開は送信対象外としてDesignerに明示し、既存メールの「全員」の扱いはメール側に委ねる。新規設定で「全員」を採用する場合はサーバー側で対象・上限を確定する。

## 保存、重複、障害

1. 現行の保存後通知の通信境界を維持する場合、同じ保存に属する再要求を識別する安定したIDを追加する。推奨は、ホストが保存結果に付与・検証する一意な変更ID。既存のレコードIDだけでは同じ人への別コメントを区別できない。ベンダー接続に安定した保存識別子が無ければ、ホストで保存操作ごとのIDと対象・本人・結果を対応付ける。クライアントが勝手に変えたIDを配送の根拠にしない。
2. 通知APIで認可・宛先を確認し、`(TenantId, Provider, Connection, ChangeId, Field, ClbRecipientId)` の一意制約で新規配送だけを永続化する。別プロセスのワーカーで期限付きリースを取得。各配送の成否を別々に保存する。既存メールを新ワーカーと現行送信の両方に渡さない。
3. `Pending → Sending → Sent / Failed / Unknown`。明示的な429のみ指定秒後に再配信。DMを開く段階での失敗と、投稿送出後の応答消失を分ける。投稿中のプロセス停止で受付を判定できなければ `Unknown` へ。処理前後の停止試験で二重送信を確認する。メール・Teamsごとに同じ状態記録を採用できる。
4. 保存成功と別要求の間で画面を閉じると、通知が登録されない窓が残る。この窓を閉じる要件では、ホストの保存確定と通知予定を同一DBトランザクションへ入れるか、変更履歴から欠落を補完する。外部SaaSの保存とホストのキューを同一トランザクションとして扱わない。

## 設定例と受入基準

```json
{
  "Slack": { "Connections": { "Internal": { "ExpectedTeamId":"T_EXAMPLE", "BotTokenSecret":"Secrets/Slack/Internal" } } },
  "MentionDelivery": { "Providers":["Email","Slack"], "SlackConnection":"Internal", "IncludeBusinessText":false }
}
```

上は新規提案のホスト設定形式。リンクはCLBが許可したHTTPSオリジンとレコードIDから生成し、遷移後に閲覧権限を再確認。フォーム本文・顧客名・添付ファイルは既定のDMに含めない。

| ケース | 合格条件 |
|---|---|
| 旧デザイン／メール専用、Slackのみ（メールアドレスなし）、メール＋Slack | 意図した配送先だけで動作し、メールテンプレートや履歴の既存テストが通る |
| 権限のない投稿者・受信者、別テナントに同じCLB利用者ID、別チームのトークン | 誤配信0。IDを応答やログで別テナントに返さない |
| 通常保存・自動保存・保存失敗・新しいコメント・同じ要求2回 | 成功した別変更ごとに1通。失敗は0。同じ変更を2ワーカーが拾っても1配送 |
| 宛先Aは成功、Bは未登録、Cは429、投稿後に回線断 | 宛先別の状態と再試行時刻が残る。成功済みを再投稿しない |
| Designer経由で有効化、テスト用2人で実送信 | DMとリンク先レコードの一致を目視。受付結果はDMの証跡と分けて記録 |

[API調査](Slack-API.md) ／ [実環境手順](Slack-Live.md)
