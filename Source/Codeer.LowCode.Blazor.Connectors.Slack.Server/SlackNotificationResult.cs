namespace Codeer.LowCode.Blazor.Connectors.Slack.Server
{
    /// <summary>通知の送信の結果 (<see cref="SlackNotifier.SendAsync"/>)。</summary>
    public class SlackNotificationResult
    {
        public SlackNotificationStatus Status { get; init; }

        /// <summary>失敗の種類 (Sent のときは null)。</summary>
        public SlackErrorKind? ErrorKind { get; init; }

        /// <summary>Slack の応答の error (missing_scope・user_not_found など。Slack のエラーでない失敗・Sent のときは null)。</summary>
        public string? ErrorCode { get; init; }

        /// <summary>失敗の理由 (ログ用・英語。トークン・接続先のホスト名は入らない)。</summary>
        public string Message { get; init; } = string.Empty;

        /// <summary>投稿した DM のチャンネルの ID (Sent のとき)。Slack が返した文字のまま。</summary>
        public string? Channel { get; init; }

        /// <summary>
        /// 投稿したメッセージの ts (Sent のとき)。Slack が返した文字のまま (小数点を含むが数値に直さない。直すと桁が落ちてメッセージを指せなくなる)。
        /// <see cref="Channel"/> と組でメッセージを指す。
        /// </summary>
        public string? Ts { get; init; }

        /// <summary>最後の応答が 429 (回数の上限) で終わったときの、Slack が待てと言った時間 (無ければ null)。この時間より後に送り直す。</summary>
        public TimeSpan? RetryAfter { get; init; }
    }
}
