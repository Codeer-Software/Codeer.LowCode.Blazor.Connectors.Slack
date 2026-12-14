using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Slack.Mock
{
    /// <summary>
    /// Slack の Web API のうち、DM の通知に使う 3 つのメソッド (auth.test・conversations.open・chat.postMessage) のモックの状態と処理。
    /// Slack の公開資料の読みで作ったもので、実物の Slack で確かめたものではない (エラーの名前・応答の形・制限の数は実物と違うことがある)。
    /// 状態はメモリだけにある (止めると初期データに戻る)。複数の要求から同時に呼んでよい。
    /// </summary>
    public sealed partial class MockSlack
    {
        //投稿の本文の長さの上限 (超えると msg_too_long)
        public const int MaxMessageLength = 40000;

        //応答の JSON (& や日本語をエスケープしない)
        static readonly JsonSerializerOptions ResponseJsonOptions = new() { Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

        static readonly JsonSerializerOptions DataJsonOptions = new() { PropertyNameCaseInsensitive = true, ReadCommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true };

        readonly object _lock = new();
        readonly string _initialJson;
        MockSlackData _data = new();
        //DM の相手 → チャンネルの ID / グループの DM の顔ぶれ (並べてカンマでつないだもの) → チャンネルの ID / チャンネルの ID → DM の相手 (グループは空)
        readonly Dictionary<string, string> _directChannels = new(StringComparer.Ordinal);
        readonly Dictionary<string, string> _groupChannels = new(StringComparer.Ordinal);
        readonly Dictionary<string, string> _channelRecipients = new(StringComparer.Ordinal);
        readonly Dictionary<string, DateTimeOffset> _lastPostTimes = new(StringComparer.Ordinal);
        readonly List<MockPostedMessage> _messages = new();
        readonly List<string> _calls = new();
        int _channelNumber;
        long _lastTsMicroseconds;

        MockSlack(string json)
        {
            _initialJson = json;
            Load();
        }

        /// <summary>データの JSON (mock-data.json の形) から作る。</summary>
        public static MockSlack FromJson(string json) => new(json);

        /// <summary>データのファイル (mock-data.json の形) から作る。</summary>
        public static MockSlack FromFile(string path) => new(File.ReadAllText(path));

        /// <summary>チャンネルごとに 1 秒に 1 件を超える投稿を 429 にする (既定オフ)。</summary>
        public bool PerChannelRateLimit { get; set; }

        /// <summary>今の時刻 (ts とチャンネルごとの制限に使う。テストで差し替える)。</summary>
        public Func<DateTimeOffset> Now { get; set; } = () => DateTimeOffset.UtcNow;

        public string TeamId { get { lock (_lock) return _data.TeamId; } }

        /// <summary>データのファイルの最初のトークン (起動時に表示するもの)。</summary>
        public string DefaultToken { get { lock (_lock) return _data.Tokens.FirstOrDefault()?.Token ?? string.Empty; } }

        public IReadOnlyList<MockUser> Users { get { lock (_lock) return _data.Users.ToList(); } }

        /// <summary>投稿されたメッセージ (投稿の順)。</summary>
        public IReadOnlyList<MockPostedMessage> Messages { get { lock (_lock) return _messages.ToList(); } }

        /// <summary>受け付けた要求のメソッドの名前 (届いた順。障害を仕込んだものも含む)。</summary>
        public IReadOnlyList<string> Calls { get { lock (_lock) return _calls.ToList(); } }

        /// <summary>
        /// 投稿・要求の記録・仕込んだ障害を消して、利用者とトークンを初期データに戻す (取り消したトークンも戻る)。
        /// DM の ID は消さない (実物と同じく、同じ人の DM はいつも同じ ID。ID を覚えている送り手を立てたまま戻しても、別の人に届かない)。
        /// </summary>
        public void Reset()
        {
            lock (_lock)
            {
                Load();
                _lastPostTimes.Clear();
                _messages.Clear();
                _calls.Clear();
                _faults.Clear();
            }
        }

        /// <summary>トークンを取り消す (以後 token_revoked)。</summary>
        public void RevokeToken(string token)
        {
            lock (_lock)
            {
                var found = _data.Tokens.FirstOrDefault(e => e.Token == token) ?? throw new ArgumentException("The token is not in the mock data.", nameof(token));
                found.Revoked = true;
            }
        }

        void Load()
        {
            var data = JsonSerializer.Deserialize<MockSlackData>(_initialJson, DataJsonOptions) ?? throw new InvalidDataException("The mock data is empty.");
            if (string.IsNullOrEmpty(data.TeamId)) throw new InvalidDataException("teamId is required.");
            if (data.Tokens.Count == 0 || data.Tokens.Any(e => string.IsNullOrEmpty(e.Token))) throw new InvalidDataException("tokens must have one or more tokens.");
            if (data.Users.Any(e => string.IsNullOrEmpty(e.Id))) throw new InvalidDataException("users must have id.");
            _data = data;
        }

        /// <summary>
        /// 要求 1 つを処理する。method は /api/ の後ろ (auth.test など)、authorization は Authorization ヘッダー、body は要求の本文。
        /// 本文は Content-Type が application/json か application/x-www-form-urlencoded のときだけ読む (ほかは引数が無いものとして扱う)。
        /// </summary>
        public MockResponse Handle(string method, string? authorization, string? contentType, string? body)
        {
            lock (_lock)
            {
                _calls.Add(method);
                var fault = TakeFault(FaultTiming.Before, method);
                if (fault != null) return FaultResponse(fault);

                var token = authorization != null && authorization.StartsWith("Bearer ", StringComparison.Ordinal) ? authorization["Bearer ".Length..].Trim() : null;
                if (string.IsNullOrEmpty(token)) return Error("not_authed");
                var known = _data.Tokens.FirstOrDefault(e => e.Token == token);
                if (known == null) return Error("invalid_auth");
                if (known.Revoked) return Error("token_revoked");

                JsonObject args;
                if (contentType != null && contentType.StartsWith("application/json", StringComparison.OrdinalIgnoreCase) && !string.IsNullOrWhiteSpace(body))
                {
                    try
                    {
                        args = JsonNode.Parse(body) as JsonObject ?? throw new JsonException();
                    }
                    catch (JsonException)
                    {
                        return Error("invalid_json");
                    }
                }
                else if (contentType != null && contentType.StartsWith("application/x-www-form-urlencoded", StringComparison.OrdinalIgnoreCase) && !string.IsNullOrEmpty(body))
                {
                    args = ParseForm(body);
                }
                else
                {
                    args = new JsonObject();
                }

                return method switch
                {
                    "auth.test" => AuthTest(),
                    "conversations.open" => OpenConversation(known, args),
                    "chat.postMessage" => PostMessage(known, args),
                    "users.lookupByEmail" => LookupByEmail(known, args),
                    _ => Error("unknown_method", 404),
                };
            }
        }

        MockResponse AuthTest() => Ok(new JsonObject
        {
            ["url"] = "https://mock-workspace.example.invalid/",
            ["team"] = _data.TeamName,
            ["user"] = _data.Users.FirstOrDefault(e => e.Id == _data.BotUserId)?.Name ?? "bot",
            ["team_id"] = _data.TeamId,
            ["user_id"] = _data.BotUserId,
            ["bot_id"] = _data.BotId,
            ["is_enterprise_install"] = false,
        });

        MockResponse OpenConversation(MockToken token, JsonObject args)
        {
            if (!token.Scopes.Contains("im:write")) return MissingScope("im:write", token);
            var users = (GetString(args, "users") ?? string.Empty).Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            if (users.Length == 0) return Error("users_list_not_supplied");
            foreach (var id in users)
            {
                var user = _data.Users.FirstOrDefault(e => e.Id == id);
                if (user == null) return Error("user_not_found");
                if (user.Deleted) return Error("user_disabled");
                if (user.IsBot) return Error("cannot_dm_bot");
            }

            string channel;
            if (users.Length == 1)
            {
                if (!_directChannels.TryGetValue(users[0], out channel!))
                {
                    channel = NewChannelId('D');
                    _directChannels[users[0]] = channel;
                    _channelRecipients[channel] = users[0];
                }
            }
            else
            {
                //複数の利用者を渡すと、1 人ずつの DM ではなく、その顔ぶれのグループの DM になる
                var key = string.Join(",", users.Distinct(StringComparer.Ordinal).OrderBy(e => e, StringComparer.Ordinal));
                if (!_groupChannels.TryGetValue(key, out channel!))
                {
                    channel = NewChannelId('G');
                    _groupChannels[key] = channel;
                    _channelRecipients[channel] = string.Empty;
                }
            }
            return Ok(new JsonObject { ["channel"] = new JsonObject { ["id"] = channel } });
        }

        MockResponse PostMessage(MockToken token, JsonObject args)
        {
            if (!token.Scopes.Contains("chat:write")) return MissingScope("chat:write", token);
            var channel = GetString(args, "channel");
            if (string.IsNullOrEmpty(channel) || !_channelRecipients.TryGetValue(channel, out var recipient)) return Error("channel_not_found");
            var text = GetString(args, "text");
            if (string.IsNullOrWhiteSpace(text)) return Error("no_text");
            if (MaxMessageLength < text.Length) return Error("msg_too_long");

            var now = Now();
            if (PerChannelRateLimit && _lastPostTimes.TryGetValue(channel, out var last) && now - last < TimeSpan.FromSeconds(1))
            {
                var limited = Error("ratelimited", 429);
                limited.Headers["Retry-After"] = "1";
                return limited;
            }
            _lastPostTimes[channel] = now;

            var ts = NewTs(now);
            _messages.Add(new MockPostedMessage
            {
                Channel = channel,
                Recipient = recipient,
                Text = text,
                Mrkdwn = GetBool(args, "mrkdwn"),
                UnfurlLinks = GetBool(args, "unfurl_links"),
                UnfurlMedia = GetBool(args, "unfurl_media"),
                Ts = ts,
            });

            //投稿は受け付けた (記録した) うえで、応答を返さずに切る
            var after = TakeFault(FaultTiming.AfterPost, "chat.postMessage");
            if (after != null) return FaultResponse(after);

            return Ok(new JsonObject
            {
                ["channel"] = channel,
                ["ts"] = ts,
                ["message"] = new JsonObject
                {
                    ["type"] = "message",
                    ["text"] = text,
                    ["user"] = _data.BotUserId,
                    ["bot_id"] = _data.BotId,
                    ["ts"] = ts,
                },
            });
        }

        MockResponse LookupByEmail(MockToken token, JsonObject args)
        {
            if (!token.Scopes.Contains("users:read.email")) return MissingScope("users:read.email", token);
            var email = GetString(args, "email");
            if (string.IsNullOrWhiteSpace(email)) return Error("invalid_arguments");
            //無効になった人・ボットは引けない (メールアドレスは大文字・小文字を区別しない)
            var user = _data.Users.FirstOrDefault(e => !e.Deleted && !e.IsBot && !string.IsNullOrEmpty(e.Email) && string.Equals(e.Email, email.Trim(), StringComparison.OrdinalIgnoreCase));
            if (user == null) return Error("users_not_found");
            return Ok(new JsonObject
            {
                ["user"] = new JsonObject
                {
                    ["id"] = user.Id,
                    ["team_id"] = _data.TeamId,
                    ["name"] = user.Name,
                    ["real_name"] = user.RealName,
                    ["deleted"] = false,
                    ["is_bot"] = false,
                    ["profile"] = new JsonObject { ["real_name"] = user.RealName, ["email"] = user.Email },
                },
            });
        }

        //form の本文 (a=1&b=2) を引数にする (同じ名前が 2 つあれば後のもの)
        static JsonObject ParseForm(string body)
        {
            var args = new JsonObject();
            foreach (var pair in body.Split('&', StringSplitOptions.RemoveEmptyEntries))
            {
                var index = pair.IndexOf('=');
                var name = Uri.UnescapeDataString((index < 0 ? pair : pair[..index]).Replace('+', ' '));
                var value = index < 0 ? string.Empty : Uri.UnescapeDataString(pair[(index + 1)..].Replace('+', ' '));
                args[name] = value;
            }
            return args;
        }

        string NewChannelId(char prefix) => prefix + "0MOCK" + (++_channelNumber).ToString("D5", CultureInfo.InvariantCulture);

        //一意で増える ts (UNIX 時刻の秒 + 小数点以下 6 桁の文字)
        string NewTs(DateTimeOffset now)
        {
            var micro = now.ToUnixTimeMilliseconds() * 1000;
            if (micro <= _lastTsMicroseconds) micro = _lastTsMicroseconds + 1;
            _lastTsMicroseconds = micro;
            return (micro / 1_000_000).ToString(CultureInfo.InvariantCulture) + "." + (micro % 1_000_000).ToString("D6", CultureInfo.InvariantCulture);
        }

        static string? GetString(JsonObject args, string name)
            => args.TryGetPropertyValue(name, out var value) && value is JsonValue v && v.TryGetValue<string>(out var text) ? text : null;

        static bool? GetBool(JsonObject args, string name)
            => args.TryGetPropertyValue(name, out var value) && value is JsonValue v && v.TryGetValue<bool>(out var flag) ? flag : null;

        static MockResponse Ok(JsonObject body)
        {
            var json = new JsonObject { ["ok"] = true };
            foreach (var property in body.ToList())
            {
                body.Remove(property.Key);
                json[property.Key] = property.Value;
            }
            return new MockResponse { Body = json.ToJsonString(ResponseJsonOptions) };
        }

        static MockResponse Error(string error, int status = 200)
            => new() { Status = status, Body = new JsonObject { ["ok"] = false, ["error"] = error }.ToJsonString(ResponseJsonOptions) };

        static MockResponse MissingScope(string needed, MockToken token)
            => new() { Body = new JsonObject { ["ok"] = false, ["error"] = "missing_scope", ["needed"] = needed, ["provided"] = string.Join(",", token.Scopes) }.ToJsonString(ResponseJsonOptions) };

        /// <summary>投稿されたメッセージの JSON (GET /mock/messages の応答)。</summary>
        public string MessagesJson()
        {
            var array = new JsonArray(Messages.Select(e => (JsonNode)new JsonObject
            {
                ["channel"] = e.Channel,
                ["recipient"] = e.Recipient,
                ["text"] = e.Text,
                ["mrkdwn"] = e.Mrkdwn,
                ["unfurl_links"] = e.UnfurlLinks,
                ["unfurl_media"] = e.UnfurlMedia,
                ["ts"] = e.Ts,
            }).ToArray());
            return array.ToJsonString(new JsonSerializerOptions(ResponseJsonOptions) { WriteIndented = true });
        }
    }
}
