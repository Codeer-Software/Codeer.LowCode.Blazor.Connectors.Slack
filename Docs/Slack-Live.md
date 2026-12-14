# Slack ｜ 検証用ワークスペースで自分のDMを受け取る

対象は社内検証。準備するのはワークスペースを管理できる人、受信用の本人アカウント、ローカルのPowerShell。初回は無料の検証用ワークスペースでカスタムアプリを1つ使う。既存ワークスペースを使う場合は管理者のアプリ承認設定とアプリ枠を確認する。Enterprise固有機能の検証にはDeveloper Sandboxも選べる。[ワークスペース作成](https://slack.com/create)／[無料版の制限](https://slack.com/help/articles/27204752526611-Feature-limitations-on-the-free-version-of-Slack)／[Developer Sandbox](https://docs.slack.dev/tools/developer-sandboxes/)

## Slack側の操作

1. 検証用ワークスペースを作成、または自社の検証用にサインイン。テストの宛先はまず自分にする。
2. [Your Apps](https://api.slack.com/apps) → **Create New App** → **From scratch**。アプリ名を `CLB Mention Test`、対象を検証ワークスペースにして作成する。
3. **OAuth & Permissions** → **Scopes** → **Bot Token Scopes** で `chat:write` と `im:write` を追加。メンバーID直接指定の試験ならこの2つ。メール照合を試すときだけ `users:read.email` を追加。
4. **Install to Workspace** でアクセス先を確認して許可。管理者承認制なら承認後に進む。スコープ追加後は再インストールする。表示された **Bot User OAuth Token** をローカルのシークレットストアに保存する。
5. Slackで自分のプロフィールのその他メニューから **メンバーIDをコピー**。表示名の同姓同名を避けられる。下記の環境変数はローカルセッションへ設定する。トークンはチャット、設計ファイル、リポジトリへ貼らない。[設定画面](https://docs.slack.dev/app-management/quickstart-app-settings/)／[OAuth](https://docs.slack.dev/authentication/installing-with-oauth/)

## 公式APIで1通だけ送る

PowerShell 7。`SLACK_BOT_TOKEN`、`SLACK_TEST_USER_ID`、`SLACK_EXPECTED_TEAM_ID` をローカルで設定する。最後はワークスペースURL `app.slack.com/client/T…/…` の `T…` 等から管理者が確認したID。同じ値をCLBの接続設定にも登録する。次のコードを実行すると指定した本人に実際に1通届く。

```powershell
$headers = @{ Authorization = "Bearer $env:SLACK_BOT_TOKEN" }
function Invoke-SlackTest([string]$method, [hashtable]$payload) {
    $r = Invoke-RestMethod -Method Post -Uri "https://slack.com/api/$method" -Headers $headers -ContentType 'application/json; charset=utf-8' -Body ($payload | ConvertTo-Json -Compress)
    if (-not $r.ok) { throw "$method / $($r.error)" }
    return $r
}
if (!$env:SLACK_TEST_USER_ID -or !$env:SLACK_EXPECTED_TEAM_ID) { throw 'テスト受信者とワークスペースIDが必要です' }
$who = Invoke-SlackTest 'auth.test' @{}
if ($who.team_id -ne $env:SLACK_EXPECTED_TEAM_ID) { throw 'ワークスペースが一致しません' }
$dm = Invoke-SlackTest 'conversations.open' @{ users = $env:SLACK_TEST_USER_ID }
$sent = Invoke-SlackTest 'chat.postMessage' @{ channel = $dm.channel.id; text = 'CLB 実機テスト 1通目'; mrkdwn = $false }
$sent | Select-Object channel, ts
```

SlackのアプリとのDMを開いて文言・送信元を確認。デスクトップ通知を切っていてもDM履歴で判断できる。

## CLBと組み合わせる（実装後）

| 手順 | 確認する結果 |
|---|---|
| CLBの利用者Aに自分のSlackメンバーIDとTeam IDを登録し、利用者BとしてAをメンション | 投稿が保存され、Aに1件だけDM。通知のリンクが該当レコードを開く |
| 同じイベントをもう一度処理。次に新しいコメントから再度Aをメンション | 前者は増えず、後者は1件追加 |
| 2人をメンションし、片方だけ紐付けを外す | 解決できた1人だけに届く。未解決は記録され、別人への代替配送なし |
| Slackを失効させてメール併用で新規投稿 | メールは設定どおり。Slackの失敗はコメントの保存を取り消さない |
| Aのレコード閲覧権を外して古いリンクを開く | CLBが閲覧を拒否。Slack本文から業務データを読めない |

記録は発生日、接続別名、アプリ版、イベントID、配送状態、DMのメッセージ識別子の対応。証跡を共有する際はメンバーの個人情報を除く。テスト後は不要なアプリをアンインストールし、ローカルの検証トークンを削除する。
