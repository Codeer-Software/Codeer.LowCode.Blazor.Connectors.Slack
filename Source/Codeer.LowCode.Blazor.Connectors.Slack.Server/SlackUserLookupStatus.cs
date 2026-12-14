namespace Codeer.LowCode.Blazor.Connectors.Slack.Server
{
    /// <summary>メールアドレスからメンバー ID を引いた結果の種類。</summary>
    public enum SlackUserLookupStatus
    {
        /// <summary>引けた。</summary>
        Found,
        /// <summary>そのメールアドレスの人はワークスペースにいない (無効になった人・ボットを含む)。失敗ではない。</summary>
        NotFound,
        /// <summary>引けなかった (設定・権限・通信の失敗など)。いるかいないかは分からない。</summary>
        Failed,
    }
}
