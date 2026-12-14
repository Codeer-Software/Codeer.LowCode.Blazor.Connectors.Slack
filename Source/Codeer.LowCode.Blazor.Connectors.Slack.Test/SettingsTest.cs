using Codeer.LowCode.Blazor.Connectors.Slack.Server;
using Codeer.LowCode.Blazor.Connectors.Slack.Test.Harness;

namespace Codeer.LowCode.Blazor.Connectors.Slack.Test
{
    /// <summary>設定の検証 (作るときに例外)。</summary>
    public class SettingsTest
    {
        const string Token = "fake-bot-token-for-tests";

        static SlackNotificationSettings Settings(Action<SlackNotificationSettings>? edit = null)
        {
            var settings = new SlackNotificationSettings { BotToken = Token, ExpectedTeamId = "T0FAKE001" };
            edit?.Invoke(settings);
            return settings;
        }

        static SlackException Throws(Action<SlackNotificationSettings> edit)
        {
            var e = Assert.Throws<SlackException>(() => new SlackNotifier(Settings(edit)))!;
            Assert.That(e.Kind, Is.EqualTo(SlackErrorKind.NotSupported));
            return e;
        }

        [Test]
        public void 既定値()
        {
            var settings = new SlackNotificationSettings();
            Assert.That((settings.ApiUrl, settings.TimeoutSeconds), Is.EqualTo(("https://slack.com/api/", 100)));
            Assert.DoesNotThrow(() => new SlackNotifier(Settings()));
        }

        [Test]
        public void 設定が無ければ例外()
        {
            var e = Assert.Throws<SlackException>(() => new SlackNotifier(null!))!;
            Assert.That(e.Kind, Is.EqualTo(SlackErrorKind.NotSupported));
        }

        [TestCase("")]
        [TestCase("   ")]
        [TestCase("fake token")]
        [TestCase("fake-token\r\nX-Injected: 1")]
        [TestCase("fake-token-あ")]
        public void トークンが無い_送れない文字なら例外で文言にトークンを出さない(string token)
        {
            var e = Throws(s => s.BotToken = token);
            Assert.That(e.Message, Does.Contain("BotToken"));
            if (!string.IsNullOrWhiteSpace(token)) Assert.That(e.Message, Does.Not.Contain(token));
        }

        [TestCase("")]
        [TestCase("t0fake001")]
        [TestCase("C0FAKE001")]
        [TestCase("T")]
        [TestCase("T0-FAKE")]
        [TestCase(" T0FAKE001")]
        [TestCase("T0FAKE001\n")]
        public void ワークスペースのIDが誤っていれば例外(string teamId)
        {
            var e = Throws(s => s.ExpectedTeamId = teamId);
            Assert.That(e.Message, Does.Contain("ExpectedTeamId"));
        }

        [TestCase("T0FAKE001")]
        [TestCase("E0FAKE001")]
        public void ワークスペースのIDはTかEで始まる(string teamId)
        {
            Assert.DoesNotThrow(() => new SlackNotifier(Settings(s => s.ExpectedTeamId = teamId)));
        }

        [TestCase("")]
        [TestCase("api/")]
        [TestCase("http://slack-api.example.test/api/")]
        [TestCase("ftp://slack-api.example.test/api/")]
        [TestCase("https://slack-api.example.test/api/?x=1")]
        [TestCase("https://slack-api.example.test/api/#x")]
        [TestCase("https://user:pass@slack-api.example.test/api/")]
        public void APIのURLが誤っていれば例外で文言にホスト名を出さない(string url)
        {
            var e = Throws(s => s.ApiUrl = url);
            Assert.That(e.Message, Does.Contain("ApiUrl").And.Not.Contain("slack-api.example.test"));
        }

        [TestCase("http://localhost:5089/api/", "http://localhost:5089/api/auth.test")]
        [TestCase("http://127.0.0.1/api", "http://127.0.0.1/api/auth.test")]
        [TestCase("https://slack-api.example.test/x/api", "https://slack-api.example.test/x/api/auth.test")]
        public async Task APIのURLはhttpsかこのマシンのhttpで末尾のスラッシュは補う(string url, string expected)
        {
            using var fake = new FakeSlack();
            var notifier = new SlackNotifier(Settings(s => { s.ApiUrl = url; s.ExpectedTeamId = fake.TeamId; }), fake);

            await notifier.SendAsync(new SlackDirectMessage { RecipientUserId = "U0TEST001", Text = "test" });

            Assert.That(fake.Requests.First().Url, Is.EqualTo(expected));
        }

        [TestCase(0)]
        [TestCase(-1)]
        [TestCase(int.MaxValue / 1000 + 1)]
        public void タイムアウトが範囲の外なら例外(int seconds)
        {
            var e = Throws(s => s.TimeoutSeconds = seconds);
            Assert.That(e.Message, Does.Contain("TimeoutSeconds"));
        }

        [TestCase(1)]
        [TestCase(int.MaxValue / 1000)]
        public void タイムアウトの範囲の端(int seconds)
        {
            Assert.DoesNotThrow(() => new SlackNotifier(Settings(s => s.TimeoutSeconds = seconds)));
        }
    }
}
