namespace Codeer.LowCode.Blazor.Connectors.Slack.Server
{
    /// <summary>
    /// Slack との連携の失敗。外に出るのは <see cref="SlackNotifier"/> を作るときの設定の誤り (<see cref="SlackErrorKind.NotSupported"/>) だけ
    /// (送信の失敗は例外にせず <see cref="SlackNotificationResult"/> で返る)。メッセージにトークン・接続先のホスト名は入らない。
    /// </summary>
    public class SlackException : Exception
    {
        public SlackErrorKind Kind { get; }

        /// <summary>Slack の応答の error (読めたとき)。</summary>
        internal string? ErrorCode { get; }

        /// <summary>最後の応答が 429 だったときの、Slack が待てと言った時間 (無ければ null)。</summary>
        internal TimeSpan? RetryAfter { get; }

        internal SlackException(string message, SlackErrorKind kind = SlackErrorKind.NotSupported, string? errorCode = null, TimeSpan? retryAfter = null, Exception? innerException = null)
            : base(message, innerException)
        {
            Kind = kind;
            ErrorCode = errorCode;
            RetryAfter = retryAfter;
        }
    }
}
