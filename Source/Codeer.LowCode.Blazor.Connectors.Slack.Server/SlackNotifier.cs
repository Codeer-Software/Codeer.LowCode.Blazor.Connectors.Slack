using System.Collections.Concurrent;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace Codeer.LowCode.Blazor.Connectors.Slack.Server
{
    /// <summary>
    /// Slack の利用者 1 人の DM (ボットとの 1 対 1 の会話) に、メッセージを 1 つ投稿する (Slack の Web API の auth.test → conversations.open → chat.postMessage)。
    /// チャンネルには投稿しない。Slack アプリのボットのトークン (スコープ chat:write と im:write) で呼ぶ。
    /// ワークスペースの確認の結果と DM のチャンネルの ID を覚えるので、アプリの中で 1 つを使い回す。複数の要求から同時に呼んでよい。
    /// </summary>
    public sealed class SlackNotifier
    {
        //Slack のメンバー ID (U か W で始まる。カンマ区切りの複数は通さない。$ は末尾の改行の手前にも合うので \z)
        static readonly Regex UserIdPattern = new(@"^[UW][A-Z0-9]{2,}\z", RegexOptions.CultureInvariant);

        //本文の長さの上限 (エスケープの前の文字数)
        internal const int MaxTextLength = 4000;

        readonly SlackApiClient _client;
        readonly string _expectedTeamId;
        //ワークスペースの確認 (auth.test) は同時に呼ばれても 1 回にする。成功だけを覚える
        readonly SemaphoreSlim _workspaceLock = new(1, 1);
        volatile bool _workspaceVerified;
        //宛先のメンバー ID → DM のチャンネルの ID
        readonly ConcurrentDictionary<string, string> _channels = new(StringComparer.Ordinal);

        /// <exception cref="SlackException">設定の誤り。</exception>
        public SlackNotifier(SlackNotificationSettings settings)
            : this(settings, null)
        {
        }

        /// <param name="handler">HTTP の送信を差し替えるとき (テスト)。null なら既定。</param>
        internal SlackNotifier(SlackNotificationSettings settings, HttpMessageHandler? handler)
        {
            if (settings == null) throw new SlackException("Slack notification settings are required.");
            var apiUrl = settings.Validate();
            _expectedTeamId = settings.ExpectedTeamId;
            _client = new SlackApiClient(apiUrl, settings.BotToken, settings.TimeoutSeconds, handler);
        }

        //テストで待ち時間を無くすための差し替え口
        internal Func<TimeSpan, Task> Delay
        {
            get => _client.Delay;
            set => _client.Delay = value;
        }

        /// <summary>
        /// メッセージを 1 つ投稿する。失敗しても例外を投げずに結果で返す (通知の失敗で元の処理を止めないため)。
        /// 回数の上限 (429) は少し待って送り直す。投稿を送った後に応答を受け取れなかったときは送り直さずに <see cref="SlackNotificationStatus.Unknown"/> で返す (二重に投稿しないため)。
        /// cancellationToken で取り消したときだけは OperationCanceledException になる。
        /// </summary>
        public async Task<SlackNotificationResult> SendAsync(SlackDirectMessage message, CancellationToken cancellationToken = default)
        {
            if (message == null) return Failed(SlackErrorKind.InvalidRequest, "The message is required.");
            var recipient = message.RecipientUserId ?? string.Empty;
            if (!UserIdPattern.IsMatch(recipient))
                return Failed(SlackErrorKind.InvalidRequest, "RecipientUserId must be the member ID of one Slack user (such as U0123ABCD).");
            if (string.IsNullOrWhiteSpace(message.Text))
                return Failed(SlackErrorKind.InvalidRequest, "Text is required.");
            if (MaxTextLength < message.Text.Length)
                return Failed(SlackErrorKind.InvalidRequest, $"Text must be {MaxTextLength} characters or less.");
            if (!string.IsNullOrEmpty(message.LinkUrl) && !IsValidLink(message.LinkUrl))
                return Failed(SlackErrorKind.InvalidRequest, "LinkUrl must be an absolute https URL without spaces, '<', '>' or '|' (http is allowed only for this machine (loopback)).");

            cancellationToken.ThrowIfCancellationRequested();
            string? channel = null;
            try
            {
                await VerifyWorkspaceAsync(cancellationToken);
                channel = await GetChannelAsync(recipient, cancellationToken);
                var body = new JsonObject
                {
                    ["channel"] = channel,
                    ["text"] = CreateText(message.Text, message.LinkUrl),
                    ["mrkdwn"] = false,
                    ["unfurl_links"] = false,
                    ["unfurl_media"] = false,
                };
                using var response = await _client.CallAsync("chat.postMessage", body, true, cancellationToken);
                var root = response.RootElement;
                return new SlackNotificationResult
                {
                    Status = SlackNotificationStatus.Sent,
                    Channel = GetText(root, "channel") ?? channel,
                    Ts = GetText(root, "ts"),
                };
            }
            catch (SlackException e)
            {
                //DM が無くなった (覚えていたチャンネルの ID が古い)。次の送信で開き直す (この送信は送り直さない)
                if (channel != null && e.ErrorCode == "channel_not_found")
                    _channels.TryRemove(new KeyValuePair<string, string>(recipient, channel));
                return new SlackNotificationResult
                {
                    Status = e.Kind == SlackErrorKind.WriteResultUnknown ? SlackNotificationStatus.Unknown : SlackNotificationStatus.Failed,
                    ErrorKind = e.Kind,
                    ErrorCode = e.ErrorCode,
                    Message = e.Message,
                    RetryAfter = e.RetryAfter,
                };
            }
        }

        /// <summary>
        /// メールアドレスから Slack のメンバー ID を引く (users.lookupByEmail。スコープ users:read.email が要る)。宛先のメンバー ID を登録していない人に送るときに使う。
        /// 失敗しても例外を投げずに結果で返す。ワークスペースの確認は送信と同じく先にする。その人がワークスペースにいない (無効・ボットを含む) ときは <see cref="SlackUserLookupStatus.NotFound"/> (失敗ではない)。
        /// 引けた人がアプリの利用者と同じ人かは、メールアドレスの一致以上には確かめない (同じメールアドレスを別の人が使っていないかは呼ぶ側の責任)。
        /// メールアドレスは結果の文言に入れない。cancellationToken で取り消したときだけは OperationCanceledException になる。
        /// </summary>
        public async Task<SlackUserLookupResult> LookupUserIdByEmailAsync(string email, CancellationToken cancellationToken = default)
        {
            if (!IsValidEmail(email))
                return new SlackUserLookupResult { Status = SlackUserLookupStatus.Failed, ErrorKind = SlackErrorKind.InvalidRequest, Message = "Slack: the email address is empty or not in the form of an email address." };

            cancellationToken.ThrowIfCancellationRequested();
            try
            {
                await VerifyWorkspaceAsync(cancellationToken);
                using var response = await _client.CallFormAsync("users.lookupByEmail", new Dictionary<string, string> { ["email"] = email.Trim() }, cancellationToken);
                var user = response.RootElement.TryGetProperty("user", out var value) && value.ValueKind == JsonValueKind.Object ? value : default;
                var id = user.ValueKind == JsonValueKind.Object ? GetText(user, "id") : null;
                if (string.IsNullOrEmpty(id) || !UserIdPattern.IsMatch(id))
                    return new SlackUserLookupResult { Status = SlackUserLookupStatus.Failed, ErrorKind = SlackErrorKind.Unknown, Message = "Slack: users.lookupByEmail did not return the member ID." };
                //無効になった人・ボットには DM を送れないので「いない」と同じに扱う
                if (IsTrue(user, "deleted") || IsTrue(user, "is_bot"))
                    return new SlackUserLookupResult { Status = SlackUserLookupStatus.NotFound, ErrorCode = "users_not_found" };
                return new SlackUserLookupResult { Status = SlackUserLookupStatus.Found, UserId = id };
            }
            catch (SlackException e) when (e.ErrorCode == "users_not_found")
            {
                return new SlackUserLookupResult { Status = SlackUserLookupStatus.NotFound, ErrorCode = e.ErrorCode };
            }
            catch (SlackException e)
            {
                return new SlackUserLookupResult
                {
                    Status = SlackUserLookupStatus.Failed,
                    ErrorKind = e.Kind,
                    ErrorCode = e.ErrorCode,
                    Message = e.Message,
                    RetryAfter = e.RetryAfter,
                };
            }
        }

        //メールアドレスの形 (厳密な検査はしない。空白・制御文字が無く、@ の前後に文字がある 254 文字以内)
        internal static bool IsValidEmail(string? email)
        {
            var text = email?.Trim();
            if (string.IsNullOrEmpty(text) || 254 < text.Length) return false;
            if (text.Any(c => char.IsWhiteSpace(c) || char.IsControl(c))) return false;
            var at = text.LastIndexOf('@');
            return 0 < at && at < text.Length - 1;
        }

        static bool IsTrue(JsonElement element, string name)
            => element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.True;

        static SlackNotificationResult Failed(SlackErrorKind kind, string message)
            => new() { Status = SlackNotificationStatus.Failed, ErrorKind = kind, Message = "Slack: " + message };

        //トークンのワークスペースが設定と同じかを確かめる (違えば何も投稿しない)。成功だけを覚え、失敗は次の送信でまた確かめる
        async Task VerifyWorkspaceAsync(CancellationToken cancellationToken)
        {
            if (_workspaceVerified) return;
            await _workspaceLock.WaitAsync(cancellationToken);
            try
            {
                if (_workspaceVerified) return;
                using var response = await _client.CallAsync("auth.test", new JsonObject(), false, cancellationToken);
                var root = response.RootElement;
                var teamId = GetText(root, "team_id");
                var enterpriseId = GetText(root, "enterprise_id");
                if (teamId != _expectedTeamId && !(_expectedTeamId.StartsWith('E') && enterpriseId == _expectedTeamId))
                    throw new SlackException($"Slack: the bot token belongs to another workspace ({teamId ?? "unknown"}) than ExpectedTeamId ({_expectedTeamId}). Nothing was posted. Check the bot token and ExpectedTeamId.",
                        SlackErrorKind.WorkspaceMismatch);
                _workspaceVerified = true;
            }
            finally
            {
                _workspaceLock.Release();
            }
        }

        //宛先との DM のチャンネルの ID (覚えていなければ conversations.open で開く。すでにある DM なら同じ ID が返る)
        async Task<string> GetChannelAsync(string recipient, CancellationToken cancellationToken)
        {
            if (_channels.TryGetValue(recipient, out var cached)) return cached;
            using var response = await _client.CallAsync("conversations.open", new JsonObject { ["users"] = recipient }, false, cancellationToken);
            var channel = response.RootElement.TryGetProperty("channel", out var value) && value.ValueKind == JsonValueKind.Object ? GetText(value, "id") : null;
            if (string.IsNullOrEmpty(channel))
                throw new SlackException("Slack: conversations.open did not return the ID of the direct message.", SlackErrorKind.Unknown);
            return _channels.GetOrAdd(recipient, channel);
        }

        //URL のうちリンクとして書けるもの (<URL> の形に入れるので < > | と空白・制御文字を含まない)
        internal static bool IsValidLink(string url)
        {
            if (url.Any(c => char.IsWhiteSpace(c) || char.IsControl(c) || c is '<' or '>' or '|')) return false;
            if (!Uri.TryCreate(url, UriKind.Absolute, out var uri)) return false;
            return uri.Scheme == Uri.UriSchemeHttps || (uri.Scheme == Uri.UriSchemeHttp && uri.IsLoopback);
        }

        /// <summary>
        /// 投稿の text。本文の &amp; &lt; &gt; をエスケープし (Slack の特殊な書き方 &lt;!channel&gt;・&lt;@U…&gt; を効かせない)、リンクがあれば改行して &lt;URL&gt; を足す (URL の &amp; もエスケープ)。
        /// </summary>
        internal static string CreateText(string text, string? linkUrl)
        {
            var builder = new StringBuilder(Escape(text));
            if (!string.IsNullOrEmpty(linkUrl)) builder.Append('\n').Append('<').Append(Escape(linkUrl)).Append('>');
            return builder.ToString();
        }

        static string Escape(string text) => text.Replace("&", "&amp;").Replace("<", "&lt;").Replace(">", "&gt;");

        //文字の値 (数値で返ってきたら書かれたとおりの文字。数値に直さない)
        static string? GetText(JsonElement element, string name)
        {
            if (!element.TryGetProperty(name, out var value)) return null;
            return value.ValueKind switch
            {
                JsonValueKind.String => value.GetString(),
                JsonValueKind.Number => value.GetRawText(),
                _ => null,
            };
        }
    }
}
