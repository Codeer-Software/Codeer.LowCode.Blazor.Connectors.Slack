namespace Codeer.LowCode.Blazor.Connectors.Slack.Server
{
    /// <summary>メールアドレスからメンバー ID を引いた結果 (<see cref="SlackNotifier.LookupUserIdByEmailAsync"/>)。</summary>
    public class SlackUserLookupResult
    {
        public SlackUserLookupStatus Status { get; init; }

        /// <summary>引けたメンバー ID (<see cref="SlackUserLookupStatus.Found"/> のときだけ)。</summary>
        public string? UserId { get; init; }

        /// <summary>失敗の分類 (<see cref="SlackUserLookupStatus.Failed"/> のときだけ)。</summary>
        public SlackErrorKind? ErrorKind { get; init; }

        /// <summary>Slack が返した error (users_not_found・missing_scope など)。無ければ null。</summary>
        public string? ErrorCode { get; init; }

        /// <summary>失敗の説明 (英語。管理者向け。利用者の画面には出さない)。メールアドレスは入れない。</summary>
        public string Message { get; init; } = string.Empty;

        /// <summary>回数の上限で断られたときに Slack が示した待ち時間。</summary>
        public TimeSpan? RetryAfter { get; init; }
    }
}
