# Slack ｜ 追加調査の依頼 (REQ-01)

Elaphos (Codeer.LowCode.Blazor) の Slack コネクター (`SlackNotifier`。ボットのトークンで、利用者 1 人の DM にメッセージを 1 通投稿する部品) を作りました。
実物の Slack ではまだ 1 件も確かめていないので、作りの前提にした挙動が正しいかを調べてください。

## コネクターがしていること (前提)

`https://slack.com/api/{method}` に `POST`・`Authorization: Bearer <ボットのトークン>`・`Content-Type: application/json; charset=utf-8`・本文は JSON。スコープは `chat:write` と `im:write` (メールアドレスから引くときだけ `users:read.email`)。

1. `auth.test` (本文 `{}`) → `team_id` を設定のワークスペースの ID と比べ、違えば何も投稿しない
2. `conversations.open` (`{"users":"U…"}`。1 人だけ) → `channel.id`
3. `chat.postMessage` (`{"channel":"D…","text":"…","mrkdwn":false,"unfurl_links":false,"unfurl_media":false}`) → `ok`・`channel`・`ts`
4. (任意) `users.lookupByEmail` → `user.id`

本文は、元の文の `&` `<` `>` を `&amp;` `&lt;` `&gt;` に置き換え、開く先の URL があれば改行して `<https://…>` の形で足します (URL の中の `&` も `&amp;`)。

## 回答の書き方

- 質問と同じ番号で、項目ごとに **「前提どおり / 違う / 条件による / 確認できず」** のどれかを先頭に書いてください
- 根拠を付けてください: 公式資料の URL (docs.slack.dev / api.slack.com / slack.com/help) と該当の文の引用、または実測の要求と応答
- **実測 (実物のワークスペースに送って確かめた) と、資料の読み取りを必ず区別**してください。実測が 1 件も無ければ、冒頭にそう書いてください
- 資料に書いていない・資料どうしが食い違うものは、推測で埋めずに「確認できず」とし、実物で確かめる最小の要求 (1 項目 1 要求) を書いてください
- トークン・ワークスペースの ID・メンバー ID・利用者名・メールアドレスの実物を書かないでください (例は `T0EXAMPLE`・`U0EXAMPLE`・`user@example.com`)
- 回答は Markdown のファイル 1 つ (`Slack-REQ-01.md`) にしてください

## 質問

### A. 本文の表示

1. `mrkdwn:false` のとき、`text` の中の `&lt;!channel&gt;`・`&lt;@U0EXAMPLE&gt;`・`&amp;` は、文字のまま (`<!channel>`・`<@U0EXAMPLE>`・`&`) 表示され、メンション・一斉通知にならない
2. `mrkdwn:false` でも、エスケープしていない `<!channel>`・`<!here>`・`<@U…>`・`<#C…>` は特別な扱い (通知・リンク) になる (だからエスケープが要る)。`mrkdwn:false` が止めるのは `*太字*` などの書式だけ
3. `mrkdwn:false` でも、`<https://example.com/a?x=1&amp;y=2>` はクリックできるリンクとして表示され、開く URL は `https://example.com/a?x=1&y=2` になる
4. `<URL>` の中に書けない文字は `<` `>` `|` と空白だけ。日本語・`%` エンコード済みの文字・`#`・`?` はそのまま書ける。URL の長さの上限はあるか
5. `unfurl_links:false`・`unfurl_media:false` で、リンクのプレビューは出ない (ボットのトークンの投稿でも)
6. `text` の中の改行 `\n` は改行として表示される
7. `text` の長さ: 公式の推奨は 4,000 文字まで、40,000 文字を超えると切り捨てられる (エラーにはならない / `msg_too_long` になるのはどの場合か)。数えるのは文字か、バイトか、エスケープの前か後か。絵文字 (サロゲートペア) の数え方
8. `chat.postMessage` を `text` だけ (`blocks` なし) で送ったとき、端末の通知 (プッシュ・デスクトップ) には `text` がそのまま出る

### B. ワークスペースの確認 (`auth.test`)

9. ボットのトークンでの `auth.test` は追加のスコープが要らず、応答に `team_id` (`T…`) が入る。この値は、ブラウザの URL `app.slack.com/client/T…/…` の `T…` と同じ
10. Enterprise Grid: ワークスペース 1 つに入れたアプリのボットのトークンでは、`team_id` はそのワークスペースの `T…`、`enterprise_id` は `E…`。組織全体に入れた (org-wide) アプリのトークンでは `team_id` に何が入るか (`E…` か、どれかのワークスペースの `T…` か)。Grid でない環境では `enterprise_id` は項目ごと無いか、`null` か
11. `auth.test` の本文に `{}` を付けて JSON で送ってよい (本文なしでなくても通る)
12. `auth.test` の回数の上限 (Tier) と、アプリが起動のたびに 1 回呼ぶ使い方に問題が無いこと

### C. DM を開く (`conversations.open`)

13. `users` に 1 人のメンバー ID を渡すと、ボットとその人の DM (`D…`) の ID が `channel.id` で返る。すでにあれば同じ ID が返り、何度呼んでも同じ (`already_open` が付くだけ)
14. 同じ人への `conversations.open` を同時に 2 つ送っても、DM は 1 つで、同じ ID が返る
15. DM の ID はずっと変わらない (アプリを入れ直す・利用者を無効にして戻す・トークンを作り直す、のそれぞれで変わるか)。覚えた ID が使えなくなったときの `chat.postMessage` のエラーは `channel_not_found` か
16. 宛先ごとのエラーの名前 (HTTP のステータスと `error`): 存在しないメンバー ID / 無効にした (deactivated) 利用者 / ボットの利用者 / 自分 (ボット自身) / ゲスト (single-channel・multi-channel) / Slack Connect の外部の利用者 / 別のワークスペースの利用者。前提は `user_not_found`・`user_disabled`・`cannot_dm_bot`・`user_not_visible`
17. `conversations.open` を飛ばして、`chat.postMessage` の `channel` にメンバー ID (`U…`) を直接書く方法は今も使えるか。公式に推奨されるのはどちらか (前提: `conversations.open` で開いた `D…` に投稿するのが推奨)
18. メンバー ID の形: `U` か `W` で始まり、大文字の英字と数字だけ。長さの範囲

### D. 投稿 (`chat.postMessage`)

19. 成功の応答の `channel` は投稿先の DM の ID (`D…`)、`ts` は `"1700000000.000100"` のような小数点 6 桁の文字 (JSON の文字で、数値ではない)
20. HTTP 200 で `ok:false` のときの `error` の名前の一覧のうち、DM への投稿で起こり得るもの。特に `channel_not_found`・`is_archived`・`not_in_channel`・`msg_too_long`・`no_text`・`restricted_action`・`account_inactive`・`token_revoked`・`token_expired`・`invalid_auth`・`not_authed`・`missing_scope`・`ekm_access_denied`・`team_access_not_granted`・`access_denied`・`no_permission`・`not_allowed_token_type`
21. `missing_scope` の応答には `needed` (足りないスコープ) と `provided` (持っているスコープ) が入る
22. `ok:false` の `error` が `internal_error`・`fatal_error`・`service_unavailable`・`request_timeout`・`ratelimited` のとき、メッセージは投稿されていないと言えるか (言えないものはどれか)
23. `ok:false` は HTTP 200 以外 (4xx・5xx) でも返ることがあるか。`invalid_auth` は 200 か 401 か
24. 同じ内容を 2 回送ると 2 通になる (Slack の側で重複を落とす仕組み・冪等キーは無い)。応答を受け取れなかった投稿が届いたかを後から確かめる方法 (`conversations.history` に要るスコープ。`im:history`)
25. ボットからの DM は、受け取る人の Slack ではどこに出るか (アプリの「メッセージ」タブ)。アプリの設定で「メッセージ タブ」を有効にしていないと届かない・見えない、ということはあるか

### E. 回数の上限とやり直し

26. HTTP 429 のとき `Retry-After` ヘッダーは秒の整数で必ず付く。429 の本文は `{"ok":false,"error":"ratelimited"}` か。429 の要求は処理されていない (同じ要求を待ってから送り直してよい)
27. HTTP 200 で `error: "ratelimited"` が返ることはあるか
28. `chat.postMessage` の上限: チャンネルあたり約 1 件 / 秒 (短い時間の超過は許される) と、ワークスペース全体の上限。別々の人の DM に続けて送るとき、掛かるのはどちらか
29. `conversations.open`・`auth.test`・`users.lookupByEmail` の Tier と 1 分あたりの目安
30. 2025 年以降の、マーケットプレイス外のアプリへの回数の上限の変更 (`conversations.history` など) は、上の 4 つのメソッドに関係するか
31. Slack の障害時に返る HTTP のステータス (500・502・503・504) と本文の形 (JSON か HTML か)。3xx のリダイレクトが返ることはあるか

### F. トークンと権限

32. ボットのトークンは期限が無い (トークンのローテーションを有効にしていなければ)。ローテーションを有効にすると 12 時間で切れ、`token_expired` になる
33. アプリをアンインストールした・トークンを取り消したときの `error` (`token_revoked` / `account_inactive` / `invalid_auth` のどれか)
34. スコープを足した後は再インストールが要り、トークンの文字は変わるか
35. ワークスペースの管理者がアプリの承認を必須にしているとき、承認の前の呼び出しのエラー
36. ボットのトークンは HTTP の `Authorization` ヘッダーだけで送れる (本文・URL に書く必要は無い)。`slack.com` 以外の宛先 (GovSlack の `slack-gov.com` など) の API の URL

### G. メールアドレスからメンバー ID を引く (`users.lookupByEmail`)

37. 要求の形: コネクターは `application/x-www-form-urlencoded` の本文 (`email=user%40example.com`) で POST している。これで通るか (JSON の本文では通らないか)
38. スコープは `users:read.email` だけで足りるか (`users:read` も要るか)
39. 見つからない・無効にした利用者・ゲスト・ボットのときの `error` (`users_not_found`)。無効にした利用者は見つからない扱いか、`user.deleted: true` で返るか
40. メールアドレスの大文字・小文字は区別されるか。利用者がプロフィールのメールアドレスを隠す設定はあるか (あれば引けるか)
41. Tier と 1 分あたりの目安
42. メールアドレスに ASCII でない文字 (国際化ドメイン名・日本語のドメイン) があるとき、受け付けて引けるか
43. Slack Connect の外部の組織の人は、メールアドレスで引けるか。ボットから DM を開けるか。そのときの `error`

### I. リンクを開く

44. DM の中の `<https://example.com/Main/TaskItem/12>` のリンクを Slack のデスクトップ・モバイル (アプリ内ブラウザ) から開いたとき、URL は書き換えられずにそのまま開くか (Slack のリダイレクトを挟むか・パスのエスケープは保たれるか・リファラーは付くか)

### H. 検証環境

45. 無料の検証用ワークスペースで、上の 1〜44 のうち確かめられないもの (Enterprise Grid・ゲストなど) と、Developer Sandbox で確かめられるもの
46. 回数の上限 (429) を、検証用のワークスペースで安全に起こす方法

## 実測できる場合

検証用のワークスペースがあるなら、[Slack-Live.md](Slack-Live.md) の手順でアプリを用意し、上の項目を 1 項目 1 要求で送って、要求 (トークンは伏せる) と応答 (ID は伏せる) を番号つきで記録してください。優先は 1〜3・5・13・16・19・21・26・37 です。
