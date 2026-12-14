namespace Codeer.LowCode.Blazor.Connectors.Slack.Server
{
    /// <summary>通知の送信の結果の種類。</summary>
    public enum SlackNotificationStatus
    {
        /// <summary>Slack が投稿を受け付けた (利用者が読んだこと・端末に出たことまでは分からない)。</summary>
        Sent,
        /// <summary>送れなかった (投稿は受け付けられていない)。</summary>
        Failed,
        /// <summary>投稿を送ったが応答を受け取れなかった。受け付けられたかどうかは分からない (DM を見て確かめる。自動で送り直さない)。</summary>
        Unknown,
    }
}
