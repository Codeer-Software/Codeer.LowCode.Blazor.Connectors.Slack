namespace Slack.Mock
{
    /// <summary>mock-data.json の形 (ワークスペース 1 つ)。</summary>
    public sealed class MockSlackData
    {
        public string TeamId { get; set; } = string.Empty;
        public string TeamName { get; set; } = string.Empty;
        public string BotUserId { get; set; } = string.Empty;
        public string BotId { get; set; } = string.Empty;
        public List<MockToken> Tokens { get; set; } = new();
        public List<MockUser> Users { get; set; } = new();
    }

    /// <summary>ボットのトークン 1 つとそのスコープ。</summary>
    public sealed class MockToken
    {
        public string Token { get; set; } = string.Empty;
        public List<string> Scopes { get; set; } = new();
        /// <summary>取り消し済み (token_revoked を返す)。</summary>
        public bool Revoked { get; set; }
    }

    /// <summary>ワークスペースの利用者 1 人。</summary>
    public sealed class MockUser
    {
        public string Id { get; set; } = string.Empty;
        public string Name { get; set; } = string.Empty;
        public string RealName { get; set; } = string.Empty;
        /// <summary>メールアドレス (users.lookupByEmail で引く。無ければ引けない)。</summary>
        public string Email { get; set; } = string.Empty;
        /// <summary>無効にされた利用者 (DM を開けない)。</summary>
        public bool Deleted { get; set; }
        /// <summary>ボット (DM を開けない)。</summary>
        public bool IsBot { get; set; }
    }

    /// <summary>投稿されたメッセージ 1 つ。</summary>
    public sealed class MockPostedMessage
    {
        public string Channel { get; init; } = string.Empty;
        /// <summary>DM の相手の利用者 (グループの DM なら空)。</summary>
        public string Recipient { get; init; } = string.Empty;
        public string Text { get; init; } = string.Empty;
        public bool? Mrkdwn { get; init; }
        public bool? UnfurlLinks { get; init; }
        public bool? UnfurlMedia { get; init; }
        public string Ts { get; init; } = string.Empty;
    }

    /// <summary>モックの応答 1 つ。</summary>
    public sealed class MockResponse
    {
        public int Status { get; init; } = 200;
        /// <summary>本文 (JSON。ContentType を変えればそれ以外も)。</summary>
        public string Body { get; init; } = string.Empty;
        public string ContentType { get; init; } = "application/json";
        public Dictionary<string, string> Headers { get; } = new(StringComparer.OrdinalIgnoreCase);
        /// <summary>応答を返さずに接続を切る。</summary>
        public bool Abort { get; init; }
    }
}
