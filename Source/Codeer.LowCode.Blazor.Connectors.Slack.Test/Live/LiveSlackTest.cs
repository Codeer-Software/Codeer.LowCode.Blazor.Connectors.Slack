using Codeer.LowCode.Blazor.Connectors.Slack.Server;

namespace Codeer.LowCode.Blazor.Connectors.Slack.Test.Live
{
    /// <summary>
    /// 実物の Slack に 1 通送る。環境変数 SlackTest__BotToken・SlackTest__ExpectedTeamId・SlackTest__UserId が無ければ飛ばす。
    /// 流すたびに宛先の利用者の DM に 1 通届く。値 (トークン・ID) はテストの出力に出さない。
    /// </summary>
    public class LiveSlackTest
    {
        static string? Env(string name) => Environment.GetEnvironmentVariable("SlackTest__" + name);

        [Test]
        public async Task 実物のDMに一通送る()
        {
            var token = Env("BotToken");
            var teamId = Env("ExpectedTeamId");
            var userId = Env("UserId");
            if (string.IsNullOrWhiteSpace(token) || string.IsNullOrWhiteSpace(teamId) || string.IsNullOrWhiteSpace(userId))
                Assert.Ignore("Set SlackTest__BotToken, SlackTest__ExpectedTeamId and SlackTest__UserId to send a message to a real Slack workspace.");

            var notifier = new SlackNotifier(new SlackNotificationSettings { BotToken = token!, ExpectedTeamId = teamId! });

            var result = await notifier.SendAsync(new SlackDirectMessage
            {
                RecipientUserId = userId!,
                Text = $"Elaphos の Slack 通知のテスト ({DateTimeOffset.Now:yyyy-MM-dd HH:mm:ss})。<!channel> & <@{userId}> は文字のまま出るはず",
                LinkUrl = "https://github.com/Codeer-Software/Codeer.LowCode.Blazor.Connectors.Slack?a=1&b=2",
            });

            //結果の値は出さない (Message は Slack の error だけで、トークン・ID は入らない)
            Assert.That(result.Status, Is.EqualTo(SlackNotificationStatus.Sent), result.ErrorKind + " " + result.ErrorCode);
            Assert.That(result.Ts, Does.Match(@"^[0-9]+\.[0-9]+$"));
            Assert.That(result.Channel, Is.Not.Empty);
        }
    }
}
