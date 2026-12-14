namespace LowCodeApp.Server.SlackNotifications
{
    /// <summary>
    /// appsettings の Slack セクション (タスクの担当者への DM)。ApiUrl・ExpectedTeamId・AppOrigin・BotToken のどれかが空なら送らない (アプリはそのまま動く)。
    /// BotToken は appsettings に書かず、環境変数 Slack__BotToken で渡す。
    /// </summary>
    public class SlackSettings
    {
        /// <summary>Slack のボットのトークン (環境変数 Slack__BotToken)。</summary>
        public string BotToken { get; set; } = string.Empty;
        /// <summary>送ってよいワークスペースの ID (T で始まる。Enterprise Grid の組織全体なら E で始まる)。</summary>
        public string ExpectedTeamId { get; set; } = string.Empty;
        /// <summary>Slack の Web API の URL (実物は https://slack.com/api/。モックなら http://localhost:5089/api/)。</summary>
        public string ApiUrl { get; set; } = string.Empty;
        /// <summary>DM に載せるリンクのアプリの URL (https://app.example.com のようにパスを付けない。手元で動かすときだけ http://localhost も使える)。</summary>
        public string AppOrigin { get; set; } = string.Empty;
        /// <summary>担当者の SlackメンバーID が空のとき、メールアドレスで Slack のメンバー ID を引いて送る (ボットのスコープ users:read.email が要る)。引いた ID は DB に書き戻さない。</summary>
        public bool LookupByEmail { get; set; }
    }
}
