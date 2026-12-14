# Slack のモック

Slack のワークスペースが無くても `SlackNotifier` を組み込んだアプリを動かして試すための、手元で動く Slack の Web API の代わりです (`Source/Slack.Mock`)。
自動テスト (`MockSlackTest`) も、このモックを TestServer で立てて流します。

DM の通知に使う 3 つのメソッドと、メールアドレスから引くメソッドだけを受けます。

- `POST /api/auth.test` — トークンのワークスペース
- `POST /api/conversations.open` — DM を開く
- `POST /api/chat.postMessage` — 投稿
- `POST /api/users.lookupByEmail` — メールアドレスからメンバー ID を引く

データはモックのプロセスの中 (メモリ) だけにあります。止めると最初のデータに戻ります。

> **このモックは Slack の公開資料を読んで作ったもので、実物の Slack で確かめたものではありません。** エラーの名前・応答の形・制限の数は実物と違うことがあります (下の「実物と同じとは限らない点」)。

## 起動

.NET 8 の SDK が要ります。リポジトリのフォルダで:

```
dotnet run --project Source/Slack.Mock
```

`http://localhost:5089` で待ち受けます。変えるとき:

```
dotnet run --project Source/Slack.Mock -- --urls http://localhost:5090 --data C:\work\my-mock-data.json
```

| 引数 | 内容 |
|---|---|
| `--urls` | 待ち受ける URL。既定 `http://localhost:5089` |
| `--data` | ワークスペース・トークン・利用者のファイル。既定はモックに付いている `mock-data.json` (架空のサンプル) |

起動すると、`SlackNotificationSettings` に書く値と、送れる宛先がコンソールに出ます。終了は Ctrl+C です。

```json
{
  "BotToken": "mock-bot-token-not-a-real-secret",
  "ExpectedTeamId": "T0MOCK0001",
  "ApiUrl": "http://localhost:5089/api/"
}
```

`ApiUrl` の `http` は、このマシン (`localhost`) のときだけ `SlackNotifier` が受け付けます。

## 付属のデータ (`mock-data.json`)

架空のワークスペース `T0MOCK0001` です。

| 種類 | 値 |
|---|---|
| トークン | `mock-bot-token-not-a-real-secret` (スコープ `chat:write`・`im:write`・`users:read.email`)・`mock-bot-token-chat-write-only` (`chat:write` だけ。DM を開くと `missing_scope`)・`mock-bot-token-without-email-scope` (`chat:write`・`im:write`。メールアドレスから引くと `missing_scope`) |
| 送れる利用者 | `U0MOCK001` (山田 太郎・`taro.yamada@example.com`)・`U0MOCK002` (佐藤 花子・`hanako.sato@example.com`)・`U0MOCK003` (鈴木 一郎・`ichiro.suzuki@example.com`)・`W0MOCK004` (田中 次郎・`jiro.tanaka@example.com`) |
| 送れない利用者 | `U0MOCK009` (無効にされた利用者。`user_disabled`・`retired@example.com`)・`U0MOCKBOT` (ボット。`cannot_dm_bot`) |

ファイルの形:

```json
{
  "teamId": "T0MOCK0001",
  "teamName": "Mock Workspace",
  "botUserId": "U0MOCKBOT",
  "botId": "B0MOCKBOT",
  "tokens": [ { "token": "...", "scopes": [ "chat:write", "im:write" ], "revoked": false } ],
  "users": [ { "id": "U0MOCK001", "name": "yamada", "realName": "山田 太郎", "email": "taro.yamada@example.com", "deleted": false, "isBot": false } ]
}
```

トークンは実物のボットのトークン (`xoxb-…`) と見分けが付く文字にしてください (実物そっくりの形は秘密の検出に掛かります)。

## 動き

| 要求 | 応答 |
|---|---|
| Authorization が無い・`Bearer` でない | `not_authed` |
| 知らないトークン / 取り消したトークン | `invalid_auth` / `token_revoked` |
| `auth.test` | `team_id`・`user_id` (ボット)・`bot_id` など |
| `conversations.open` | スコープ `im:write` が無ければ `missing_scope` (`needed: "im:write"`)。`users` が空なら `users_list_not_supplied`。利用者が無い / 無効 / ボットなら `user_not_found` / `user_disabled` / `cannot_dm_bot`。1 人なら DM の ID (`D0MOCK…`。同じ人にはいつも同じ ID)、複数ならその顔ぶれのグループの DM の ID (`G0MOCK…`) |
| `chat.postMessage` | スコープ `chat:write` が無ければ `missing_scope`。開いていないチャンネルは `channel_not_found`。本文が空なら `no_text`、40,000 文字を超えたら `msg_too_long`。受け付けたら `channel` と `ts` (一意で増える、小数点以下 6 桁の文字) |
| `users.lookupByEmail` | スコープ `users:read.email` が無ければ `missing_scope`。`email` が空なら `invalid_arguments`。大文字・小文字を区別せずに探し、無効にされた利用者とボットは見つからない扱いで `users_not_found`。見つかれば `user` (`id`・`team_id`・`name`・`real_name`・`deleted`・`is_bot`・`profile` の `real_name`・`email`) |
| 本文が JSON として読めない | `invalid_json` |
| 本文の Content-Type | `application/json` と `application/x-www-form-urlencoded` を読む。ほかは引数が無いものとして扱う |
| ほかのメソッド | HTTP 404 の `unknown_method` |

エラーは、ほかに断りが無ければ HTTP 200 の `{"ok":false,"error":"…"}` です。

### 確かめる道具 (実物には無い)

| 要求 | 内容 |
|---|---|
| `GET /mock/messages` | 投稿された内容 (チャンネル・宛先・本文・`mrkdwn`・`unfurl_links`・`unfurl_media`・`ts`) の JSON |
| `POST /mock/reset` | 投稿・要求の記録・仕込んだ障害を消して、最初のデータに戻す。開いた DM の ID はそのまま (実物の Slack でも同じ人の DM の ID は変わらないので、DM の ID を覚えているアプリをつないだまま戻せる) |

## テストから使う (C#)

テストは `MockSlack` を直接作って、`MapMockSlack(mock)` で TestServer に結び付けます (`Test/Harness/MockHarness.cs`)。障害を仕込む口:

| メソッド | 内容 |
|---|---|
| `RateLimitNext(retryAfterSeconds, count, method)` | 次の count 回の要求に 429 (`Retry-After`・`ratelimited`) |
| `FailNextWithStatus(status, count, method)` | 次の count 回の要求に HTTP の status (5xx など。JSON でない本文) |
| `FailNextWithError(error, count, method, needed)` | 次の count 回の要求に HTTP 200 の `ok:false` (任意の error) |
| `DisconnectNext(count, method)` | 次の count 回の要求で、何もせずに接続を切る |
| `DisconnectAfterPost(count)` | 次の count 回の投稿を、受け付けて記録したうえで、応答を返さずに接続を切る (「結果不明」の確かめ用) |
| `PerChannelRateLimit` | true にすると、同じチャンネルへの 1 秒以内の 2 件目を 429 (`Retry-After: 1`) にする。既定オフ |
| `RevokeToken(token)` | トークンを取り消す (以後 `token_revoked`) |
| `ClearFaults()` | 仕込んだ障害を全部取り消す |

確かめる口: `Messages` (投稿された内容)・`Calls` (届いた要求のメソッドの名前。障害を仕込んだものも含む)・`Now` (時刻の差し替え。`ts` とチャンネルごとの制限に使う)。

## 実物と同じとは限らない点

- エラーの名前と、どの場合にどれが返るか (例: 無効にされた利用者が `user_disabled` か `user_not_found` か、`users.lookupByEmail` で `users_not_found` か `deleted: true` か)。応答の項目は、`SlackNotifier` が読むものとその周りだけ
- `users.lookupByEmail` を JSON の本文でも受ける (実物が受けるかは未確認。`SlackNotifier` はフォームで送る)
- 429 の条件 (実物はワークスペース・アプリ・メソッドごとの段階の制限)。モックは仕込んだときと、`PerChannelRateLimit` の 1 秒 1 件だけ
- `ts` の作り方 (実物の値の意味はメッセージの時刻と順番)
- `mrkdwn`・`unfurl_*` はそのまま記録するだけで、表示の違いは真似しない
- トークンの種類 (ボット / 利用者)・ワークスペースの管理者の設定 (アプリの DM を止める) は真似しない
