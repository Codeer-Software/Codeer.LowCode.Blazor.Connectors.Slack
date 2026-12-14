namespace Codeer.LowCode.Blazor.Connectors.Slack.Server
{
    /// <summary>Slack との連携の失敗の種類。</summary>
    public enum SlackErrorKind
    {
        /// <summary>設定の誤り (<see cref="SlackNotificationSettings"/> の値が使えない)。</summary>
        NotSupported,
        /// <summary>トークンが無効 (invalid_auth・not_authed・token_revoked・token_expired・account_inactive)。トークンを設定し直す。</summary>
        Authentication,
        /// <summary>権限が無い (missing_scope など)。Slack アプリのスコープを足して、ワークスペースに入れ直す。</summary>
        Forbidden,
        /// <summary>トークンのワークスペースが <see cref="SlackNotificationSettings.ExpectedTeamId"/> と違う。何も投稿していない。</summary>
        WorkspaceMismatch,
        /// <summary>宛先に送れない (利用者が無い・無効・ボット・DM が無い・アーカイブ済み)。</summary>
        RecipientNotFound,
        /// <summary>要求の誤り (入力の検証・Slack が受け付けなかった要求)。</summary>
        InvalidRequest,
        /// <summary>Slack 側・通信の障害 (429・5xx・つながらない)。投稿はしていない。</summary>
        ServiceUnavailable,
        /// <summary>投稿を送ったあと結果を受け取れなかった。Slack が受け付けたかどうかは分からない。</summary>
        WriteResultUnknown,
        /// <summary>上のどれにも当たらない応答。</summary>
        Unknown,
    }
}
