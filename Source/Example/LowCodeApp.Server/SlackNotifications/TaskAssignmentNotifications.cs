using Codeer.LowCode.Blazor.Connectors.Slack.Server;
using System.Threading.Channels;

namespace LowCodeApp.Server.SlackNotifications
{
    /// <summary>
    /// タスクの担当者になった人の Slack の DM に知らせる仕組みの入口 (プロセスに 1 つ)。
    /// 設定が揃っていれば <see cref="Initialize"/> が SlackNotifier を 1 つ作る。揃っていなければ送らない (アプリはそのまま動く)。
    /// 送る分は列 (Channel) に入れ、<see cref="TaskAssignmentNotificationService"/> が応答の後で 1 件ずつ送る
    /// (SlackNotifier.SendAsync は Slack の障害時に分の単位で掛かることがあるので、画面の要求の中では待たない)。
    /// </summary>
    public static class TaskAssignmentNotifications
    {
        static readonly Channel<TaskAssignment> _queue = Channel.CreateUnbounded<TaskAssignment>(new UnboundedChannelOptions { SingleReader = true });
        static ILogger _logger = Microsoft.Extensions.Logging.Abstractions.NullLogger.Instance;

        public static SlackSettings Settings { get; private set; } = new();
        public static SlackNotifier? Notifier { get; private set; }
        public static bool IsEnabled => Notifier != null;
        internal static ChannelReader<TaskAssignment> Queue => _queue.Reader;

        /// <summary>設定を読んで SlackNotifier を作る (Program.cs で 1 回)。設定が足りない・誤っているときは送らない設定にしてログに出す。</summary>
        public static void Initialize(SlackSettings settings, ILoggerFactory loggerFactory)
        {
            _logger = loggerFactory.CreateLogger("SlackNotification");
            Settings = settings;
            Notifier = null;
            if (string.IsNullOrWhiteSpace(settings.BotToken) || string.IsNullOrWhiteSpace(settings.ExpectedTeamId) || string.IsNullOrWhiteSpace(settings.ApiUrl) || string.IsNullOrWhiteSpace(settings.AppOrigin))
            {
                _logger.LogInformation("Slack notification is off: set Slack:ApiUrl, Slack:ExpectedTeamId, Slack:AppOrigin and the environment variable Slack__BotToken to turn it on.");
                return;
            }
            if (!Uri.TryCreate(settings.AppOrigin, UriKind.Absolute, out var origin) || !(origin.Scheme == Uri.UriSchemeHttps || (origin.Scheme == Uri.UriSchemeHttp && origin.IsLoopback)))
            {
                _logger.LogWarning("Slack notification is off: Slack:AppOrigin must be an absolute https URL (http is allowed only for localhost).");
                return;
            }
            try
            {
                Notifier = new SlackNotifier(new SlackNotificationSettings { BotToken = settings.BotToken, ExpectedTeamId = settings.ExpectedTeamId, ApiUrl = settings.ApiUrl });
                _logger.LogInformation("Slack notification is on (look up by email: {LookupByEmail}).", settings.LookupByEmail);
            }
            catch (SlackException e)
            {
                //設定の誤り (トークン・ワークスペースの ID・URL の形)。文言にトークンは入らない
                _logger.LogWarning("Slack notification is off: {Message}", e.Message);
            }
        }

        internal static void Enqueue(TaskAssignment item)
        {
            if (!_queue.Writer.TryWrite(item)) _logger.LogWarning("Slack notification: task {TaskId} was not queued.", item.TaskId);
        }

        /// <summary>送るかどうかの結果をログに出す (SeleniumTest がこの行で送り終わりを待つ)。レコードの値・メールアドレス・本文は出さない。</summary>
        internal static void LogOutcome(TaskAssignment item, string outcome, string detail)
        {
            if (outcome is "Failed" or "Unknown") _logger.LogWarning("Slack notification: task {TaskId} {Outcome} ({Detail})", item.TaskId, outcome, detail);
            else _logger.LogInformation("Slack notification: task {TaskId} {Outcome} ({Detail})", item.TaskId, outcome, detail);
        }

        internal static void LogInterceptorError(Exception e)
            => _logger.LogError(e, "Slack notification: failed to read the assignee while saving (the save itself is not affected).");

        internal static void LogProcessError(TaskAssignment item, Exception e)
            => _logger.LogError(e, "Slack notification: task {TaskId} Failed (exception)", item.TaskId);
    }
}
