using Codeer.LowCode.Blazor.Connectors.Slack.Server;
using Codeer.LowCode.Blazor.Connectors.Slack.Test.Harness;
using System.Text;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace Codeer.LowCode.Blazor.Connectors.Slack.Test
{
    /// <summary>モック (Slack.Mock) を相手にした、本物の SlackNotifier の通しのテスト。</summary>
    public class MockSlackTest
    {
        MockHarness _h = null!;

        [SetUp]
        public async Task SetUp() => _h = await MockHarness.StartAsync();

        [TearDown]
        public async Task TearDown() => await _h.DisposeAsync();

        static SlackDirectMessage Message(string recipient, string text = "点検記録 #12 であなたがメンションされました", string? link = null)
            => new() { RecipientUserId = recipient, Text = text, LinkUrl = link };

        static void AssertResult(SlackNotificationResult result, SlackNotificationStatus status, SlackErrorKind? kind)
            => Assert.That((result.Status, result.ErrorKind), Is.EqualTo((status, kind)), result.Message);

        [Test]
        public async Task 一通届く()
        {
            var notifier = _h.CreateNotifier();

            var result = await notifier.SendAsync(Message(MockHarness.Yamada, "<!channel> R&D", "https://app.example.com/Inspection/12?a=1&b=2"));

            AssertResult(result, SlackNotificationStatus.Sent, null);
            var message = _h.Mock.Messages.Single();
            Assert.That(message.Recipient, Is.EqualTo(MockHarness.Yamada));
            Assert.That(message.Text, Is.EqualTo("&lt;!channel&gt; R&amp;D\n<https://app.example.com/Inspection/12?a=1&amp;b=2>"));
            Assert.That((message.Mrkdwn, message.UnfurlLinks, message.UnfurlMedia), Is.EqualTo(((bool?)false, (bool?)false, (bool?)false)));
            //ts は文字のまま一致する (小数点以下 6 桁)
            Assert.That((result.Channel, result.Ts), Is.EqualTo((message.Channel, message.Ts)));
            Assert.That(result.Ts, Does.Match(@"^[0-9]+\.[0-9]{6}$"));
            Assert.That(result.Channel, Does.StartWith("D"));
        }

        [Test]
        public async Task 同じ人に二通でDMは一つ()
        {
            var notifier = _h.CreateNotifier();

            var first = await notifier.SendAsync(Message(MockHarness.Yamada, "1 通目"));
            var second = await notifier.SendAsync(Message(MockHarness.Yamada, "2 通目"));

            Assert.That(new[] { first.Status, second.Status }, Is.All.EqualTo(SlackNotificationStatus.Sent));
            Assert.That(_h.CallCount("conversations.open"), Is.EqualTo(1));
            Assert.That(_h.CallCount("auth.test"), Is.EqualTo(1));
            Assert.That(first.Channel, Is.EqualTo(second.Channel));
            Assert.That(_h.Mock.Messages.Select(e => e.Text), Is.EqualTo(new[] { "1 通目", "2 通目" }));
            Assert.That(decimal.Parse(second.Ts!, System.Globalization.CultureInfo.InvariantCulture), Is.GreaterThan(decimal.Parse(first.Ts!, System.Globalization.CultureInfo.InvariantCulture)));
        }

        [Test]
        public async Task 別の部品から開いても同じ人のDMは同じチャンネル()
        {
            var a = await _h.CreateNotifier().SendAsync(Message(MockHarness.Sato));
            var b = await _h.CreateNotifier().SendAsync(Message(MockHarness.Sato));

            Assert.That(a.Channel, Is.EqualTo(b.Channel));
            Assert.That(_h.CallCount("conversations.open"), Is.EqualTo(2));
        }

        [Test]
        public async Task 宛先ごとの結果()
        {
            var notifier = _h.CreateNotifier();

            var a = await notifier.SendAsync(Message(MockHarness.Yamada));
            var b = await notifier.SendAsync(Message("U0NOTHERE"));
            _h.Mock.RateLimitNext(120, method: "chat.postMessage");
            var c = await notifier.SendAsync(Message(MockHarness.Suzuki));

            AssertResult(a, SlackNotificationStatus.Sent, null);
            AssertResult(b, SlackNotificationStatus.Failed, SlackErrorKind.RecipientNotFound);
            Assert.That(b.ErrorCode, Is.EqualTo("user_not_found"));
            AssertResult(c, SlackNotificationStatus.Failed, SlackErrorKind.ServiceUnavailable);
            Assert.That(c.RetryAfter, Is.EqualTo(TimeSpan.FromSeconds(120)));
            Assert.That(_h.Delays, Is.Empty);
            Assert.That(_h.Mock.Messages.Select(e => e.Recipient), Is.EqualTo(new[] { MockHarness.Yamada }));
        }

        [TestCase(MockHarness.Retired, "user_disabled")]
        [TestCase(MockHarness.Bot, "cannot_dm_bot")]
        public async Task 送れない利用者(string recipient, string error)
        {
            var result = await _h.CreateNotifier().SendAsync(Message(recipient));

            AssertResult(result, SlackNotificationStatus.Failed, SlackErrorKind.RecipientNotFound);
            Assert.That(result.ErrorCode, Is.EqualTo(error));
            Assert.That(_h.Mock.Messages, Is.Empty);
        }

        [Test]
        public async Task 投稿の後に回線が切れたら結果不明で自動では送り直さない()
        {
            var notifier = _h.CreateNotifier();
            _h.Mock.DisconnectAfterPost();

            var result = await notifier.SendAsync(Message(MockHarness.Yamada));

            AssertResult(result, SlackNotificationStatus.Unknown, SlackErrorKind.WriteResultUnknown);
            Assert.That(_h.Mock.Messages, Has.Count.EqualTo(1));
            Assert.That(_h.CallCount("chat.postMessage"), Is.EqualTo(1));
        }

        [Test]
        public async Task ワークスペースが違えば一通も投稿しない()
        {
            var notifier = _h.CreateNotifier(s => s.ExpectedTeamId = "T0OTHER01");

            var result = await notifier.SendAsync(Message(MockHarness.Yamada));

            AssertResult(result, SlackNotificationStatus.Failed, SlackErrorKind.WorkspaceMismatch);
            Assert.That(_h.Mock.Messages, Is.Empty);
            Assert.That(_h.Mock.Calls, Is.EqualTo(new[] { "auth.test" }));
        }

        [Test]
        public async Task トークンが取り消されたら認証の失敗()
        {
            var notifier = _h.CreateNotifier();
            await notifier.SendAsync(Message(MockHarness.Yamada));
            _h.Mock.RevokeToken(MockHarness.Token);

            var result = await notifier.SendAsync(Message(MockHarness.Yamada));

            AssertResult(result, SlackNotificationStatus.Failed, SlackErrorKind.Authentication);
            Assert.That(result.ErrorCode, Is.EqualTo("token_revoked"));
            Assert.That(_h.Mock.Messages, Has.Count.EqualTo(1));
        }

        [Test]
        public async Task 知らないトークンは認証の失敗()
        {
            var result = await _h.CreateNotifier(s => s.BotToken = "mock-unknown-token").SendAsync(Message(MockHarness.Yamada));

            AssertResult(result, SlackNotificationStatus.Failed, SlackErrorKind.Authentication);
            Assert.That(result.ErrorCode, Is.EqualTo("invalid_auth"));
            Assert.That(result.Message, Does.Not.Contain("mock-unknown-token"));
        }

        [Test]
        public async Task スコープが足りなければ権限の失敗で要るスコープが分かる()
        {
            var result = await _h.CreateNotifier(s => s.BotToken = MockHarness.ChatWriteOnlyToken).SendAsync(Message(MockHarness.Yamada));

            AssertResult(result, SlackNotificationStatus.Failed, SlackErrorKind.Forbidden);
            Assert.That(result.ErrorCode, Is.EqualTo("missing_scope"));
            Assert.That(result.Message, Does.Contain("im:write"));
            Assert.That(_h.Mock.Messages, Is.Empty);
        }

        [Test]
        public async Task 並列に20件送ってもワークスペースの確認は1回()
        {
            var notifier = _h.CreateNotifier();
            var recipients = new[] { MockHarness.Yamada, MockHarness.Sato, MockHarness.Suzuki, MockHarness.Tanaka };

            var results = await Task.WhenAll(Enumerable.Range(0, 20).Select(i => Task.Run(() => notifier.SendAsync(Message(recipients[i % recipients.Length], $"{i} 通目")))));

            Assert.That(results.Select(e => e.Status), Is.All.EqualTo(SlackNotificationStatus.Sent));
            Assert.That(_h.CallCount("auth.test"), Is.EqualTo(1));
            Assert.That(_h.Mock.Messages, Has.Count.EqualTo(20));
            Assert.That(results.Select(e => e.Ts).Distinct().Count(), Is.EqualTo(20));
            //宛先ごとの DM は 1 つ (同時に開いても Slack は同じ ID を返す)
            Assert.That(_h.Mock.Messages.GroupBy(e => e.Recipient).Select(g => g.Select(e => e.Channel).Distinct().Count()), Is.All.EqualTo(1));
        }

        [Test]
        public async Task チャンネルごとの制限で絞られたら待って送り直す()
        {
            var now = new DateTimeOffset(2026, 12, 14, 0, 0, 0, TimeSpan.Zero);
            _h.Mock.Now = () => now;
            _h.Mock.PerChannelRateLimit = true;
            _h.OnDelay = e => now += e;
            var notifier = _h.CreateNotifier();

            var first = await notifier.SendAsync(Message(MockHarness.Yamada, "1 通目"));
            var second = await notifier.SendAsync(Message(MockHarness.Yamada, "2 通目"));

            Assert.That(new[] { first.Status, second.Status }, Is.All.EqualTo(SlackNotificationStatus.Sent));
            Assert.That(_h.Delays, Is.EqualTo(new[] { TimeSpan.FromSeconds(1) }));
            Assert.That(_h.CallCount("chat.postMessage"), Is.EqualTo(3));
        }

        [Test]
        public async Task 投稿でないものの障害はやり直して届く()
        {
            _h.Mock.DisconnectNext(method: "auth.test");
            _h.Mock.FailNextWithStatus(503, method: "conversations.open");

            var result = await _h.CreateNotifier().SendAsync(Message(MockHarness.Yamada));

            AssertResult(result, SlackNotificationStatus.Sent, null);
            Assert.That(_h.Mock.Calls, Is.EqualTo(new[] { "auth.test", "auth.test", "conversations.open", "conversations.open", "chat.postMessage" }));
        }

        [Test]
        public async Task 投稿の5xxは結果不明で送り直さない()
        {
            _h.Mock.FailNextWithStatus(503, method: "chat.postMessage");

            var result = await _h.CreateNotifier().SendAsync(Message(MockHarness.Yamada));

            AssertResult(result, SlackNotificationStatus.Unknown, SlackErrorKind.WriteResultUnknown);
            Assert.That(_h.CallCount("chat.postMessage"), Is.EqualTo(1));
        }

        [Test]
        public async Task 仕込んだokがfalseのエラーを返す()
        {
            _h.Mock.FailNextWithError("is_archived", method: "chat.postMessage");

            var result = await _h.CreateNotifier().SendAsync(Message(MockHarness.Yamada));

            AssertResult(result, SlackNotificationStatus.Failed, SlackErrorKind.RecipientNotFound);
            Assert.That(result.ErrorCode, Is.EqualTo("is_archived"));
        }

        // ---------------------------------------------------------------- モックそのもの

        async Task<JsonObject> CallAsync(HttpClient client, string method, string body, string? token = MockHarness.Token)
        {
            using var request = new HttpRequestMessage(HttpMethod.Post, "api/" + method) { Content = new StringContent(body, Encoding.UTF8, "application/json") };
            if (token != null) request.Headers.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", token);
            using var response = await client.SendAsync(request);
            return JsonNode.Parse(await response.Content.ReadAsStringAsync())!.AsObject();
        }

        [Test]
        public async Task モックのエラー()
        {
            using var client = _h.CreateClient();

            Assert.That((await CallAsync(client, "auth.test", "{}", null))["error"]!.GetValue<string>(), Is.EqualTo("not_authed"));
            Assert.That((await CallAsync(client, "auth.test", "{}", "wrong"))["error"]!.GetValue<string>(), Is.EqualTo("invalid_auth"));
            Assert.That((await CallAsync(client, "conversations.open", "{}"))["error"]!.GetValue<string>(), Is.EqualTo("users_list_not_supplied"));
            Assert.That((await CallAsync(client, "conversations.open", "{"))["error"]!.GetValue<string>(), Is.EqualTo("invalid_json"));
            Assert.That((await CallAsync(client, "chat.postMessage", "{\"channel\":\"D0NOTHERE\",\"text\":\"x\"}"))["error"]!.GetValue<string>(), Is.EqualTo("channel_not_found"));

            var channel = (await CallAsync(client, "conversations.open", $"{{\"users\":\"{MockHarness.Yamada}\"}}"))["channel"]!["id"]!.GetValue<string>();
            Assert.That((await CallAsync(client, "chat.postMessage", $"{{\"channel\":\"{channel}\",\"text\":\" \"}}"))["error"]!.GetValue<string>(), Is.EqualTo("no_text"));
            var tooLong = new JsonObject { ["channel"] = channel, ["text"] = new string('x', 40001) }.ToJsonString();
            Assert.That((await CallAsync(client, "chat.postMessage", tooLong))["error"]!.GetValue<string>(), Is.EqualTo("msg_too_long"));
            var justFits = new JsonObject { ["channel"] = channel, ["text"] = new string('x', 40000) }.ToJsonString();
            Assert.That((await CallAsync(client, "chat.postMessage", justFits))["ok"]!.GetValue<bool>(), Is.True);
        }

        [Test]
        public async Task モックで複数の利用者を渡すと別の会話になる()
        {
            using var client = _h.CreateClient();

            var single = (await CallAsync(client, "conversations.open", $"{{\"users\":\"{MockHarness.Yamada}\"}}"))["channel"]!["id"]!.GetValue<string>();
            var group = (await CallAsync(client, "conversations.open", $"{{\"users\":\"{MockHarness.Yamada},{MockHarness.Sato}\"}}"))["channel"]!["id"]!.GetValue<string>();
            var sameGroup = (await CallAsync(client, "conversations.open", $"{{\"users\":\"{MockHarness.Sato},{MockHarness.Yamada}\"}}"))["channel"]!["id"]!.GetValue<string>();

            Assert.That(single, Does.StartWith("D"));
            Assert.That(group, Does.StartWith("G"));
            Assert.That(sameGroup, Is.EqualTo(group));
        }

        [Test]
        public async Task モックの確かめる道具()
        {
            await _h.CreateNotifier().SendAsync(Message(MockHarness.Yamada, "見える本文"));
            using var client = _h.CreateClient();

            var messages = JsonNode.Parse(await client.GetStringAsync("mock/messages"))!.AsArray();
            Assert.That(messages.Select(e => e!["text"]!.GetValue<string>()), Is.EqualTo(new[] { "見える本文" }));
            Assert.That(messages[0]!["recipient"]!.GetValue<string>(), Is.EqualTo(MockHarness.Yamada));
            Assert.That(Regex.IsMatch(messages[0]!["ts"]!.GetValue<string>(), @"^[0-9]+\.[0-9]{6}$"), Is.True);

            using var reset = await client.PostAsync("mock/reset", null);
            Assert.That(reset.IsSuccessStatusCode, Is.True);
            Assert.That(_h.Mock.Messages, Is.Empty);
            Assert.That(_h.Mock.Calls, Is.Empty);
        }

        [Test]
        public async Task 初期データに戻してもDMのIDは変わらない()
        {
            //送り手 (DM の ID を覚える) を立てたまま戻しても、別の人に届かない
            var notifier = _h.CreateNotifier();
            await notifier.SendAsync(Message(MockHarness.Yamada));
            _h.Mock.RevokeToken(MockHarness.Token);
            _h.Mock.Reset();

            await notifier.SendAsync(Message(MockHarness.Sato, "佐藤さんへ"));
            await notifier.SendAsync(Message(MockHarness.Yamada, "山田さんへ"));

            Assert.That(_h.Mock.Messages.Select(e => (e.Recipient, e.Text)), Is.EqualTo(new[] { (MockHarness.Sato, "佐藤さんへ"), (MockHarness.Yamada, "山田さんへ") }));
        }

        [Test]
        public async Task メールアドレスからメンバーIDを引ける()
        {
            var notifier = _h.CreateNotifier();

            //大文字・小文字は区別しない
            var found = await notifier.LookupUserIdByEmailAsync("Hanako.Sato@Example.com");
            var missing = await notifier.LookupUserIdByEmailAsync("nobody@example.com");
            var retired = await notifier.LookupUserIdByEmailAsync("retired@example.com");

            Assert.That((found.Status, found.UserId), Is.EqualTo((SlackUserLookupStatus.Found, (string?)MockHarness.Sato)), found.Message);
            Assert.That(missing.Status, Is.EqualTo(SlackUserLookupStatus.NotFound), missing.Message);
            Assert.That(retired.Status, Is.EqualTo(SlackUserLookupStatus.NotFound), retired.Message);
        }

        [Test]
        public async Task メールアドレスから引くスコープが無ければ権限の失敗()
        {
            var notifier = _h.CreateNotifier(e => e.BotToken = MockHarness.WithoutEmailScopeToken);

            var result = await notifier.LookupUserIdByEmailAsync("hanako.sato@example.com");

            Assert.That((result.Status, result.ErrorKind, result.ErrorCode), Is.EqualTo((SlackUserLookupStatus.Failed, (SlackErrorKind?)SlackErrorKind.Forbidden, (string?)"missing_scope")), result.Message);
            //送るほうはこのトークンで送れる
            var sent = await notifier.SendAsync(Message(MockHarness.Sato));
            AssertResult(sent, SlackNotificationStatus.Sent, null);
        }
    }
}
