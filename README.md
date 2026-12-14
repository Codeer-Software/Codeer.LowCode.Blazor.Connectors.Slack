# Codeer.LowCode.Blazor.Connectors.Slack

[Elaphos](https://github.com/Codeer-Software/Codeer.LowCode.Blazor.Manual) (NuGet: `Codeer.LowCode.Blazor`) のアプリから、**Slack の利用者 1 人の DM に通知を 1 件送る**部品です。

- Slack アプリのボットのトークンで、Slack の Web API (`auth.test` → `conversations.open` → `chat.postMessage`) を呼びます
- アプリのサーバーのコードから呼びます。依存するパッケージはありません (Elaphos の本体も参照しません)
- 最初の送信で、トークンのワークスペースが設定のものと同じかを確かめます (違えば何も投稿しません)
- 本文の Slack の特殊な書き方 (`<!channel>`・`<@U…>`) はエスケープするので、文字のまま出ます
- 送った後に応答が来なかったときは「結果不明」で返し、二重に届かないよう自動では送り直しません
- メールアドレスから Slack のメンバー ID を引けます (`LookupUserIdByEmailAsync`)
- Slack の障害時には送信が分の単位で掛かることがあるので、画面の要求の中で待たずに、応答の後に送ってください

> 0.1.0 は、実物の Slack での確認がまだ済んでいません ([Docs/TODO.md](Docs/TODO.md))。Elaphos のメンションから自動で送る結線もまだありません。

## 使い方

アプリ (サーバー) に `Codeer.LowCode.Blazor.Connectors.Slack.Server` を追加し、`SlackNotifier` を 1 つ作って使い回します。

```csharp
using Codeer.LowCode.Blazor.Connectors.Slack.Server;

var notifier = new SlackNotifier(new SlackNotificationSettings
{
    BotToken = "<Bot User OAuth Token>",   //スコープ chat:write と im:write
    ExpectedTeamId = "T0123ABCD",          //送り先のワークスペースの ID
});

var result = await notifier.SendAsync(new SlackDirectMessage
{
    RecipientUserId = "U0123ABCD",         //宛先の Slack のメンバー ID
    Text = "点検記録 #12 であなたがメンションされました",
    LinkUrl = "https://app.example.com/Inspection/12",
});
//result.Status は Sent / Failed / Unknown。失敗しても例外は投げない
```

Slack アプリの用意・設定の項目・結果の見方・制限は [Docs/Slack.md](Docs/Slack.md) にあります。
Slack のワークスペースが無くても試せるモックが [Docs/SlackMock.md](Docs/SlackMock.md) にあります。
アプリへの組み込みの見本 (タスクの担当者になった人の DM に、保存の後で知らせる) が [Docs/Example.md](Docs/Example.md) にあります。

## ライセンス

MIT License
