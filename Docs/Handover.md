# 引き継ぎ

Codeer.LowCode.Blazor.Connectors.Slack の作業を引き継ぐ人が、最初に読む文書です (2026-12-14 時点)。

## これは何か

Elaphos (旧称 Codeer.LowCode.Blazor・略称 CLB) の Connectors シリーズの 1 つで、**Slack の利用者 1 人の DM に、通知を 1 件送る部品** (`SlackNotifier`) です。
アプリのサーバーのコードから呼びます。Slack の Web API を、Slack アプリのボットのトークンで呼びます。メールアドレスから Slack のメンバー ID を引く口もあります。使い方は [Slack.md](Slack.md) にあります。

ほかの Connectors (kintone・Salesforce など) と違い、Slack はデータソースではありません。モジュールを結び付ける機能・デザイナのパッケージはありません。
ホストへの組み込みの見本として、サンプルのアプリ (`Source/Example`。タスクの担当者になった人の DM に知らせる) があります ([Example.md](Example.md))。
作りは M365 版の Teams の通知 (`TeamsNotifier`) にそろえてあります。

## いまの状態

**コード・モック・サンプルのアプリ・自動テストは一通りできています。実物の Slack では、まだ 1 件も確かめていません。公開もしていません (版は 0.1.0)。**

| 項目 | 状態 |
|---|---|
| `.Server` (`SlackNotifier`。送る・メールアドレスから引く) | 実装済み |
| `Slack.Mock` (手元で動く Slack の代わり) | 実装済み ([SlackMock.md](SlackMock.md)) |
| Example (組み込みのサンプル) | 実装済み ([Example.md](Example.md))。モックを相手に動く |
| 自動テスト (`.Test`) | 250 件が成功 (偽物の Slack・モック・このマシンだけの HTTP のサーバーが相手)。実物に送るテスト 1 件は、接続情報の環境変数が無いので飛ばされます |
| SeleniumTest | 14 件が成功 (モックと Example を立てて、ヘッドレスの Chrome で通す。2 分ほど) |
| 実物の Slack での確認 | **していない** (実測 0 件。検証用のワークスペース待ち) |
| Extras のメンションからの結線 | していない (Extras の口の公開待ち) |
| NuGet への公開 | していない (公開の権限を持つ人待ち) |

偽物とモックは、Slack の公開資料を読んで作ったものです。テストが確かめているのは「送る要求の形」と「失敗の扱い」で、実物の Slack が同じように答えるかは分かりません。

## 準備

- .NET 8 SDK (Visual Studio は無くても構いません。WPF のプロジェクトはありません)。Example と SeleniumTest は .NET 10 SDK と Chrome
- ほかのリポジトリは要りません (`.Server` に依存のパッケージはありません)。作りを確かめたいときだけ、M365 版 (Teams の通知) と Salesforce 版 (モック・Example) を隣に clone します

### ビルドとテスト

```bash
cd Source
dotnet test Codeer.LowCode.Blazor.Connectors.Slack.Test -m:1
dotnet build-server shutdown
```

10 秒ほどで終わり、Slack の環境は要りません。Visual Studio なら `Source/Codeer.LowCode.Blazor.Connectors.Slack.slnx` を開きます。
SeleniumTest (2 分ほど) の流し方は [Example.md](Example.md) の「自動テスト」にあります。

### モックで動かす

```bash
dotnet run --project Source/Slack.Mock
```

起動すると、`SlackNotificationSettings` に書く値 (モックの URL・トークン・ワークスペースの ID) と、送れる宛先がコンソールに出ます。投稿された内容は `http://localhost:5089/mock/messages` で見られます。終わったら Ctrl+C で止めます ([SlackMock.md](SlackMock.md))。

### 実物の Slack に送る

検証用のワークスペースと Slack アプリの用意は [Slack-Live.md](Slack-Live.md) の「Slack側の操作」と [Slack.md](Slack.md) の 1 にあります。用意ができたら、環境変数を置いてテストを流すと、宛先の DM に 1 通届きます。

```powershell
$env:SlackTest__BotToken = "<ボットのトークン>"
$env:SlackTest__ExpectedTeamId = "<ワークスペースの ID>"
$env:SlackTest__UserId = "<受け取る人のメンバー ID>"
cd Source
dotnet test Codeer.LowCode.Blazor.Connectors.Slack.Test --filter "FullyQualifiedName~Live"
```

トークンはチャット・文書・リポジトリに貼らないでください。

## 読む順

1. この文書
2. [README.md](../README.md) と [Slack.md](Slack.md) — 利用者から見た使い方と制限
3. [CLAUDE.md](../CLAUDE.md) — 設計の全部 (やり直しと失敗の分類の表・決めてあること・Example の結線・確認済みと未確認の一覧)。Claude Code 用ですが、人が読む設計書でもあります
4. [TODO.md](TODO.md) — 外を待っている作業
5. [Example.md](Example.md) — サンプルのアプリの動かし方とテンプレートとの違い
6. [SlackMock.md](SlackMock.md) — モックの動かし方と、実物と同じとは限らない点

`Slack-API.md`・`Slack-Design.md`・`Slack-Live.md` は、作り始める前の外部の調査資料です。API の事実は使いましたが、設計は提案であって決定ではありません (食い違う所は CLAUDE.md が正)。

## 知っておくこと

### この部品は「1 件を送る」だけ

送信待ちの表・重複の排除・再送・テナントごとの設定・Elaphos の利用者と Slack のメンバー ID の対応は持ちません。それは呼ぶ側 (ホストか Extras) の仕事です。
`Slack-Design.md` にある配送の表やワーカーの案は採っていません。

### 「結果不明」は自動で送り直さない

投稿 (`chat.postMessage`) を送った後に応答が来なかったときは、`Unknown` を返して送り直しません。Slack が受け付けていたら二重に届くためです。
送り直すのは、Slack が「多すぎる」と断ったとき (HTTP 429) だけです。DM を開く手前の呼び出し (`auth.test`・`conversations.open`) は何度呼んでも同じなので、通信の失敗でもやり直します。

### 最初の送信でワークスペースを確かめる

別のワークスペースのトークンを書き間違えたときに、別の人へ送らないためです。違えば何も投稿しません。

### 送るのは画面の応答の後

Slack の障害時には、1 回の送信が分の単位で掛かることがあります。ホストは保存の要求の中で送らず、応答の後に裏で送ります (Example はその形です)。

### メンションからはまだつながっていない

Elaphos のメンション (Extras の機能) が起きたら自動で Slack に送る結線はありません。Extras の側に、届け方を差し込む口 (`IPersonalNotifier`) が要ります。
その口はまだ公開されていません (2026-12-14 に Extras のリモートの全ブランチを見て、push されていないことを確かめました)。口の仕様は M365 リポの `Docs/ExtrasNotifierRequest.md` です。M365 版の Teams も同じ所で止まっています。

## 次にやること

残りは 3 つで、どれもこのリポの外を待っています ([TODO.md](TODO.md) に「何を待っているか・来たら何をするか」があります)。

1. **Extras のメンションへの結線** — Extras の口が公開されたら、`Codeer.LowCode.Blazor.Connectors.Slack.Extras` を作る
2. **実物の Slack での確認** — 検証用のワークスペースとボットのトークンが用意できたら、1 通送って [Slack-ResearchRequest.md](Slack-ResearchRequest.md) の項目を確かめる。違っていたら直す
3. **NuGet への公開** — 公開の権限を持つ人が行う

## 守ること

- **公開リポジトリです。** トークン・ワークスペース ID・メンバー ID・利用者名の実物を、コード・テスト・文書・コミットに入れません (例は作り物)。
  トークンの例を `xoxb-` で始まる実物そっくりの形にしません (秘密の検出に掛かります)
- 実物で確かめていないことを「確認済み」と書かない
- 文書は日本語。会社名の表記は Codeer

## Claude Code で作業するとき

このリポジトリのフォルダで Claude Code を開けば、[CLAUDE.md](../CLAUDE.md) が自動で読み込まれ、設計・ビルドの手順・守ることが伝わります。準備は要りません。

- 最初の依頼は「`Docs/Handover.md` と `Docs/TODO.md` を読んで、現在地を教えて」で通じます
- 設計を変えた・実物で何かが分かったときは、CLAUDE.md も一緒に直させてください (次に開いたときの前提になります)
- 個人の設定 (`.claude/settings.local.json`・`CLAUDE.local.md`) は Git に入りません
