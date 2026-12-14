# TODO

このリポの外の何かを待っているものだけを書きます (2026-12-14 時点で 3 つ)。このリポの中でできることは残していません。
やらないと決めたことは [CLAUDE.md](../CLAUDE.md) の「決めてあること」、実物で確かめていないことは CLAUDE.md の「確認済み・未確認・未実装」にあります。

## 1. Extras のメンションへの結線

- **待っているもの**: Extras が、届け方を差し込む口 (`IPersonalNotifier`・`RichTextFieldDesign.MentionNotifiers`・`MentionApi` の引数) を公開すること。口の仕様は M365 リポの `Docs/ExtrasNotifierRequest.md`。
  2026-12-14 に Extras のリモートの全ブランチを見たが、まだ push されていない (版も上がっていない)
- **来たらすること**: M365 (Teams の `TeamsMentionNotifier`) と同じ進め方で作る
  - 新しいパッケージ `Codeer.LowCode.Blazor.Connectors.Slack.Extras` (`.Server` と公開された Extras.Server を参照する) に `SlackMentionNotifier : IPersonalNotifier`
  - `PersonalNotification.RecipientAddress` (デザインで指定した項目の値) を Slack のメンバー ID として `SlackDirectMessage.RecipientUserId` に入れる。
    本文は送った人の表示名と元のレコードの場所から作り、リンクはホストが許した URL の元とモジュール名・レコード ID から作る (レコードの本文・ほかの項目は入れない)
  - `SlackNotificationResult` → `PersonalNotifyResult` (Sent / Failed / Unknown をそのまま。`Message` はサーバーのログ用)
  - 送るのは画面の応答の後 (CLAUDE.md の「決めてあること」)。Extras の口がその形でなければ、口の側に相談する
  - Example にメンションの画面を足し、SeleniumTest で通す

## 2. 実物の Slack での確認

- **待っているもの**: 検証用のワークスペースと、Slack アプリのボットのトークン (スコープ `chat:write`・`im:write`・`users:read.email`)。
  調べてほしい項目は [Slack-ResearchRequest.md](Slack-ResearchRequest.md) にまとめてある
- **来たらすること**: [Slack-Live.md](Slack-Live.md) の「Slack側の操作」でアプリを用意し、`Live/LiveSlackTest` (環境変数 `SlackTest__BotToken`・`SlackTest__ExpectedTeamId`・`SlackTest__UserId`) で 1 通送るところから始める。
  続けて Example を実物につなぎ ([Example.md](Example.md) の 6)、調査依頼の項目を確かめる。分かったことは CLAUDE.md の「確認済み・未確認・未実装」に移し、
  偽物 (`Harness/FakeSlack`)・モック (`Slack.Mock`) の応答が違っていたら合わせる (`users.lookupByEmail` が JSON を受けるか・無効な利用者の応答なども)

## 3. NuGet への公開

- **待っているもの**: 公開の権限を持つ人 (この作業では公開しない)。2 の確認が済んでからにする
- **来たらすること**: 版は 0.1.0 のまま。公開の前に README・`Docs/Slack.md` の「実物での確認がまだ」の注意を、確かめた結果に合わせて直す。
  公開したら Example の `ProjectReference` を `PackageReference` に置き換える
