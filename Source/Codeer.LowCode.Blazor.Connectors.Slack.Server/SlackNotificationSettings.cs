using System.Text.RegularExpressions;

namespace Codeer.LowCode.Blazor.Connectors.Slack.Server
{
    /// <summary>
    /// Slack に通知を送る設定 (ワークスペース 1 つ・Slack アプリ 1 つ)。ホストが自分の設定から作って <see cref="SlackNotifier"/> に渡す。
    /// </summary>
    public class SlackNotificationSettings
    {
        internal const string DefaultApiUrl = "https://slack.com/api/";

        static readonly Regex TeamIdPattern = new(@"^[TE][A-Z0-9]+\z", RegexOptions.CultureInvariant);

        /// <summary>Slack アプリの Bot User OAuth Token (スコープ chat:write と im:write)。シークレットなので、デザインのファイルやリポジトリに入れない。</summary>
        public string BotToken { get; set; } = string.Empty;

        /// <summary>
        /// 送り先のワークスペースの ID (T で始まる。Enterprise Grid の組織全体に入れたアプリは E で始まる組織の ID も書ける)。
        /// 最初の送信でトークンのワークスペースと突き合わせ、違えば何も投稿しない (別のワークスペースのトークンを書き間違えたときに、別の人へ送らないため)。
        /// </summary>
        public string ExpectedTeamId { get; set; } = string.Empty;

        /// <summary>Slack の Web API の URL (既定 https://slack.com/api/)。変えるのはモックを相手にするときだけ。https (http はこのマシン自身 (ループバック) だけ)。</summary>
        public string ApiUrl { get; set; } = DefaultApiUrl;

        /// <summary>1 回の要求のタイムアウト (秒)。</summary>
        public int TimeoutSeconds { get; set; } = 100;

        /// <summary>書き方を確かめて、要求の宛先の元 (末尾が / の URL) を返す。誤りは SlackException。値そのもの (トークン・ホスト名) は文言に入れない。</summary>
        internal Uri Validate()
        {
            const string owner = "Slack notification settings";
            if (string.IsNullOrWhiteSpace(BotToken))
                throw new SlackException($"{owner}: {nameof(BotToken)} is required (the Bot User OAuth Token of the Slack app).");
            if (BotToken.Any(c => char.IsWhiteSpace(c) || char.IsControl(c) || c > '~'))
                throw new SlackException($"{owner}: {nameof(BotToken)} contains characters that cannot be sent (spaces, line breaks or non-ASCII characters).");
            if (!TeamIdPattern.IsMatch(ExpectedTeamId ?? string.Empty))
                throw new SlackException($"{owner}: {nameof(ExpectedTeamId)} is required (the ID of the Slack workspace, such as T0123ABCD).");
            if (!Uri.TryCreate(ApiUrl, UriKind.Absolute, out var api) || !string.IsNullOrEmpty(api.Query) || !string.IsNullOrEmpty(api.Fragment) || !string.IsNullOrEmpty(api.UserInfo) ||
                !(api.Scheme == Uri.UriSchemeHttps || (api.Scheme == Uri.UriSchemeHttp && api.IsLoopback)))
                throw new SlackException($"{owner}: {nameof(ApiUrl)} must be an absolute https URL without a query (http is allowed only for this machine (loopback)).");
            if (TimeoutSeconds <= 0 || int.MaxValue / 1000 < TimeoutSeconds)
                throw new SlackException($"{owner}: {nameof(TimeoutSeconds)} must be between 1 and {int.MaxValue / 1000}.");
            return api.AbsoluteUri.EndsWith('/') ? api : new Uri(api.AbsoluteUri + "/");
        }
    }
}
