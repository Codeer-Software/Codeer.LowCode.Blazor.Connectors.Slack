# Slack ｜ CLBのメンションを個人DMへ送るためのAPI調査

2026-12-08。対象はSlack Web APIと、顧客ワークスペースにインストールするSlack AppのBot。導入先ごとの社内アプリとして始める。公開配布のOAuthとインストール管理は次段階。記載の操作は公開仕様に基づき、CLBからの実送信は未実施。

## 呼ぶAPIと権限

| 順番 | API・入力 | 最小構成のBot Token Scope | 成功判定／保存する値 |
|---|---|---|---|
| 接続時 | `POST https://slack.com/api/auth.test` | この呼び出し用の追加スコープなし | `ok` と `team_id` を設定したワークスペースと照合。ここが違えば配信を止める |
| 宛先登録時（任意） | `users.lookupByEmail`、`email` | `users:read.email` | `user.id`。無効化済み利用者等の `users_not_found` は未解決。メール一致を契機にする場合も所属とCLBアカウントの対応を確定する |
| DM準備 | `conversations.open`、`users` に受信者1人のメンバーID | `im:write` | `ok` と `channel.id`。既存DMがあればそのIDが返る。複数IDを連結すると別の会話になるため入力を1人に制限 |
| DM投稿 | `chat.postMessage`、`channel` に上記DMのID、`text` 等 | `chat:write` | `ok`、`channel` と `ts` を文字列で保存。受理と既読を区別 |

HTTPSで `Authorization: Bearer <bot-token>`、JSON投稿は `Content-Type: application/json; charset=utf-8`。メソッドURLは `https://slack.com/api/{method}`。Incoming Webhookはインストール時に選んだ宛先向けで、今回の個人DMにはWeb APIを使う。配信ルートにチャンネル履歴やユーザー一覧権限は必要ない。[認証確認](https://docs.slack.dev/reference/methods/auth.test/)／[メール逆引き](https://docs.slack.dev/reference/methods/users.lookupByEmail/)／[DM開始](https://docs.slack.dev/reference/methods/conversations.open/)／[メッセージ投稿](https://docs.slack.dev/reference/methods/chat.postMessage/)

## 要求と結果の形

以下は架空の値。投稿テキストとリンクは送信元が組み立てる。業務メモに書かれたSlackの特殊記法をそのまま投稿しない。

```json
{"users":"U123EXAMPLE"}
```

```json
{
  "channel":"D123EXAMPLE",
  "text":"CLBであなた宛てのメンションがあります。",
  "mrkdwn":false,
  "unfurl_links":false,
  "unfurl_media":false
}
```

`ts` はメッセージを識別する小数点入りの文字列。浮動小数点へ変換すると照合できなくなる。開くリンクが必要なら、登録済みCLBオリジンを使ってサーバーが作る。通知の本文を固定する構成では、リンク先でCLBがログインとレコード権限を再確認する。[表示の扱い](https://docs.slack.dev/messaging/formatting-message-text/)

## 失敗の区別

| 観測 | 判定 | 次の操作 |
|---|---|---|
| HTTP 200でも `ok:false` | Slackの業務エラー | `error` を分類。`missing_scope` はスコープ追加と再インストール、`invalid_auth`／`token_revoked` は資格情報再設定 |
| `users_not_found`／DMを開けない | 宛先未解決または利用不可 | 該当受信者だけ失敗として扱い管理者に紐付けを表示 |
| HTTP 429 | 明示的な制限 | `Retry-After` 秒以後に同じワークスペース・メソッドの配送を再開 |
| 投稿要求の送信後にタイムアウト、切断、結果が判別できない5xx | 受付有無が不明 | 配送記録を「結果不明」。自動再投稿はしない。DM確認後に管理者が判断 |
| `ok:true` | Slackが受理 | 端末のプッシュ・サウンド・既読はSlackと利用者設定に依存 |

Slackの制限は原則ワークスペース・アプリ・メソッド単位。投稿にはチャンネルあたり通常約1件／秒の制限もある。ボットのOAuthトークンはインストール先ごとに保持する。[レート制限](https://docs.slack.dev/apis/web-api/rate-limits/)／[OAuth導入](https://docs.slack.dev/authentication/installing-with-oauth/)

[CLB設計](Slack-Design.md) ／ [実環境の準備と操作](Slack-Live.md)
