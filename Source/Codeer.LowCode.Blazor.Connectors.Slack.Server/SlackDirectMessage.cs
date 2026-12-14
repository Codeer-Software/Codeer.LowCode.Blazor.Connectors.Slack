namespace Codeer.LowCode.Blazor.Connectors.Slack.Server
{
    /// <summary>Slack の利用者 1 人の DM (ボットとの 1 対 1 の会話) に送るメッセージ 1 つ。</summary>
    public class SlackDirectMessage
    {
        /// <summary>
        /// 宛先の利用者の Slack のメンバー ID (U か W で始まる英大文字と数字。プロフィールの「メンバー ID をコピー」で分かる)。
        /// 1 人だけ (カンマで区切って複数を書くと別の会話 (グループの DM) になるので受け付けない)。
        /// </summary>
        public string RecipientUserId { get; set; } = string.Empty;

        /// <summary>
        /// 本文 (プレーンテキスト。4,000 文字まで)。&amp; &lt; &gt; は送る前にエスケープするので、Slack の特殊な書き方 (&lt;!channel&gt;・&lt;@U…&gt; など) は効かずに文字のまま出る。
        /// 利用者の端末の通知にも出るので、業務のデータを入れるかはアプリが決める。
        /// </summary>
        public string Text { get; set; } = string.Empty;

        /// <summary>
        /// 本文の後に改行して足すリンク (任意)。絶対 URL で https (http はこのマシン自身 (ループバック) だけ)。&lt; &gt; | 空白を含む URL は受け付けない。
        /// リンクの先では、いつもどおりログインと権限を確かめる (通知を受け取ったことを権限の代わりにしない)。
        /// </summary>
        public string? LinkUrl { get; set; }
    }
}
