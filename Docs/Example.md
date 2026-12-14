# サンプルアプリ (Source/Example) を手元で動かす

`Source/Example` は、`SlackNotifier` をホストに組み込んだ Web アプリ (Starter の Cookie 認証のテンプレート) と、そのデザインのプロジェクトです。
題材は「**タスクの担当者になったら、その人の Slack の DM に知らせる**」です。

| フォルダ | 内容 |
|---|---|
| `LowCodeApp.Server` / `LowCodeApp.Client` / `LowCodeApp.Client.Shared` | Web アプリ。Slack の結線は `LowCodeApp.Server/SlackNotifications/` にまとめてあり、テンプレートから変えた所は下の「テンプレートとの違い」だけです |
| `Design` | デザインのプロジェクト (`app.clprj`)。モジュール `TaskItem` (タスク: 件名 (必須)・担当者・内容)・`AppUser` (ログインするユーザー。`SlackメンバーID` の項目を足したもの)・`Home` |
| `Data/main.sql` | 表 (`app_users`・`tasks`・`temporary_files`) と、最初のユーザー (下の表) |

デザイナのプロジェクト (WPF) はありません。デザインは標準のデザイナ (Elaphos のデザイナ) で開けます。
.NET 10 の SDK が要ります (モックは .NET 8)。Elaphos のライセンスを登録したマシンで動かします。以下のパスは例です。変えるときは、それぞれの設定を同じ値にそろえます。

| ユーザー (パスワードは同じ) | 名前 | SlackメンバーID | メールアドレス |
|---|---|---|---|
| admin | 管理者 | なし | なし |
| yamada | 山田 太郎 | `U0MOCK001` | `taro.yamada@example.com` |
| sato | 佐藤 花子 | `U0MOCK002` | `hanako.sato@example.com` |
| suzuki | 鈴木 一郎 | `U0MOCK003` | `ichiro.suzuki@example.com` |
| tanaka | 田中 次郎 | なし | `jiro.tanaka@example.com` (モックの `W0MOCK004` と同じ) |
| kato | 加藤 三郎 | なし | `saburo.kato@example.com` (モックにいない) |

メンバー ID とメールアドレスはモック (`Slack.Mock` の `mock-data.json`) の架空の値です。

## 送るときと送らないとき

- 送る: タスクを担当者つきで作ったとき・担当者を変えて保存したとき。送り先は担当者の `SlackメンバーID`
- 送らない: 保存に失敗したとき・自分を担当者にしたとき・担当者の `SlackメンバーID` が空のとき (下の「メールアドレスで引く」を有効にしたときを除く)・担当者を変えない更新
- DM の本文は決まった文と、保存した人の表示名だけです (`タスクの担当になりました。(山田 太郎 さんから)`)。**件名・内容などレコードの値は載せません** (Slack の通知は端末のロック画面にも出るため)。
  本文の後に、そのタスクの詳細の URL (`AppOrigin` + `/Main/TaskItem/<Id>`) を付けます。開いた先ではいつもどおりログインと権限を確かめます
- **送るのは画面への応答の後です。** Slack の障害時には送信が分の単位で掛かることがあるので、保存の要求の中では待ちません。Slack に送れなくても保存は失敗せず、画面にも何も出ません。結果はサーバーのログにだけ出ます

## 1. モックを起動する

```
dotnet run --project Source/Slack.Mock
```

`http://localhost:5089` で待ち受けます。届いた DM は `http://localhost:5089/mock/messages` で見られます。止めるとデータは最初に戻ります ([SlackMock.md](SlackMock.md))。確かめ終わったら Ctrl+C で止めてください。

## 2. ログインするユーザーの DB を作る

`C:\Codeer.LowCode.Blazor.Local\Data` のフォルダを作り、`Source/Example/Data/main.sql` を `C:\Codeer.LowCode.Blazor.Local\Data\slack_example.db` (SQLite) に流します。
デザイナの SQL の実行 (デザインのデータソース `Main` は CLI からの SQL の実行を許してあります) か、SQLite のツール (`sqlite3 slack_example.db < main.sql` など) で流します。

## 3. デザインを送る

標準のデザイナで `Source/Example/Design/app.clprj` を開き、データソース `Main` の接続文字列を `Data Source=C:/Codeer.LowCode.Blazor.Local/Data/slack_example.db;` にして、
デプロイ先 (ファイルシステム) を `C:\Codeer.LowCode.Blazor.Local\Designs\Slack` にしてデプロイします。`App.zip` ができます。
手元の設定は `Design/designer.settings.Development.json` に入ります (リポジトリには入れません)。

## 4. アプリを起動する

ボットのトークンは `appsettings` に書かず、環境変数で渡します (PowerShell の例。モックのトークンは架空のものです)。

```
$env:Slack__BotToken = "mock-bot-token-not-a-real-secret"
dotnet run --project Source/Example/LowCodeApp.Server --launch-profile http
```

`appsettings.Development.json` の `Slack` は、モック (`http://localhost:5089/api/`・ワークスペース `T0MOCK0001`) と、このアプリの URL (`http://localhost:5085`) を指しています。

`http://localhost:5085` を開き、yamada / yamada でログインします。メニューの「タスク」→「新規作成」で、担当者に「佐藤 花子」を選んで保存すると、モックの `U0MOCK002` の DM に 1 通届きます。
サーバーのログに次の行が出ます (タスクの Id と結果だけ。宛先・本文・メールアドレスは出しません)。

```
Slack notification: task 1 Sent (sent)
Slack notification: task 2 Skipped (no Slack member ID)
Slack notification: task 3 Failed (Authentication token_revoked)
```

| 結果 | 内容 |
|---|---|
| `Sent` | Slack が投稿を受け付けた |
| `Skipped` | 送らなかった。理由は `self` (自分が担当)・`no Slack member ID`・`no Slack user with the email` (メールアドレスで引いたが、いなかった)・`assignee not found`・`not saved or changed` (保存が確定しなかった・その後に担当者が変わった) |
| `Failed` | 送れなかった (`SlackErrorKind` と Slack の `error`)。メールアドレスで引くのに失敗したときは `lookup by email: …` |
| `Unknown` | 投稿を送ったが応答を受け取れなかった。届いたかどうかは分からない (送り直さない) |

設定が足りないとき (トークン・`ExpectedTeamId`・`AppOrigin` のどれかが空・`AppOrigin` が https でない (http はこのマシンだけ)) は、起動時に `Slack notification is off: …` を出し、通知なしで動きます。

## 5. メールアドレスで引く (任意)

`appsettings` の `Slack:LookupByEmail` を `true` にすると、担当者の `SlackメンバーID` が空のときに、`AppUser` のメールアドレスで Slack のメンバー ID を引いて (`SlackNotifier.LookupUserIdByEmailAsync`) 送ります。
引いた ID は DB に書き戻しません (送るたびに引きます)。Slack アプリにスコープ `users:read.email` が要ります。

```
$env:Slack__LookupByEmail = "true"
```

モックでは、田中 次郎 (メールアドレスが `W0MOCK004` と同じ) を担当にすると届き、加藤 三郎 (モックにいない) では `Skipped (no Slack user with the email)` になって保存はできます。

## 6. 実物の Slack に送る

Slack アプリの用意は [Slack.md](Slack.md) の 1 にあります (スコープ `chat:write`・`im:write`。メールアドレスで引くなら `users:read.email` も)。
**実物の Slack では、まだ確かめていません** ([TODO.md](TODO.md))。

```
$env:Slack__BotToken = "<Bot User OAuth Token>"
$env:Slack__ApiUrl = "https://slack.com/api/"
$env:Slack__ExpectedTeamId = "<ワークスペースの ID>"
$env:Slack__AppOrigin = "https://<アプリを公開している URL>"
```

- `AppOrigin` は DM のリンクの元です。受け取った人が開ける URL (https) にします。`http://localhost` は送った人のマシンでしか開けません
- 各ユーザーの `SlackメンバーID` を、「ユーザー」の画面で実物のメンバー ID に直します
- トークンはチャット・文書・リポジトリに貼らないでください

## テンプレートとの違い

Starter (`Codeer.LowCode.Blazor.Starter`) の `export-app` で書き出した Cookie 認証のホストから、変えたのは次の所だけです (一覧は [CLAUDE.md](../CLAUDE.md) の「Example」にもあります)。

| ファイル | 変えた所 |
|---|---|
| `LowCodeApp.Server/LowCodeApp.Server.csproj` | `.Server` のプロジェクトの参照 (パッケージを公開したら `PackageReference` に置き換える) |
| `LowCodeApp.Server/SlackNotifications/` (新規) | 設定 (`SlackSettings`)・保存の後の拾い出し (`TaskAssignmentInterceptor`)・送る列とシングルトンの `SlackNotifier` (`TaskAssignmentNotifications`)・応答の後に送る裏の処理 (`TaskAssignmentNotificationService`) |
| `LowCodeApp.Server/Infrastructure/SystemConfig.cs` | `Slack` の設定の項目 |
| `LowCodeApp.Server/Infrastructure/CustomizedModuleDataIO.cs` | `TaskAssignmentInterceptor` を `AddInterceptor` で登録 |
| `LowCodeApp.Server/Infrastructure/DataService.cs` | `DisposeAsync` (応答の後) で、拾ったものを送る列へ渡す (`TaskAssignments.Flush()`) |
| `LowCodeApp.Server/Program.cs` | 裏の処理の登録 (`AddHostedService`) と、`SlackNotifier` の作成 (`TaskAssignmentNotifications.Initialize`) |
| `LowCodeApp.Server/appsettings.json` | データソースを `Main` (SQLite) だけにした・`Slack` の設定 (トークンは無し) |
| `LowCodeApp.Server/appsettings.Development.json` | DB とデザインの置き場・モックを指す `Slack` の設定 |

## 自動テスト (SeleniumTest)

`Source/Codeer.LowCode.Blazor.Connectors.Slack.SeleniumTest` が、モックと Example のアプリを自分で立てて、ヘッドレスの Chrome で操作します (上の 1〜4 の準備は要りません)。

```
cd Source
MSBUILDDISABLENODEREUSE=1 dotnet build Codeer.LowCode.Blazor.Connectors.Slack.SeleniumTest -m:1
dotnet test Codeer.LowCode.Blazor.Connectors.Slack.SeleniumTest --no-build
dotnet build-server shutdown
```

14 件・2 分ほどです。Chrome が要ります (chromedriver は Selenium Manager が自動で取ってきます)。モックとアプリは空いているポートで立ち、DB とデザインは一時フォルダに毎回作り直すので、手元の DB・デザインの置き場には触りません。
