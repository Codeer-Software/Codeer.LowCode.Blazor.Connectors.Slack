# Slack の通知

アプリのサーバーから、Slack の利用者 1 人の DM (Slack アプリのボットとの 1 対 1 の会話) に、メッセージを 1 件送ります (`SlackNotifier`)。

- チャンネルへの投稿ではありません (宛先の本人だけに見える DM です)
- Slack の Web API (`auth.test`・`conversations.open`・`chat.postMessage`) を、Slack アプリのボットのトークンで呼びます
- アプリのサーバーのコードから呼ぶ部品です。Elaphos のメンション (Extras) から自動で送る結線は、まだありません。
  保存の後に送るホストの組み込みの見本は、サンプルのアプリ ([Example.md](Example.md)) にあります

> 0.1.0 は、実物の Slack での確認がまだ済んでいません。この文書は実装の動きと Slack の公開資料の内容を書いたもので、実物で確かめた結果ではありません ([TODO.md](TODO.md))。

## 使い方の流れ

1. Slack アプリを作って、ワークスペースに入れる
2. 宛先の人の Slack のメンバー ID を、アプリの利用者のマスタに持たせる
3. アプリのサーバーから `SlackNotifier` で送る

## 1. Slack アプリ

[Slack のアプリの管理画面](https://api.slack.com/apps) で、通知を送るワークスペースに Slack アプリを作ります (Create New App → From scratch)。

| 設定 | 内容 |
|---|---|
| OAuth & Permissions → Bot Token Scopes | `chat:write` (投稿) と `im:write` (DM を開く)。メールアドレスからメンバー ID を引くなら `users:read.email` も |
| Install to Workspace | ワークスペースに入れて、表示される **Bot User OAuth Token** を控えます。スコープを足したら入れ直します。管理者の承認が要るワークスペースでは、承認の後に進みます |

- トークンはシークレットです。アプリのサーバーの設定 (環境変数・シークレット ストア) に置き、デザインのファイル・リポジトリ・チャットに貼らないでください
- ワークスペースの ID (`T` で始まる) は、ブラウザで Slack を開いたときの URL `app.slack.com/client/T…/…` の `T…` で分かります
- 検証用のワークスペースでの手順と、PowerShell で 1 通だけ送って確かめる方法は [Slack-Live.md](Slack-Live.md) にあります

## 2. 宛先のメンバー ID

宛先は Slack の**メンバー ID** (`U` か `W` で始まる英大文字と数字) で指定します。表示名・メールアドレスでは送れません。

- メンバー ID は、Slack で本人のプロフィールを開き、その他のメニューの「メンバー ID をコピー」で分かります
- アプリの利用者のマスタにメンバー ID の項目を作り、宛先の人の ID を入れておきます
- メンバー ID が分からない人は、メールアドレスから引けます (下の「メールアドレスから引く」)
- 1 回の送信の宛先は 1 人です。複数の人に送るときは、1 人ずつ送ります

## 3. 送る

`SlackNotifier` はワークスペースの確認の結果と DM の ID を覚えるので、アプリの中で 1 つを作って使い回します (シングルトン)。複数の要求から同時に呼んで構いません。

```csharp
using Codeer.LowCode.Blazor.Connectors.Slack.Server;

var notifier = new SlackNotifier(new SlackNotificationSettings
{
    BotToken = "<Bot User OAuth Token>",
    ExpectedTeamId = "T0123ABCD",
});

var result = await notifier.SendAsync(new SlackDirectMessage
{
    RecipientUserId = "U0123ABCD",
    Text = "点検記録 #12 であなたがメンションされました",
    LinkUrl = "https://app.example.com/Inspection/12",
});
if (result.Status != SlackNotificationStatus.Sent) logger.LogWarning("{Message}", result.Message);
```

### 設定 (`SlackNotificationSettings`)

| 項目 | 必須 | 内容 |
|---|---|---|
| `BotToken` | ○ | Slack アプリの Bot User OAuth Token |
| `ExpectedTeamId` | ○ | 送り先のワークスペースの ID (`T` で始まる)。最初の送信でトークンのワークスペースと突き合わせ、違えば何も投稿しません (別のワークスペースのトークンを書き間違えたときに、別の人へ送らないため)。Enterprise Grid の組織全体に入れたアプリは、組織の ID (`E` で始まる) も書けます |
| `ApiUrl` | | Slack の Web API の URL。既定 `https://slack.com/api/`。変えるのはモックを相手にするときだけです ([SlackMock.md](SlackMock.md)) |
| `TimeoutSeconds` | | 1 回の要求のタイムアウト (秒)。既定 100 |

設定が誤っていると、`new SlackNotifier(...)` が `SlackException` を投げます (文言にトークンは入りません)。

### 送るもの (`SlackDirectMessage`)

| 項目 | 必須 | 内容 |
|---|---|---|
| `RecipientUserId` | ○ | 宛先のメンバー ID (1 人) |
| `Text` | ○ | 本文 (プレーンテキスト・4,000 文字まで) |
| `LinkUrl` | | 本文の後に改行して足すリンク。`https` の絶対 URL (`http` はアプリと同じマシン (`localhost`) のときだけ) |

- 本文の `&` `<` `>` は送る前にエスケープします。Slack の特殊な書き方 (`<!channel>`・`<@U…>`・`<URL|表示>`・太字などの書式) は効かず、文字のまま出ます。利用者が書いた文章をそのまま入れても、一斉通知やメンションにはなりません
- リンクのプレビュー (展開) は出しません
- 本文は利用者の端末の通知にも出ます。業務のデータ (件名・本文・顧客名) を入れるかは、アプリで決めてください
- リンクの先の画面では、いつもどおりログインと権限を確かめます (通知を受け取ったことを権限の代わりにしない)。リンクは、アプリが自分の URL とレコードのキーから作ります

### 結果 (`SlackNotificationResult`)

`SendAsync` は失敗しても例外を投げません (通知の失敗で元の処理を止めないため)。取り消し (`cancellationToken`) のときだけ `OperationCanceledException` になります。

| `Status` | 内容 |
|---|---|
| `Sent` | Slack が投稿を受け付けた。`Channel` (DM の ID) と `Ts` (メッセージの ID) が入ります。利用者が読んだこと・端末に通知が出たことまでは分かりません |
| `Failed` | 送れなかった (投稿されていません)。`ErrorKind`・`ErrorCode`・`Message` に理由 |
| `Unknown` | 投稿を送ったが応答を受け取れなかった。届いたかどうかは分かりません。**自動では送り直しません** (届いていたら二重になるため)。送り直すかは、DM を見て決めます |

| `ErrorKind` | よくある理由 | 直し方 |
|---|---|---|
| `Authentication` | トークンが違う・取り消された (`invalid_auth`・`token_revoked` など) | トークンを設定し直す |
| `Forbidden` | スコープが足りない (`missing_scope`。`Message` に要るスコープが出ます) | Slack アプリにスコープを足して、ワークスペースに入れ直す |
| `WorkspaceMismatch` | トークンのワークスペースが `ExpectedTeamId` と違う | トークンか `ExpectedTeamId` を直す |
| `RecipientNotFound` | 宛先がいない・無効にされた・ボット・DM が無い (`user_not_found`・`user_disabled`・`cannot_dm_bot`・`channel_not_found` など) | メンバー ID を確かめる |
| `InvalidRequest` | 入力の誤り (宛先の形・空の本文・長すぎる本文・使えないリンク) と、Slack が受け付けなかった要求 | 入力を直す |
| `ServiceUnavailable` | Slack が混んでいる (429)・Slack の障害・つながらない。投稿はされていません | 後で送り直す。`RetryAfter` があれば、その時間より後に |
| `WriteResultUnknown` | (`Status` が `Unknown` のとき) | 上の `Unknown` |

- `ErrorCode` は Slack の応答の `error` の文字そのままです (Slack のエラーでない失敗では null)
- `Message` はログ用の英語の文です。トークンは入りません。利用者の画面にそのまま出さないでください
- `Ts` は小数点を含む文字です。数値に直さずに文字のまま保存してください (直すと桁が落ちて、メッセージを指せなくなります)

### 送り直し

- Slack が「多すぎる」と断ったとき (HTTP 429) は、Slack が言った時間だけ待って、最大 4 回まで送ります。60 秒より長く待てと言われたら、待たずに `Failed` (`ServiceUnavailable`) と `RetryAfter` を返します
- DM を開く手前の呼び出し (ワークスペースの確認・DM を開く) は、通信の失敗と Slack の一時的な障害 (502 / 503 / 504) でも 3 回までやり直します
- 投稿そのものは、429 のほかは送り直しません (上の `Unknown`)

### 送るのは画面の応答の後に

**`SendAsync` は Slack の障害時に分の単位で掛かることがあるので、ホストは画面の要求の中で待たずに応答の後で送ってください。**
Slack が応答しないと、1 回の要求のタイムアウト (`TimeoutSeconds`。既定 100 秒) とやり直しが重なります。最初の送信のワークスペースの確認は同時の呼び出しを 1 本にまとめるので、並んだ送信は順に待ちます。
保存の要求の中で `await` すると、その間画面が応答しません。保存は保存として先に応答し、送るものは裏の処理 (1 本の列など) に渡して送ります。
サンプルのアプリは、保存の中では送る相手を拾うだけにして、応答の後に裏の処理が送ります ([Example.md](Example.md))。

## 4. メールアドレスから引く

`LookupUserIdByEmailAsync` で、メールアドレスから Slack のメンバー ID を引けます (Slack の `users.lookupByEmail`)。Slack アプリにスコープ `users:read.email` が要ります。

```csharp
var lookup = await notifier.LookupUserIdByEmailAsync("hanako.sato@example.com");
if (lookup.Status == SlackUserLookupStatus.Found)
{
    await notifier.SendAsync(new SlackDirectMessage { RecipientUserId = lookup.UserId!, Text = "…" });
}
```

| `Status` | 内容 |
|---|---|
| `Found` | 見つかった。`UserId` にメンバー ID |
| `NotFound` | そのメールアドレスの人はいない (無効にされた人・ボットも、送れないのでここに入ります)。失敗ではありません |
| `Failed` | 引けなかった。`ErrorKind`・`ErrorCode`・`Message` に理由 (スコープが無ければ `Forbidden` の `missing_scope`)。分類は送信と同じです |

- 送信と同じく例外を投げません。最初にワークスペースを確かめます (送信と共有。違えば `WorkspaceMismatch` で引きません)
- メールアドレスは結果の `Message` にもログにも出しません
- 引いた結果は覚えません。利用者のマスタに書き戻すか・毎回引くかは、アプリで決めてください (サンプルのアプリは書き戻さず、送るたびに引きます)

## 制限

- 宛先は 1 人ずつ。チャンネル・グループの DM・「全員」には送れません
- 本文はプレーンテキストだけ (書式・ボタン・画像は送れません)
- 送信待ちの記録・重複の排除・後での再送はしません。必要なら、アプリの側で結果 (`Status`・`Channel`・`Ts`) を保存して決めてください
- Slack は同じ DM への投稿を約 1 件 / 秒までに絞ります (公開資料の目安)。同じ人に続けて多く送ると 429 になり、待ち時間が増えます
