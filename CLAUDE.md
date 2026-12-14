# Codeer.LowCode.Blazor.Connectors.Slack - Project Guide

## プロジェクト概要

製品名は Elaphos (旧称 Codeer.LowCode.Blazor。文中の CLB はその略)。パッケージ ID・名前空間・リポジトリ名は `Codeer.LowCode.Blazor` のまま。

Elaphos の Connectors シリーズの 1 つ。**Slack の利用者 1 人の DM (ボットとの 1 対 1 の会話) に、通知を 1 件送る部品** (`SlackNotifier`) を持つ。
ホスト (アプリのサーバー) のコードから呼ぶ。Slack の Web API (`auth.test` → `conversations.open` → `chat.postMessage`) を、Slack アプリのボットのトークンで呼ぶ。
メールアドレスから Slack のメンバー ID を引く口 (`LookupUserIdByEmailAsync`・`users.lookupByEmail`) もある。
NuGet パッケージ `Codeer.LowCode.Blazor.Connectors.Slack.Server` (MIT) として配布する (未公開。版は 0.1.0)。

- **Slack はデータソースではない。** 本体の `IDataSourceConnector` は実装しない。Designer のパッケージ・SpecDocs は無い (デザインに現れないため)。
  ホストへの組み込みの見本 (`Source/Example`。保存の後に担当者へ DM を送る) と、それを通しで確かめる SeleniumTest はある (下の「Example」・`Docs/Example.md`)
- **ターゲット**: .NET 8.0 / C# (Nullable 有効, ImplicitUsings 有効)
- **依存**: 無い (本体 `Codeer.LowCode.Blazor` も参照しない。`System.Net.Http` と `System.Text.Json` だけ)
- **作りの手本**: `Codeer.LowCode.Blazor.Connectors.M365` の Teams の通知 (`TeamsNotifier`・`GraphClient` の送信とやり直しと「結果不明」の分類)。
  モックとハーネスは `Codeer.LowCode.Blazor.Connectors.Salesforce` の `Salesforce.Mock`・`Test/Harness/MockHarness.cs`、Example と SeleniumTest の形も Salesforce 版
  (どちらも https://github.com/Codeer-Software/ 。手元に無ければこのリポの隣に clone して読む。手本のリポは読むだけで変えない)
- **現在地と次にやること**: `Docs/Handover.md` (人が読む引き継ぎ) と `Docs/TODO.md`。このファイルの末尾の「確認済み・未確認・未実装」も
- **実物の Slack では 1 件も確かめていない (実測 0 件。2026-12-14 時点)。** 動きは Slack の公開資料の読みと、偽物・モックを相手にしたテストで作ってある
- **調査資料**: `Docs/Slack-API.md` (API 調査) / `Docs/Slack-Design.md` (仕様案) / `Docs/Slack-Live.md` (検証用のワークスペースの準備と、PowerShell で 1 通送る手順)。
  外部の調査者の提案で、このリポの決定ではない (API の事実は使い、設計 (配送のキュー・永続化・ホストの設定の形など) は採っていない。**食い違う所はこのファイルが優先**)。中身は変えない

## リポジトリ構成

```
Source/
├── Codeer.LowCode.Blazor.Connectors.Slack.slnx
├── Codeer.LowCode.Blazor.Connectors.Slack.Server/   # 配る部品 (net8.0・依存なし)。名前空間 Codeer.LowCode.Blazor.Connectors.Slack.Server
│   ├── SlackNotifier.cs                 # 公開の入口。入力の検証・ワークスペースの確認 (1 回)・DM のチャンネルの ID のキャッシュ・本文のエスケープ・結果への変換
│   ├── SlackApiClient.cs                # Web API への送信 (internal): POST・やり直し・エラーの分類 (ok:false の error・HTTP の状態・通信の失敗)
│   ├── SlackNotificationSettings.cs     # 設定 (BotToken・ExpectedTeamId・ApiUrl・TimeoutSeconds) と検証
│   ├── SlackDirectMessage.cs            # 送るもの (RecipientUserId・Text・LinkUrl)
│   ├── SlackNotificationResult.cs / SlackNotificationStatus.cs   # 結果 (Sent / Failed / Unknown)
│   ├── SlackUserLookupResult.cs / SlackUserLookupStatus.cs       # メールアドレスから引いた結果 (Found / NotFound / Failed)
│   └── SlackErrorKind.cs / SlackException.cs                     # 失敗の種類と例外 (例外が外に出るのは設定の誤りだけ)
├── Codeer.LowCode.Blazor.Connectors.Slack.Test/     # NUnit
│   ├── Harness/FakeSlack.cs             # HttpMessageHandler の偽物 (要求の記録と台本の応答)
│   ├── Harness/MockHarness.cs           # モックを TestServer で立てて本物の SlackNotifier をつなぐ
│   ├── SlackNotifierTest.cs / SettingsTest.cs / LookupByEmailTest.cs   # 偽物を相手にしたテスト
│   ├── DefaultHandlerTest.cs            # 既定の送信 (SocketsHttpHandler) を、このマシンだけの生の HTTP のサーバーに当てる (リダイレクトに従わない・タイムアウト・接続の拒否)
│   ├── MockSlackTest.cs                 # モックを相手にした通しのテスト
│   └── Live/LiveSlackTest.cs            # 実物の Slack に 1 通送る (環境変数が無ければ飛ばす)
├── Slack.Mock/                                      # ASP.NET Core のモック (パッケージにしない)。Docs/SlackMock.md
├── Example/                                         # ホストへの組み込みの見本 (net10。Starter の Cookie 認証のホストから。Docs/Example.md)
│   ├── LowCodeApp.Server/SlackNotifications/        # Slack の結線 (ここと下の「テンプレートとの違い」の所だけがテンプレートと違う)
│   ├── LowCodeApp.Server / LowCodeApp.Client / LowCodeApp.Client.Shared
│   ├── Design/                                      # デザイン (TaskItem・AppUser・Home)。標準のデザイナで開く (デザイナのプロジェクトは無い)
│   └── Data/main.sql                                # 表と最初のユーザー
└── Codeer.LowCode.Blazor.Connectors.Slack.SeleniumTest/   # モックと Example のアプリを立ててヘッドレスの Chrome で通す (net10)
```

csproj は `GeneratePackageOnBuild` なので、ビルドすると `.Server` の bin に nupkg ができる (README・LICENSE・IconNuget.png を同梱。アイコンはほかの Connectors と同じもの)。

## ビルド・テスト

```bash
cd Source
MSBUILDDISABLENODEREUSE=1 dotnet build Codeer.LowCode.Blazor.Connectors.Slack.Test -m:1
dotnet test Codeer.LowCode.Blazor.Connectors.Slack.Test --no-build
dotnet build-server shutdown
```

- 全部 dotnet CLI でビルドできる (WPF は無い)。`MSBUILDDISABLENODEREUSE=1` と `-m:1` を付け、終わったら `dotnet build-server shutdown` (残ったプロセスが dll をつかんで次のビルドが失敗する)
- ソース (`.cs`・`.csproj`・`.json`・`.md`) の改行は CRLF。C# のインデントは 4 スペース。csproj の書き換えに Git Bash の `sed -i` を使わない (改行が壊れる)
- テストは 251 件 (うち `Live/` の 1 件は環境変数が無ければ飛ばす)・10 秒ほど (ほとんどは `DefaultHandlerTest` の接続を拒まれるテストとタイムアウトのテスト)。警告 0 を保つ
- `Harness/FakeSlack`: 偽物は「送った要求の形とエラーの扱い」を確かめるためのもので、実物の代わりではない。応答の形は公開資料の読みで作ってある
- `Harness/MockHarness`: `Slack.Mock` を TestServer で立てる (実ポートは開かない)。モックが接続を切ったときの例外を、実際の通信と同じ `HttpRequestException` に直す (`AbortAsHttpRequestExceptionHandler`。Salesforce 版と同じ)
- `Live/LiveSlackTest`: 環境変数 `SlackTest__BotToken`・`SlackTest__ExpectedTeamId`・`SlackTest__UserId` があるときだけ、実物の Slack の DM に 1 通送る (無ければ `Assert.Ignore`)。値をテストの出力に出さない
- モック単体の起動: `dotnet run --project Source/Slack.Mock [-- --urls http://localhost:5090] [--data mock-data.json]` (既定 `http://localhost:5089`)。確かめ終わったら止める (常駐させたままにしない)
- 製品のアセンブリへの InternalsVisibleTo は出さない (`.Server` の internal を見せるのはテストだけ)

### SeleniumTest

```bash
cd Source
MSBUILDDISABLENODEREUSE=1 dotnet build Codeer.LowCode.Blazor.Connectors.Slack.SeleniumTest -m:1
dotnet test Codeer.LowCode.Blazor.Connectors.Slack.SeleniumTest --no-build
dotnet build-server shutdown
```

- 14 件・2 分ほど。Chrome が要る (chromedriver は Selenium Manager)。数分止まったら固まっている (調べる)
- `Harness/MockServer` がモックを Kestrel で空きポートに立て、`Harness/AppServer` が Example のサーバーを子プロセスで立てる (一時フォルダに `main.sql` を流した SQLite と、`DesignDataFileManager.CreateZipAsync` で作った App.zip。
  設定は環境変数で上書きし、`Slack__*` は手元の環境に実物の値があってもいつもモックの値で上書きする)。立てるのはフィクスチャごとに 1 回 (`TaskAssignmentTest` は `ScenarioSetUp`、`LookupByEmailTest` は `LookupByEmail=true` の別のアプリ)
- テストごとにモックを `Reset()` し、件名を Guid で変える。待つのは条件 (`WaitUntil`) で、時間では待たない
- 送ったかどうかはサーバーのログの行 (`Slack notification: task <Id> <結果> (<理由>)`) で確かめる。送る列は 1 本で順に処理するので、後の保存の結果が出たら前の保存の分は済んでいる (「0 通」の確かめはこれを使う)
- Chrome はパスワードの保存・漏洩の確認の吹き出しを止めて立てる (`WebDriverManager.CreateChrome`)。テストのユーザーのパスワードは弱いので、止めないとログインの後に吹き出しが出て、画面への入力が届かなくなる

## 設計

### 公開の型

`SlackNotifier`・`SlackNotificationSettings`・`SlackDirectMessage`・`SlackNotificationResult`・`SlackNotificationStatus`・`SlackUserLookupResult`・`SlackUserLookupStatus`・`SlackErrorKind`・`SlackException`。ほかは internal (`SlackApiClient`)。

- `SlackNotifier` (sealed): `new SlackNotifier(settings)` (設定の誤りは `SlackException`・Kind `NotSupported`) / `Task<SlackNotificationResult> SendAsync(SlackDirectMessage, CancellationToken = default)` /
  `Task<SlackUserLookupResult> LookupUserIdByEmailAsync(string email, CancellationToken = default)` (下の「メールアドレスから引く」)。
  テスト用に internal のコンストラクタ (HttpMessageHandler の差し替え) と internal の `Delay` (待ち時間の差し替え) がある
- ワークスペースの確認の結果と DM のチャンネルの ID を覚えるので、**アプリで 1 つを使い回す** (シングルトン)。複数の要求から同時に呼んでよい
- `SlackException` は `Kind` だけが公開。コンストラクタと `ErrorCode`・`RetryAfter` は internal (送信の失敗は結果で返すので、利用者が例外を作る・読む場面が無い)

### 設定 (`SlackNotificationSettings`)

| 項目 | 検証 (誤りは作るときに `SlackException`) |
|---|---|
| `BotToken` | 必須。空白・改行・制御文字・ASCII でない文字を含まない (ヘッダーに入れるため)。文言にトークンを入れない |
| `ExpectedTeamId` | 必須。`^[TE][A-Z0-9]+$` |
| `ApiUrl` | 既定 `https://slack.com/api/`。絶対 URL・https (http はループバックだけ)・クエリ / フラグメント / ユーザー情報なし。末尾の `/` は補う。文言にホスト名を入れない |
| `TimeoutSeconds` | 既定 100。1〜`int.MaxValue / 1000` |

### 送信の流れ (`SendAsync`)

1. **入力の検証** (失敗は例外でなく `Failed` / `InvalidRequest`。何も送らない)
   - `RecipientUserId`: `^[UW][A-Z0-9]{2,}$` (カンマ区切りの複数は通らない。複数を `conversations.open` に渡すと別の会話 (グループの DM) になるため)
   - `Text`: 空白だけは不可・4,000 文字まで (エスケープの前の文字数)
   - `LinkUrl`: 任意 (null・空なら付けない)。絶対 URL・https (http はループバックだけ)。`<` `>` `|`・空白・制御文字を含まない
2. **ワークスペースの確認**: 最初の送信で `auth.test` を 1 回呼び、`team_id` が `ExpectedTeamId` と違えば `Failed` / `WorkspaceMismatch` で**何も投稿しない**。
   成功だけを覚える (失敗は次の送信でまた確かめる)。同時に呼ばれても `SemaphoreSlim` で直列にして 1 回にする。
   `ExpectedTeamId` が `E` で始まるときは `enterprise_id` とも突き合わせる (Enterprise Grid の組織全体に入れたアプリ。実物では未確認)。
   違ったときの文言には、トークンのワークスペースの ID と `ExpectedTeamId` を入れる (秘密ではなく、設定の直しに要る)
3. **DM を開く**: `conversations.open` に `{"users":"<1 人>"}` → `channel.id`。利用者ごとに覚える (`ConcurrentDictionary`)。同時に開いても Slack は同じ ID を返す前提 (公開資料)。
   応答に `channel.id` が無ければ `Failed` / `Unknown` (投稿しない)
4. **投稿**: `chat.postMessage` に `{"channel","text","mrkdwn":false,"unfurl_links":false,"unfurl_media":false}`。`ok:true` で `Sent` + `Channel`・`Ts`。
   投稿が `channel_not_found` で失敗したら、その利用者の覚えた ID を捨てる (次の送信で開き直す。この送信は送り直さない)
- 本文: `Text` の `&` `<` `>` を `&amp;` `&lt;` `&gt;` にする (Slack の特殊な書き方 `<!channel>`・`<@U…>`・`<URL|表示>` を効かせない)。
  `LinkUrl` があれば改行して `<URL>` の形で足す (URL の `&` は `&amp;`)。`Channel`・`Ts` は**文字のまま** (数値で返っても書かれたとおりの文字。数値に直すと桁が落ちてメッセージを指せなくなる)
- 要求: `POST {ApiUrl}{メソッド}`・`Authorization: Bearer <トークン>`・`Content-Type: application/json; charset=utf-8`・本文の無い `auth.test` にも `{}` を付ける
  (本文の無い要求は、切断の後に .NET が自動で送り直すことがあるため)。リダイレクトに従わない (`SocketsHttpHandler { AllowAutoRedirect = false }`。トークンをほかの宛先へ送らない)

### やり直しと分類 (`SlackApiClient.CallAsync`)

| 観測 | `auth.test`・`conversations.open` (何度呼んでも同じ) | `chat.postMessage` |
|---|---|---|
| 429 | `Retry-After` だけ待ってやり直す (最大 4 回)。無ければ 1・2・4 秒 (+250 ミリ秒までの揺らぎ)。60 秒を超えるなら待たずに失敗。諦めたら `Failed` / `ServiceUnavailable` + `RetryAfter` (Slack が言った値。無ければ null) | 同じ (429 は処理されていないので投稿もやり直す) |
| 通信の失敗・タイムアウト | 3 回までやり直す。だめなら `Failed` / `ServiceUnavailable` (投稿していない) | つながる前の失敗 (`HttpRequestError` が NameResolutionError / ConnectionError / SecureConnectionError / ProxyTunnelError) は `Failed` / `ServiceUnavailable`。それ以外 (送った後の切断・タイムアウト・分類の無い例外) は `Unknown` / `WriteResultUnknown`。送り直さない |
| 502 / 503 / 504 | やり直す (待ちは `Retry-After` か 1・2・4 秒。60 秒超なら待たない)。だめなら `Failed` / `ServiceUnavailable` | `Unknown` / `WriteResultUnknown` |
| ほかの 5xx | `Failed` / `ServiceUnavailable` (やり直さない) | `Unknown` / `WriteResultUnknown` |
| 3xx | `Failed` / `Unknown` (リダイレクトに従わない) | `Unknown` / `WriteResultUnknown` |
| 4xx (429 以外。`ok:false` の JSON が無い) | 401 `Authentication`・403 `Forbidden`・ほか `InvalidRequest` (`Failed`) | 同じ (要求の誤りは受け付けられていないとみなす) |
| 200 で JSON のオブジェクトでない・`ok` が無い・2xx の 200 以外 | `Failed` / `Unknown` | `Unknown` / `WriteResultUnknown` |
| 200 (と 4xx) の `ok:false` | 下の表 | 下の表 |

`ok:false` の `error` の分類 (`ErrorCode` にそのまま入る)。`ok:false` で `error` が無ければ `Failed` / `InvalidRequest`。

| error | 種類 |
|---|---|
| `invalid_auth`・`not_authed`・`token_revoked`・`token_expired`・`account_inactive` | `Authentication` |
| `missing_scope`・`not_allowed_token_type`・`no_permission`・`access_denied`・`team_access_not_granted`・`ekm_access_denied` | `Forbidden` (`missing_scope` は応答の `needed` を文言に出す) |
| `user_not_found`・`users_not_found`・`user_disabled`・`user_not_visible`・`cannot_dm_bot`・`channel_not_found`・`is_archived` | `RecipientNotFound` |
| `ratelimited`・`service_unavailable`・`request_timeout` | `ServiceUnavailable` (やり直さない。やり直すのは HTTP 429 だけ) |
| `internal_error`・`fatal_error` | 投稿なら `Unknown` / `WriteResultUnknown`、ほかは `ServiceUnavailable` |
| ほか | `InvalidRequest` |

- `SendAsync` は例外を投げない。cancellationToken での取り消し (`OperationCanceledException`) だけは例外。やり直しの待ち (`Delay`) は取り消しを見ない (Teams と同じ)
- 応答の本文はバイトで読んで UTF-8 として解釈する (Content-Type の charset は見ない。知らない charset だと .NET の `ReadAsStringAsync` が `InvalidOperationException` を投げ、例外を投げない約束が破れるため)
- ID の検証の正規表現は末尾を `\z` にする (`$` は末尾の改行の手前にも合い、設定ファイルから読んだ `"T0…\n"` が通ってしまう)
- ワークスペースの確認はロックを持ったまま最大 4 回試す。Slack が応答しない障害では 1 回の確認がタイムアウト (既定 100 秒) × 4 + 待ち 7 秒ほどかかり、失敗は覚えないので、並んでいた呼び出しが順に同じだけ待つ。
  これは直さない (下の「決めてあること」の「応答の後に送る」)
- 結果の `Message` は英語・`Slack: ` で始まる。トークンと接続先のホスト名を入れない (例外の内側の文言も入れない)

### メールアドレスから引く (`LookupUserIdByEmailAsync`)

`users.lookupByEmail` で、メールアドレスから Slack のメンバー ID を引く。スコープ `users:read.email` が要る。例外を投げない (取り消しだけは `OperationCanceledException`)。

1. **入力の検証**: 前後の空白を除いて、空でない・254 文字まで・空白 / 制御文字を含まない・`@` が先頭と末尾でない。誤りは `Failed` / `InvalidRequest` (何も送らない)
2. **ワークスペースの確認**: `SendAsync` と同じ (`auth.test` を 1 回。成功を覚えて送信と共有する)。違えば `Failed` / `WorkspaceMismatch` で引かない
3. **引く**: `POST {ApiUrl}users.lookupByEmail`・本文は `application/x-www-form-urlencoded; charset=utf-8` の `email=…` (`SlackApiClient.CallFormAsync`)。
   公開資料の書き方がフォームなので、JSON にしていない (実物が JSON を受けるかは未確認。`Docs/Slack-ResearchRequest.md` の 37)。URL のクエリには載せない (メールアドレスがアクセスログに残る)
4. **結果** (`SlackUserLookupResult`: `Status`・`UserId`・`ErrorKind`・`ErrorCode`・`Message`・`RetryAfter`):
   - `Found` + `UserId` (`user.id` が `^[UW][A-Z0-9]{2,}\z` のとき)
   - `NotFound`: `users_not_found` (失敗ではなく「いない」)。`user.deleted` か `user.is_bot` が true の応答も `NotFound` (`ErrorCode` は `users_not_found`。送れない宛先なので)
   - `Failed`: ほかの失敗 (分類は送信と同じ表。`missing_scope` は `Forbidden` で `needed` を文言に出す)。`user.id` が無い・形が違う応答は `Failed` / `Unknown`
- 何度引いても同じなので、やり直しは `auth.test` と同じ (429 は `Retry-After` で最大 4 回・通信の失敗と 502 / 503 / 504 は 3 回)
- **メールアドレスを結果の文言・ログに出さない** (個人情報。テストで確かめている)
- 引いた結果は覚えない (メールアドレスは変わる。覚えるかは呼ぶ側)

## 決めてあること

- **この部品は 1 件の配信だけ。** 配送の永続化 (送信待ちの表)・重複の排除・再送のキュー・テナントごとの設定の解決・Elaphos の利用者 ID → Slack のメンバー ID の対応 (の保存) は持たない。
  保存と通知の関係 (どの保存で誰に送るか・送れなかったものをどうするか) は呼ぶ側 (ホストか Extras) の仕事。`Docs/Slack-Design.md` の 2 章の提案 (配送の表・リース・状態の遷移) は採っていない。`Unknown` の扱い (DM を見て判断する) も呼ぶ側
- **`SendAsync` は Slack の障害時に分の単位で掛かることがあるので、ホストは画面の要求の中で待たずに応答の後で送る。**
  ワークスペースの確認は同時の呼び出しを直列にしたまま (別々に確かめると、障害時に同じ確認を並べて Slack に投げる)、失敗も覚えない (直ったらすぐ送れる)。待ちの長さは画面の応答に響かせない形 (応答の後・裏の 1 本の列) で吸収する。
  Example はこの形 (保存の中では拾うだけ・応答の後に裏の処理が送る)。`TimeoutSeconds` を短くするのは補助 (短くすると遅いだけの Slack を失敗にする)
- **メールアドレスから引く口は、メンバー ID を引くだけ。** 引いた ID の保存 (利用者のマスタへの書き戻し)・覚えておくこと・利用者の一括の対応付けはしない (呼ぶ側の利用者のマスタの話)。Example も書き戻さない
- 作らないもの (今回の用途 (個人の DM への通知) に要らない・推測で広げない):
  - 「全員」の展開・チャンネルへの投稿・Incoming Webhook
  - OAuth の公開配布 (導入先ごとの社内アプリとして使う。トークンはホストの設定に置く)
  - テナントごとの設定の解決 (部品は渡された設定で送るだけ)
  - Block Kit (`blocks`)・メッセージの更新 / 削除・既読の確認
- **Extras のメンションへの結線は、Extras の口が公開されてから作る。** Extras に届け方を差し込む口 (`IPersonalNotifier`) が要る。口の仕様は M365 リポの `Docs/ExtrasNotifierRequest.md`。
  2026-12-14 に Extras のリモートの全ブランチを見たが、まだ push されていない。公開されたら、M365 (`Codeer.LowCode.Blazor.Connectors.M365.Extras` の `TeamsMentionNotifier`) と同じ進め方で、
  新しいパッケージ `Codeer.LowCode.Blazor.Connectors.Slack.Extras` に `SlackMentionNotifier : IPersonalNotifier` を作る (`Docs/TODO.md` の 1)

## Example

`Source/Example` (動かし方は `Docs/Example.md`)。題材は「タスクの担当者になったら、その人の Slack の DM に知らせる」。
Starter (`C:\GitHub\Codeer.LowCode.Blazor.Starter`。Starter のリポは変えない) の `export-app` で書き出した Cookie 認証のホスト (net10・core 1.4.1 系) から作った。版は手本 (Salesforce 版の Example) にそろえる。

### テンプレートとの違い (これだけ。ほかは書き出したまま)

| ファイル | 変えた所 |
|---|---|
| `LowCodeApp.Server/LowCodeApp.Server.csproj` | `.Server` の `ProjectReference` (公開したら `PackageReference` に) |
| `LowCodeApp.Server/SlackNotifications/` (新規) | `SlackSettings` (設定)・`TaskAssignment` (送るもの)・`TaskAssignmentInterceptor`・`TaskAssignmentNotifications` (送る列・シングルトンの `SlackNotifier`・ログ)・`TaskAssignmentNotificationService` (裏の処理) |
| `LowCodeApp.Server/Infrastructure/SystemConfig.cs` | `public SlackSettings Slack { get; set; }` |
| `LowCodeApp.Server/Infrastructure/CustomizedModuleDataIO.cs` | `TaskAssignments` (インターセプタ) を `AddInterceptor` で登録 |
| `LowCodeApp.Server/Infrastructure/DataService.cs` | `DisposeAsync` の先頭で `ModuleDataIO.TaskAssignments.Flush()` |
| `LowCodeApp.Server/Program.cs` | `AddHostedService<TaskAssignmentNotificationService>()` と `TaskAssignmentNotifications.Initialize(SystemConfig.Instance.Slack, …)` |
| `LowCodeApp.Server/appsettings.json` | データソースを `Main` (SQLite) だけに・`Slack` (`ApiUrl`・`ExpectedTeamId`・`AppOrigin`・`LookupByEmail`。トークンは書かない) |
| `LowCodeApp.Server/appsettings.Development.json` | DB・デザインの置き場と、モックを指す `Slack` |

### 結線の流れ

1. **保存の中** (`TaskAssignmentInterceptor.SubmitAsync`): `next()` の後、結果のどれかに `ExceptionMessage` があれば何もしない。
   `context.ChangedRecords` から `TaskItem` の `Add` と、書いた項目に `Assignee` を含む `Update` を拾い、保存した人の Id (`AuthorizationChecker.GetCurrentUserAsync`) と、
   保存の中で読んだ担当者の Id (`io.CreateSystemAccess().GetWithOwnedRecordsAsync`) を控える。読むのに失敗してもログだけで、保存は失敗させない
2. **応答の後** (`DataService.DisposeAsync` → `Flush`): 控えたものを送る列 (`Channel` 1 本) へ渡す。コミットかロールバックの後になる (本体にコミットの後の口は無いので、ここで代える)
3. **裏の処理** (`TaskAssignmentNotificationService`、1 件ずつ順に): 自分が担当なら送らない → `new DataService(保存した人の Id)` で読み直し、タスクが無い・担当者が控えと違えば送らない (ロールバックされた・その後に変わった) →
   担当者の `AppUser` の `SlackMemberId`。空なら、`LookupByEmail` が true でメールアドレスがあれば `LookupUserIdByEmailAsync` で引く (書き戻さない) → `SendAsync` → 結果をログ
- 本文は `タスクの担当になりました。(<保存した人の表示名> さんから)` だけ (**件名・内容などレコードの値は載せない**)。リンクは `AppOrigin` + `/Main/TaskItem/<Id>`
- 設定: `Slack:ApiUrl`・`Slack:ExpectedTeamId`・`Slack:AppOrigin`・`Slack:LookupByEmail` (既定 false) は appsettings、ボットのトークンは環境変数 `Slack__BotToken` だけ。
  どれかが足りない・`AppOrigin` が https でない (http はループバックだけ)・`SlackNotifier` の設定の誤り → 起動時に `Slack notification is off: …` を出して通知なしで動く
- 結果はサーバーのログにだけ出す (`Slack notification: task <Id> <Sent|Skipped|Failed|Unknown> (<理由>)`)。`Message` を画面に返さない。宛先・本文・メールアドレスはログに出さない
- 限界: 担当者を同じ値で書き直した更新 (`ChangedRecords` の書いた項目に `Assignee` が載る) は、変わったかどうかを見分けられないので送る。ジョブ (`Jobs/JobRuntimeHost`) の保存も同じインターセプタを通り、ジョブが終わって `DataService` を破棄した時に送る列へ渡す (コードを読んだだけで、テストはしていない)
- モジュール名を `Task` でなく `TaskItem` にしたのは、デザインのスクリプトの型名 (`Task`) とぶつからないようにするため

## 守ること

- **公開リポジトリ。** 実物のトークン・ワークスペース ID・メンバー ID・利用者名・ホスト名をコード・テスト・文書・ログ出力に書かない。例は作り物 (`T0MOCK0001`・`U0MOCK001`・`app.example.com` など)。
  ボットのトークンの例を `xoxb-` で始まる実物そっくりの形にしない (秘密の検出に掛かる。モックのトークンは `mock-bot-token-not-a-real-secret`)
- 実物の Slack の接続情報は、リポジトリの外 (環境変数・ユーザー シークレット) に置く。`Live/` のテストを足すときは、設定が無ければ飛ばす形にして、値の実物を期待値・記録した応答に残さない
- 実物の Slack で確かめていないことを「確認済み」と書かない。実物で分かったことは、このファイルの「確認済み・未確認・未実装」に反映する (応答を記録するときは ID・名前を伏せる)
- `Docs/TODO.md` には、このリポの外の何かを待っているものだけを書く (何を待っているか・来たら何をするか)。このリポの中でできることは後回しにせず、その場でやる。やらないと決めたことは上の「決めてあること」に書く
- 呼ぶ側の無い公開 API・要らない抽象を足さない
- 本体・Extras はそれぞれのリポで変える (このリポから直接編集しない)。足りない口はユーザーに相談
- ホストに置くべきもの (Controller・DI の要求・設定の読み込み) をライブラリに持ち込まない
- 文書 (README・Docs・CLAUDE.md・コメント) は日本語。英語は例外・結果の文言と nupkg の Description / ReleaseNotes だけ。会社名の表記は Codeer

## 確認済み・未確認・未実装 (2026-12-14 時点)

### 確かめたこと

- 偽物の Slack (`FakeSlack`) を相手にした自動テスト (要求の形・エスケープ・入力と設定の検証・上の「やり直しと分類」の表の各行と `ok:false` の error の全部・429 の待ち・結果不明の分類・知らない charset の応答・取り消し・文言にトークンとホスト名が出ないこと・同時の呼び出し)
- 既定の送信 (`SocketsHttpHandler`) を、このマシンだけの生の HTTP のサーバーに当てたテスト (届く・302 に従わず `Unknown`・投稿の応答のタイムアウトで `Unknown`・接続を拒まれたら `Failed`)
- モック (`Slack.Mock`) を相手にした自動テスト (1 通届く・同じ人に 2 通で DM は 1 つ・宛先ごとの結果・投稿後の回線断で `Unknown` かつモックには 1 通だけ・ワークスペース違いで 0 通・トークンの取り消し・スコープ不足・並列 20 件で `auth.test` が 1 回・`ts` が文字のまま一致・メールアドレスから引く・引くスコープが無ければ `missing_scope`・`Reset()` で DM の ID が変わらない)
- メールアドレスから引く口を偽物で (要求の形 (フォームの本文・`auth.test` が先)・2 回目は確認しない・いない / 無効 / ボットで `NotFound`・入力の誤り・`missing_scope`・ワークスペース違い・`user.id` の欠け・通信の失敗と 503 のやり直し・429 × 4・文言にメールアドレスとトークンが出ないこと)
- SeleniumTest で Example を通しで (モックが相手): 担当者つきで作ると担当者に 1 通・本文に件名と内容が無く、リンクがタスクの詳細・担当者がリンクを開くと詳細が出る・担当者を変えない更新では送らず、変えると新しい担当者に 1 通・
  メンバー ID の無い人 / 自分が担当では 0 通で保存はできる・Slack の失敗 (トークンの取り消し・429 で長い待ち・投稿の後の切断) でも保存され画面に失敗が出ない・保存に失敗した (必須の未入力) 分は送らない・
  `LookupByEmail=true` でメールアドレスが同じなら届き、いなければ 0 通で保存はできる・メンバー ID があれば引かない
- `.Server`・`.Test`・`Slack.Mock`・Example・SeleniumTest のビルド (警告 0)。nupkg に依存が無く、README・LICENSE・アイコンが入ること

**実物の Slack では 1 件も確かめていない (実測 0 件)。** 偽物とモックは公開資料の読みで作ったもので、実物の応答と同じとは限らない。

### 未確認 (実物の Slack でまだ見ていない)

- `mrkdwn:false` のときに、エスケープした `&lt;!channel&gt;`・`&amp;` が文字のまま (`<!channel>`・`&`) 表示され、メンションや一斉通知にならないこと。`<URL>` がリンクとして表示されること (`mrkdwn:false` でも `<URL>` がリンクになるか)。`unfurl_links:false` でプレビューが出ないこと
- `auth.test` の `team_id` (と Enterprise Grid の `enterprise_id`) の値の形・組織全体に入れたアプリでの値
- `conversations.open` が同じ利用者に同じ DM の ID を返すこと・無効な利用者 / ボット / 存在しない ID のときの error (`user_not_found`・`user_disabled`・`cannot_dm_bot`・`users_not_found` のどれになるか)
- 各 error の名前と、それが HTTP 200 で返ること (`missing_scope` の `needed`・`token_revoked`・`channel_not_found`・`is_archived` など)
- 429 と `Retry-After` (秒の整数) の形・投稿のチャンネルあたり約 1 件 / 秒の制限の実際
- 本文の長さ: 4,000 文字を上限にしたのは公開資料の推奨値から (Slack は 40,000 文字を超えると切り詰めると書いている)。エスケープで長くなった本文・絵文字 (サロゲート ペア) の数え方
- `chat.postMessage` の応答の `channel` が DM の ID (`D…`) で、`ts` が小数点 6 桁の文字であること
- 本文の無い要求を .NET が切断の後に送り直す件 (`{}` を付けた理由) は、.NET の挙動の読みで、実物の Slack への通信では見ていない
- 送り先が DM を開けない設定 (ワークスペースの管理者がアプリの DM を止めている・ゲスト) のときの error
- `users.lookupByEmail` の要求の形 (フォームで送っている。JSON でも通るか)・スコープ (`users:read.email` だけで足りるか)・いない / 無効 / ボット / ゲストのときの応答 (`users_not_found` か `user.deleted: true` か)・大文字と小文字

### 未実装 (どれもこのリポの外を待っている。`Docs/TODO.md`)

- Extras のメンションへの結線 (`Codeer.LowCode.Blazor.Connectors.Slack.Extras`。Extras の口の公開待ち)
- 実物の Slack での確認 (検証用のワークスペースとボットのトークン待ち)
- NuGet への公開 (公開の権限を持つ人が行う)
