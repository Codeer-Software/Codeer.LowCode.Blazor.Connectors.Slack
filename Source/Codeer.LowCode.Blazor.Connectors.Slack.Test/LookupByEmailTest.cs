using Codeer.LowCode.Blazor.Connectors.Slack.Server;
using Codeer.LowCode.Blazor.Connectors.Slack.Test.Harness;
using System.Net;
using System.Text.Json.Nodes;

namespace Codeer.LowCode.Blazor.Connectors.Slack.Test
{
    /// <summary>偽物の Slack (FakeSlack) を相手にした、メールアドレスからメンバー ID を引く (users.lookupByEmail) 要求の形と結果の分類。</summary>
    public class LookupByEmailTest
    {
        const string Token = "fake-bot-token-for-tests";
        const string ApiHost = "slack-api.example.test";
        const string Email = "hanako.sato@example.com";

        FakeSlack _fake = null!;
        List<TimeSpan> _delays = null!;
        SlackNotifier _notifier = null!;

        [SetUp]
        public void SetUp()
        {
            _fake = new FakeSlack();
            _fake.Emails[Email] = "U0TEST002";
            _delays = new List<TimeSpan>();
            _notifier = new SlackNotifier(new SlackNotificationSettings { BotToken = Token, ExpectedTeamId = _fake.TeamId, ApiUrl = $"https://{ApiHost}/api/" }, _fake)
            {
                Delay = e =>
                {
                    lock (_delays) _delays.Add(e);
                    return Task.CompletedTask;
                },
            };
        }

        [TearDown]
        public void TearDown() => _fake.Dispose();

        static void AssertResult(SlackUserLookupResult result, SlackUserLookupStatus status, SlackErrorKind? kind)
            => Assert.That((result.Status, result.ErrorKind), Is.EqualTo((status, kind)), result.Message);

        [Test]
        public async Task 要求の形()
        {
            var result = await _notifier.LookupUserIdByEmailAsync(" " + Email + " ");

            AssertResult(result, SlackUserLookupStatus.Found, null);
            Assert.That(result.UserId, Is.EqualTo("U0TEST002"));
            var requests = _fake.Requests;
            //ワークスペースの確認を先にする
            Assert.That(requests.Select(e => e.ApiMethod), Is.EqualTo(new[] { "auth.test", "users.lookupByEmail" }));
            var lookup = requests[1];
            Assert.That(lookup.Method, Is.EqualTo("POST"));
            //メールアドレスは URL に載せず、form の本文で送る (前後の空白は除く)
            Assert.That(lookup.Url, Is.EqualTo($"https://{ApiHost}/api/users.lookupByEmail"));
            Assert.That(lookup.Header("Content-Type"), Is.EqualTo("application/x-www-form-urlencoded; charset=utf-8"));
            Assert.That(lookup.Header("Authorization"), Is.EqualTo("Bearer " + Token));
            Assert.That(lookup.Body, Is.EqualTo("email=hanako.sato%40example.com"));
        }

        [Test]
        public async Task 二回目はワークスペースの確認を省く()
        {
            await _notifier.LookupUserIdByEmailAsync(Email);
            await _notifier.SendAsync(new SlackDirectMessage { RecipientUserId = "U0TEST002", Text = "通知" });

            Assert.That(_fake.Calls("auth.test"), Has.Count.EqualTo(1));
        }

        [Test]
        public async Task いなければ失敗ではなくいないと返す()
        {
            var result = await _notifier.LookupUserIdByEmailAsync("nobody@example.com");

            AssertResult(result, SlackUserLookupStatus.NotFound, null);
            Assert.That((result.UserId, result.ErrorCode), Is.EqualTo(((string?)null, (string?)"users_not_found")));
        }

        [TestCase("deleted")]
        [TestCase("is_bot")]
        public async Task 無効になった人とボットはいないと同じに扱う(string flag)
        {
            _fake.Override("users.lookupByEmail", () => FakeSlack.Json(HttpStatusCode.OK, new JsonObject { ["ok"] = true, ["user"] = new JsonObject { ["id"] = "U0TEST002", [flag] = true } }));

            var result = await _notifier.LookupUserIdByEmailAsync(Email);

            AssertResult(result, SlackUserLookupStatus.NotFound, null);
            Assert.That(result.UserId, Is.Null);
        }

        [TestCase("")]
        [TestCase("   ")]
        [TestCase("no-at-mark")]
        [TestCase("@example.com")]
        [TestCase("someone@")]
        [TestCase("a b@example.com")]
        public async Task メールアドレスの形でなければ送らずに失敗で返す(string email)
        {
            var result = await _notifier.LookupUserIdByEmailAsync(email);

            AssertResult(result, SlackUserLookupStatus.Failed, SlackErrorKind.InvalidRequest);
            Assert.That(_fake.Requests, Is.Empty);
        }

        [Test]
        public async Task スコープが無ければ権限の失敗で返す()
        {
            _fake.Override("users.lookupByEmail", () => FakeSlack.Error("missing_scope", new JsonObject { ["needed"] = "users:read.email" }));

            var result = await _notifier.LookupUserIdByEmailAsync(Email);

            AssertResult(result, SlackUserLookupStatus.Failed, SlackErrorKind.Forbidden);
            Assert.That(result.ErrorCode, Is.EqualTo("missing_scope"));
            Assert.That(result.Message, Does.Contain("users:read.email"));
        }

        [Test]
        public async Task ワークスペースが違えば引かない()
        {
            _fake.TeamId = "T0OTHER01";

            var result = await _notifier.LookupUserIdByEmailAsync(Email);

            AssertResult(result, SlackUserLookupStatus.Failed, SlackErrorKind.WorkspaceMismatch);
            Assert.That(_fake.Calls("users.lookupByEmail"), Is.Empty);
        }

        [Test]
        public async Task IDが返らなければ種類の分からない失敗()
        {
            _fake.Override("users.lookupByEmail", () => FakeSlack.Json(HttpStatusCode.OK, new JsonObject { ["ok"] = true }));

            var result = await _notifier.LookupUserIdByEmailAsync(Email);

            AssertResult(result, SlackUserLookupStatus.Failed, SlackErrorKind.Unknown);
        }

        [Test]
        public async Task 通信の失敗と503はやり直す()
        {
            _fake.Throw("users.lookupByEmail", () => new HttpRequestException("network"));
            _fake.Override("users.lookupByEmail", () => FakeSlack.Text(HttpStatusCode.ServiceUnavailable, "busy"));

            var result = await _notifier.LookupUserIdByEmailAsync(Email);

            AssertResult(result, SlackUserLookupStatus.Found, null);
            Assert.That(_fake.Calls("users.lookupByEmail"), Has.Count.EqualTo(3));
            Assert.That(_delays, Has.Count.EqualTo(2));
        }

        [Test]
        public async Task 絞られ続けたら4回で諦めて待ち時間を返す()
        {
            _fake.Override("users.lookupByEmail", () => FakeSlack.RateLimited(5), 4);

            var result = await _notifier.LookupUserIdByEmailAsync(Email);

            AssertResult(result, SlackUserLookupStatus.Failed, SlackErrorKind.ServiceUnavailable);
            Assert.That(result.RetryAfter, Is.EqualTo(TimeSpan.FromSeconds(5)));
            Assert.That(_fake.Calls("users.lookupByEmail"), Has.Count.EqualTo(4));
        }

        static readonly Dictionary<string, Action<FakeSlack>> FailureScripts = new()
        {
            ["トークンの誤り"] = f => f.Override("users.lookupByEmail", () => FakeSlack.Error("invalid_auth")),
            ["500"] = f => f.Override("users.lookupByEmail", () => FakeSlack.Text(HttpStatusCode.InternalServerError, "error")),
            ["通信の失敗"] = f => f.Throw("users.lookupByEmail", () => new HttpRequestException("network"), 4),
            ["形の誤り"] = f => { },
        };

        static IEnumerable<string> FailureScriptCases() => FailureScripts.Keys;

        [TestCaseSource(nameof(FailureScriptCases))]
        public async Task 失敗の文言にメールアドレスとトークンを入れない(string name)
        {
            FailureScripts[name](_fake);
            var email = name == "形の誤り" ? "hanako sato@example.com" : Email;

            var result = await _notifier.LookupUserIdByEmailAsync(email);

            Assert.That(result.Status, Is.EqualTo(SlackUserLookupStatus.Failed));
            Assert.That(result.Message, Does.StartWith("Slack: "));
            Assert.That(result.Message, Does.Not.Contain("hanako").And.Not.Contain("example.com").And.Not.Contain(Token).And.Not.Contain(ApiHost));
        }
    }
}
