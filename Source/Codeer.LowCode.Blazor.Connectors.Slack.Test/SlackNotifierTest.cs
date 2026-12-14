using Codeer.LowCode.Blazor.Connectors.Slack.Server;
using Codeer.LowCode.Blazor.Connectors.Slack.Test.Harness;
using System.Net;
using System.Text.Json.Nodes;

namespace Codeer.LowCode.Blazor.Connectors.Slack.Test
{
    /// <summary>偽物の Slack (FakeSlack) を相手にした、要求の形・入力の検証・エラーの分類・やり直し。</summary>
    public class SlackNotifierTest
    {
        const string Token = "fake-bot-token-for-tests";
        const string ApiHost = "slack-api.example.test";
        const string UserId = "U0TEST001";

        FakeSlack _fake = null!;
        List<TimeSpan> _delays = null!;
        SlackNotifier _notifier = null!;

        [SetUp]
        public void SetUp()
        {
            _fake = new FakeSlack();
            _delays = new List<TimeSpan>();
            _notifier = CreateNotifier();
        }

        [TearDown]
        public void TearDown() => _fake.Dispose();

        SlackNotifier CreateNotifier(Action<SlackNotificationSettings>? edit = null)
        {
            var settings = new SlackNotificationSettings { BotToken = Token, ExpectedTeamId = _fake.TeamId, ApiUrl = $"https://{ApiHost}/api/" };
            edit?.Invoke(settings);
            return new SlackNotifier(settings, _fake)
            {
                Delay = e =>
                {
                    lock (_delays) _delays.Add(e);
                    return Task.CompletedTask;
                },
            };
        }

        static SlackDirectMessage Message(Action<SlackDirectMessage>? edit = null)
        {
            var message = new SlackDirectMessage { RecipientUserId = UserId, Text = "点検記録 #12 であなたがメンションされました" };
            edit?.Invoke(message);
            return message;
        }

        static void AssertResult(SlackNotificationResult result, SlackNotificationStatus status, SlackErrorKind? kind)
            => Assert.That((result.Status, result.ErrorKind), Is.EqualTo((status, kind)), result.Message);

        // ---------------------------------------------------------------- 要求の形

        [Test]
        public async Task 要求の形()
        {
            var result = await _notifier.SendAsync(Message(e => e.LinkUrl = "https://app.example.com/Inspection/12"));

            AssertResult(result, SlackNotificationStatus.Sent, null);
            var requests = _fake.Requests;
            Assert.That(requests.Select(e => e.ApiMethod), Is.EqualTo(new[] { "auth.test", "conversations.open", "chat.postMessage" }));
            foreach (var request in requests)
            {
                Assert.That(request.Method, Is.EqualTo("POST"));
                Assert.That(request.Url, Is.EqualTo($"https://{ApiHost}/api/{request.ApiMethod}"));
                Assert.That(request.Header("Authorization"), Is.EqualTo("Bearer " + Token));
                Assert.That(request.Header("Content-Type"), Is.EqualTo("application/json; charset=utf-8"));
            }
            //本文の無い auth.test にも {} を付ける
            Assert.That(requests[0].Body, Is.EqualTo("{}"));
            Assert.That(requests[1].Json.ToJsonString(), Is.EqualTo("{\"users\":\"U0TEST001\"}"));
            var post = requests[2].Json;
            Assert.That(post.Select(e => e.Key), Is.EqualTo(new[] { "channel", "text", "mrkdwn", "unfurl_links", "unfurl_media" }));
            Assert.That(post["channel"]!.GetValue<string>(), Is.EqualTo("D" + UserId));
            Assert.That(post["text"]!.GetValue<string>(), Is.EqualTo("点検記録 #12 であなたがメンションされました\n<https://app.example.com/Inspection/12>"));
            Assert.That(post["mrkdwn"]!.GetValue<bool>(), Is.False);
            Assert.That(post["unfurl_links"]!.GetValue<bool>(), Is.False);
            Assert.That(post["unfurl_media"]!.GetValue<bool>(), Is.False);
        }

        [Test]
        public async Task 成功ならチャンネルとtsを文字のまま返す()
        {
            var result = await _notifier.SendAsync(Message());

            AssertResult(result, SlackNotificationStatus.Sent, null);
            Assert.That(result.Channel, Is.EqualTo("D" + UserId));
            //末尾の 0 が落ちていない
            Assert.That(result.Ts, Is.EqualTo("1700000000.001000"));
            Assert.That((result.ErrorCode, result.Message, result.RetryAfter), Is.EqualTo(((string?)null, string.Empty, (TimeSpan?)null)));
        }

        [Test]
        public async Task tsが数値で返っても書かれたとおりの文字にする()
        {
            _fake.Override("chat.postMessage", () => FakeSlack.Json(HttpStatusCode.OK, JsonNode.Parse("{\"ok\":true,\"channel\":\"D1\",\"ts\":1700000000.123450}")!));

            var result = await _notifier.SendAsync(Message());

            Assert.That(result.Ts, Is.EqualTo("1700000000.123450"));
        }

        [Test]
        public async Task 本文のSlackの特殊な書き方とリンクのアンドをエスケープする()
        {
            await _notifier.SendAsync(Message(e =>
            {
                e.Text = "<!channel> R&D の <@U0OTHER> さん a>b <https://evil.example.com|ここ>";
                e.LinkUrl = "https://app.example.com/a?x=1&y=2";
            }));

            Assert.That(_fake.Calls("chat.postMessage").Single().Json["text"]!.GetValue<string>(),
                Is.EqualTo("&lt;!channel&gt; R&amp;D の &lt;@U0OTHER&gt; さん a&gt;b &lt;https://evil.example.com|ここ&gt;\n<https://app.example.com/a?x=1&amp;y=2>"));
        }

        [Test]
        public async Task 二通目はワークスペースの確認とDMを開くのを省く()
        {
            await _notifier.SendAsync(Message());
            await _notifier.SendAsync(Message(e => e.Text = "2 通目"));
            await _notifier.SendAsync(Message(e => e.RecipientUserId = "W0TEST002"));

            Assert.That(_fake.Requests.Select(e => e.ApiMethod), Is.EqualTo(new[]
            {
                "auth.test", "conversations.open", "chat.postMessage",
                "chat.postMessage",
                "conversations.open", "chat.postMessage",
            }));
        }

        // ---------------------------------------------------------------- 入力の検証

        //名前 → 入力の直し方 (null は入力そのものが null)。テストケースの引数は名前 (文字) にする (VS のテスト エクスプローラーで流せるように)
        static readonly Dictionary<string, Action<SlackDirectMessage>?> InvalidEdits = new()
        {
            ["null"] = null,
            ["宛先が空"] = e => e.RecipientUserId = string.Empty,
            ["宛先がnull"] = e => e.RecipientUserId = null!,
            ["宛先が小文字"] = e => e.RecipientUserId = "u0test001",
            ["宛先が短い"] = e => e.RecipientUserId = "U1",
            ["宛先がチャンネル"] = e => e.RecipientUserId = "C0TEST001",
            ["宛先が複数"] = e => e.RecipientUserId = "U0TEST001,U0TEST002",
            ["宛先に空白"] = e => e.RecipientUserId = " U0TEST001",
            ["宛先の末尾に改行"] = e => e.RecipientUserId = "U0TEST001\n",
            ["本文がnull"] = e => e.Text = null!,
            ["本文が空"] = e => e.Text = string.Empty,
            ["本文が空白だけ"] = e => e.Text = " \r\n\t",
            ["本文が長い"] = e => e.Text = new string('あ', 4001),
            ["リンクが相対"] = e => e.LinkUrl = "/Inspection/12",
            ["リンクがhttp"] = e => e.LinkUrl = "http://app.example.com/",
            ["リンクがftp"] = e => e.LinkUrl = "ftp://app.example.com/",
            ["リンクがjavascript"] = e => e.LinkUrl = "javascript:alert(1)",
            ["リンクに空白"] = e => e.LinkUrl = "https://app.example.com/a b",
            ["リンクに改行"] = e => e.LinkUrl = "https://app.example.com/a\nb",
            ["リンクに小なり"] = e => e.LinkUrl = "https://app.example.com/<a",
            ["リンクに大なり"] = e => e.LinkUrl = "https://app.example.com/a>",
            ["リンクに縦棒"] = e => e.LinkUrl = "https://app.example.com/a|表示",
        };

        static IEnumerable<string> InvalidCases() => InvalidEdits.Keys;

        [TestCaseSource(nameof(InvalidCases))]
        public async Task 誤った入力は送らずに失敗で返す(string name)
        {
            var edit = InvalidEdits[name];
            var message = edit == null ? null : Message(edit);

            var result = await _notifier.SendAsync(message!);

            AssertResult(result, SlackNotificationStatus.Failed, SlackErrorKind.InvalidRequest);
            Assert.That(result.Message, Does.StartWith("Slack: "));
            Assert.That(_fake.Requests, Is.Empty);
        }

        [Test]
        public async Task 送れる入力の端()
        {
            var results = new[]
            {
                await _notifier.SendAsync(Message(e => e.Text = new string('あ', 4000))),
                await _notifier.SendAsync(Message(e => { e.RecipientUserId = "W0TEST002"; e.LinkUrl = "http://localhost:5085/Main/Project/2"; })),
                await _notifier.SendAsync(Message(e => e.LinkUrl = "http://127.0.0.1/a")),
                await _notifier.SendAsync(Message(e => e.LinkUrl = string.Empty)),
                await _notifier.SendAsync(Message(e => e.Text = "<<<&&&>>>")),
            };

            Assert.That(results.Select(e => e.Status), Is.All.EqualTo(SlackNotificationStatus.Sent));
            var texts = _fake.Calls("chat.postMessage").Select(e => e.Json["text"]!.GetValue<string>()).ToList();
            Assert.That(texts[3], Does.Not.Contain("\n"));
            //4,000 文字の上限はエスケープの前で数える (エスケープで長くなっても送る)
            Assert.That(texts[4], Is.EqualTo("&lt;&lt;&lt;&amp;&amp;&amp;&gt;&gt;&gt;"));
        }

        // ---------------------------------------------------------------- ワークスペースの確認

        [Test]
        public async Task ワークスペースが違えば何も投稿しない()
        {
            _fake.TeamId = "T0OTHER01";

            var result = await _notifier.SendAsync(Message());

            AssertResult(result, SlackNotificationStatus.Failed, SlackErrorKind.WorkspaceMismatch);
            Assert.That(result.Message, Does.Contain("T0OTHER01").And.Contain("T0FAKE001"));
            Assert.That(_fake.Requests.Select(e => e.ApiMethod), Is.EqualTo(new[] { "auth.test" }));

            //失敗は覚えない (次の送信でまた確かめる)
            await _notifier.SendAsync(Message());
            Assert.That(_fake.Calls("auth.test"), Has.Count.EqualTo(2));
            Assert.That(_fake.Calls("chat.postMessage"), Is.Empty);
        }

        [Test]
        public async Task ワークスペースの確認の失敗は覚えず成功だけを覚える()
        {
            _fake.Override("auth.test", () => FakeSlack.Error("invalid_auth"));

            var first = await _notifier.SendAsync(Message());
            var second = await _notifier.SendAsync(Message());
            var third = await _notifier.SendAsync(Message());

            AssertResult(first, SlackNotificationStatus.Failed, SlackErrorKind.Authentication);
            AssertResult(second, SlackNotificationStatus.Sent, null);
            AssertResult(third, SlackNotificationStatus.Sent, null);
            Assert.That(_fake.Calls("auth.test"), Has.Count.EqualTo(2));
        }

        [Test]
        public async Task 組織のIDを書いたらenterprise_idと突き合わせる()
        {
            _fake.TeamId = "T0FAKE001";
            _fake.EnterpriseId = "E0FAKE001";
            var notifier = CreateNotifier(e => e.ExpectedTeamId = "E0FAKE001");

            AssertResult(await notifier.SendAsync(Message()), SlackNotificationStatus.Sent, null);

            _fake.EnterpriseId = "E0OTHER01";
            var other = CreateNotifier(e => e.ExpectedTeamId = "E0FAKE001");
            AssertResult(await other.SendAsync(Message()), SlackNotificationStatus.Failed, SlackErrorKind.WorkspaceMismatch);
        }

        // ---------------------------------------------------------------- エラーの分類

        static readonly (string Error, SlackErrorKind Kind)[] ErrorKinds =
        {
            ("invalid_auth", SlackErrorKind.Authentication),
            ("not_authed", SlackErrorKind.Authentication),
            ("token_revoked", SlackErrorKind.Authentication),
            ("token_expired", SlackErrorKind.Authentication),
            ("account_inactive", SlackErrorKind.Authentication),
            ("missing_scope", SlackErrorKind.Forbidden),
            ("not_allowed_token_type", SlackErrorKind.Forbidden),
            ("no_permission", SlackErrorKind.Forbidden),
            ("access_denied", SlackErrorKind.Forbidden),
            ("team_access_not_granted", SlackErrorKind.Forbidden),
            ("ekm_access_denied", SlackErrorKind.Forbidden),
            ("user_not_found", SlackErrorKind.RecipientNotFound),
            ("users_not_found", SlackErrorKind.RecipientNotFound),
            ("user_disabled", SlackErrorKind.RecipientNotFound),
            ("user_not_visible", SlackErrorKind.RecipientNotFound),
            ("cannot_dm_bot", SlackErrorKind.RecipientNotFound),
            ("channel_not_found", SlackErrorKind.RecipientNotFound),
            ("is_archived", SlackErrorKind.RecipientNotFound),
            ("ratelimited", SlackErrorKind.ServiceUnavailable),
            ("service_unavailable", SlackErrorKind.ServiceUnavailable),
            ("request_timeout", SlackErrorKind.ServiceUnavailable),
            ("msg_too_long", SlackErrorKind.InvalidRequest),
            ("no_text", SlackErrorKind.InvalidRequest),
            ("invalid_arguments", SlackErrorKind.InvalidRequest),
            ("a_new_error_code", SlackErrorKind.InvalidRequest),
        };

        static readonly string[] Methods = { "auth.test", "conversations.open", "chat.postMessage" };

        static IEnumerable<TestCaseData> ErrorCases()
        {
            foreach (var method in Methods)
            {
                foreach (var (error, kind) in ErrorKinds) yield return new TestCaseData(method, error, SlackNotificationStatus.Failed, kind);
                //サーバーの内部の失敗: 投稿は受け付けたかどうか分からない・ほかは投稿していない
                var isPost = method == "chat.postMessage";
                foreach (var error in new[] { "internal_error", "fatal_error" })
                {
                    yield return new TestCaseData(method, error, isPost ? SlackNotificationStatus.Unknown : SlackNotificationStatus.Failed,
                        isPost ? SlackErrorKind.WriteResultUnknown : SlackErrorKind.ServiceUnavailable);
                }
            }
        }

        [TestCaseSource(nameof(ErrorCases))]
        public async Task okがfalseのエラーの分類(string method, string error, SlackNotificationStatus status, SlackErrorKind kind)
        {
            _fake.Override(method, () => FakeSlack.Error(error));

            var result = await _notifier.SendAsync(Message());

            AssertResult(result, status, kind);
            Assert.That(result.ErrorCode, Is.EqualTo(error));
            Assert.That(result.Message, Does.StartWith($"Slack: {method} failed: {error}"));
            //やり直さない (429 でない)
            Assert.That(_fake.Calls(method), Has.Count.EqualTo(1));
            Assert.That(_fake.Calls("chat.postMessage"), Has.Count.EqualTo(method == "chat.postMessage" ? 1 : 0));
        }

        [Test]
        public async Task スコープが足りなければ要るスコープを文言に出す()
        {
            _fake.Override("conversations.open", () => FakeSlack.Error("missing_scope", new JsonObject { ["needed"] = "im:write", ["provided"] = "chat:write" }));

            var result = await _notifier.SendAsync(Message());

            AssertResult(result, SlackNotificationStatus.Failed, SlackErrorKind.Forbidden);
            Assert.That(result.Message, Does.Contain("missing_scope (needed: im:write)"));
        }

        [Test]
        public async Task 投稿がチャンネル無しで失敗したら覚えたDMを捨てる()
        {
            await _notifier.SendAsync(Message());
            _fake.Override("chat.postMessage", () => FakeSlack.Error("channel_not_found"));

            var failed = await _notifier.SendAsync(Message());
            var next = await _notifier.SendAsync(Message());

            AssertResult(failed, SlackNotificationStatus.Failed, SlackErrorKind.RecipientNotFound);
            AssertResult(next, SlackNotificationStatus.Sent, null);
            //失敗した送信は送り直さず、次の送信で DM を開き直す
            Assert.That(_fake.Requests.Select(e => e.ApiMethod), Is.EqualTo(new[]
            {
                "auth.test", "conversations.open", "chat.postMessage",
                "chat.postMessage",
                "conversations.open", "chat.postMessage",
            }));
        }

        [Test]
        public async Task DMのIDが返らなければ投稿しない()
        {
            _fake.Override("conversations.open", () => FakeSlack.Json(HttpStatusCode.OK, new JsonObject { ["ok"] = true }));

            var result = await _notifier.SendAsync(Message());

            AssertResult(result, SlackNotificationStatus.Failed, SlackErrorKind.Unknown);
            Assert.That(_fake.Calls("chat.postMessage"), Is.Empty);
        }

        // ---------------------------------------------------------------- 429

        [TestCase("auth.test")]
        [TestCase("conversations.open")]
        [TestCase("chat.postMessage")]
        public async Task 絞られたら待って送り直す(string method)
        {
            _fake.Override(method, () => FakeSlack.RateLimited(3), 2);

            var result = await _notifier.SendAsync(Message());

            AssertResult(result, SlackNotificationStatus.Sent, null);
            Assert.That(_delays, Is.EqualTo(new[] { TimeSpan.FromSeconds(3), TimeSpan.FromSeconds(3) }));
            Assert.That(_fake.Calls(method), Has.Count.EqualTo(3));
        }

        [Test]
        public async Task 絞られ続けたら4回で諦めて待ち時間を返す()
        {
            _fake.Override("chat.postMessage", () => FakeSlack.RateLimited(3), 10);

            var result = await _notifier.SendAsync(Message());

            AssertResult(result, SlackNotificationStatus.Failed, SlackErrorKind.ServiceUnavailable);
            Assert.That(result.RetryAfter, Is.EqualTo(TimeSpan.FromSeconds(3)));
            Assert.That(result.ErrorCode, Is.EqualTo("ratelimited"));
            Assert.That(_fake.Calls("chat.postMessage"), Has.Count.EqualTo(4));
            Assert.That(_delays, Has.Count.EqualTo(3));
        }

        [Test]
        public async Task 待ち時間が60秒を超えたら待たずに失敗で返す()
        {
            _fake.Override("conversations.open", () => FakeSlack.RateLimited(61));

            var result = await _notifier.SendAsync(Message());

            AssertResult(result, SlackNotificationStatus.Failed, SlackErrorKind.ServiceUnavailable);
            Assert.That(result.RetryAfter, Is.EqualTo(TimeSpan.FromSeconds(61)));
            Assert.That(_delays, Is.Empty);
            Assert.That(_fake.Calls("chat.postMessage"), Is.Empty);
        }

        [Test]
        public async Task RetryAfterが無い429は少しずつ延ばして待つ()
        {
            _fake.Override("chat.postMessage", () => FakeSlack.RateLimited(null), 4);

            var result = await _notifier.SendAsync(Message());

            AssertResult(result, SlackNotificationStatus.Failed, SlackErrorKind.ServiceUnavailable);
            Assert.That(result.RetryAfter, Is.Null);
            Assert.That(_delays.Select(e => (int)e.TotalSeconds), Is.EqualTo(new[] { 1, 2, 4 }));
        }

        // ---------------------------------------------------------------- 通信の失敗・5xx (投稿でないもの)

        [TestCase("auth.test")]
        [TestCase("conversations.open")]
        public async Task 投稿でないものは通信の失敗をやり直す(string method)
        {
            _fake.Throw(method, () => new HttpRequestException("reset"), 3);

            var result = await _notifier.SendAsync(Message());

            AssertResult(result, SlackNotificationStatus.Sent, null);
            Assert.That(_fake.Calls(method), Has.Count.EqualTo(4));
        }

        [TestCase("auth.test")]
        [TestCase("conversations.open")]
        public async Task 投稿でないものの通信の失敗が続いたら投稿せずに失敗で返す(string method)
        {
            _fake.Throw(method, () => new TaskCanceledException("timeout"), 4);

            var result = await _notifier.SendAsync(Message());

            AssertResult(result, SlackNotificationStatus.Failed, SlackErrorKind.ServiceUnavailable);
            Assert.That(_fake.Calls(method), Has.Count.EqualTo(4));
            Assert.That(_fake.Calls("chat.postMessage"), Is.Empty);
        }

        [TestCase(HttpStatusCode.BadGateway)]
        [TestCase(HttpStatusCode.ServiceUnavailable)]
        [TestCase(HttpStatusCode.GatewayTimeout)]
        public async Task 投稿でないものは502_503_504をやり直す(HttpStatusCode status)
        {
            _fake.Override("conversations.open", () => FakeSlack.Text(status, "<html>error</html>"), 3);

            var result = await _notifier.SendAsync(Message());

            AssertResult(result, SlackNotificationStatus.Sent, null);
            Assert.That(_fake.Calls("conversations.open"), Has.Count.EqualTo(4));
        }

        [Test]
        public async Task 投稿でないものの500はやり直さず失敗で返す()
        {
            _fake.Override("auth.test", () => FakeSlack.Text(HttpStatusCode.InternalServerError, "error"));

            var result = await _notifier.SendAsync(Message());

            AssertResult(result, SlackNotificationStatus.Failed, SlackErrorKind.ServiceUnavailable);
            Assert.That(_fake.Requests, Has.Count.EqualTo(1));
        }

        // ---------------------------------------------------------------- 投稿の結果不明

        [TestCase(HttpRequestError.NameResolutionError)]
        [TestCase(HttpRequestError.ConnectionError)]
        [TestCase(HttpRequestError.SecureConnectionError)]
        [TestCase(HttpRequestError.ProxyTunnelError)]
        public async Task 投稿でつながる前の失敗は投稿していないとして返す(HttpRequestError error)
        {
            _fake.Throw("chat.postMessage", () => new HttpRequestException(error, "could not connect"), 5);

            var result = await _notifier.SendAsync(Message());

            AssertResult(result, SlackNotificationStatus.Failed, SlackErrorKind.ServiceUnavailable);
            Assert.That(_fake.Calls("chat.postMessage"), Has.Count.EqualTo(1));
        }

        static readonly Dictionary<string, Func<Exception>> AfterSendFailures = new()
        {
            ["分類なし"] = () => new HttpRequestException("reset"),
            ["応答の途中で切れた"] = () => new HttpRequestException(HttpRequestError.ResponseEnded, "ended"),
            ["IO"] = () => new IOException("broken pipe"),
            ["タイムアウト"] = () => new TaskCanceledException("timeout"),
        };

        static IEnumerable<string> AfterSendFailureCases() => AfterSendFailures.Keys;

        [TestCaseSource(nameof(AfterSendFailureCases))]
        public async Task 投稿を送った後の失敗は送り直さず結果不明で返す(string name)
        {
            _fake.Throw("chat.postMessage", AfterSendFailures[name], 5);

            var result = await _notifier.SendAsync(Message());

            AssertResult(result, SlackNotificationStatus.Unknown, SlackErrorKind.WriteResultUnknown);
            Assert.That(_fake.Calls("chat.postMessage"), Has.Count.EqualTo(1));
            Assert.That(_delays, Is.Empty);
        }

        static readonly Dictionary<string, Func<HttpResponseMessage>> UnknownResponses = new()
        {
            ["500"] = () => FakeSlack.Text(HttpStatusCode.InternalServerError, "error"),
            ["502"] = () => FakeSlack.Text(HttpStatusCode.BadGateway, "error"),
            ["503"] = () => FakeSlack.Text(HttpStatusCode.ServiceUnavailable, "error"),
            ["504"] = () => FakeSlack.Text(HttpStatusCode.GatewayTimeout, "error"),
            ["500のJSON"] = () => FakeSlack.Json(HttpStatusCode.InternalServerError, new JsonObject { ["ok"] = false, ["error"] = "internal_error" }),
            ["302"] = () =>
            {
                var response = FakeSlack.Text(HttpStatusCode.Found, string.Empty);
                response.Headers.Location = new Uri("https://login.example.com/");
                return response;
            },
            ["200のHTML"] = () => FakeSlack.Text(HttpStatusCode.OK, "<html>maintenance</html>"),
            ["200の空"] = () => FakeSlack.Text(HttpStatusCode.OK, string.Empty, "application/json"),
            ["200の配列"] = () => FakeSlack.Text(HttpStatusCode.OK, "[1]", "application/json"),
            ["200のokなし"] = () => FakeSlack.Text(HttpStatusCode.OK, "{\"channel\":\"D1\"}", "application/json"),
            ["204"] = () => FakeSlack.Text(HttpStatusCode.NoContent, string.Empty),
        };

        static IEnumerable<string> UnknownResponseCases() => UnknownResponses.Keys;

        [TestCaseSource(nameof(UnknownResponseCases))]
        public async Task 投稿の読めない応答と5xxと3xxは結果不明で返す(string name)
        {
            _fake.Override("chat.postMessage", UnknownResponses[name], 5);

            var result = await _notifier.SendAsync(Message());

            AssertResult(result, SlackNotificationStatus.Unknown, SlackErrorKind.WriteResultUnknown);
            Assert.That(result.Message, Does.Contain("unknown"));
            Assert.That(_fake.Calls("chat.postMessage"), Has.Count.EqualTo(1));
        }

        [Test]
        public async Task 投稿の3xxはリダイレクトに従わないと文言に出す()
        {
            _fake.Override("chat.postMessage", () =>
            {
                var response = FakeSlack.Text(HttpStatusCode.MovedPermanently, string.Empty);
                response.Headers.Location = new Uri("https://login.example.com/");
                return response;
            });

            var result = await _notifier.SendAsync(Message());

            Assert.That(result.Message, Does.Contain("Redirects are not followed"));
            Assert.That(_fake.Requests.Select(e => e.ApiMethod).Last(), Is.EqualTo("chat.postMessage"));
            Assert.That(_fake.Requests.Any(e => e.Url.Contains("login.example.com")), Is.False);
        }

        [Test]
        public async Task 投稿の4xxは受け付けられなかったとして失敗で返す()
        {
            _fake.Override("chat.postMessage", () => FakeSlack.Text(HttpStatusCode.BadRequest, "bad request"));

            var result = await _notifier.SendAsync(Message());

            AssertResult(result, SlackNotificationStatus.Failed, SlackErrorKind.InvalidRequest);
        }

        [Test]
        public async Task okがfalseでエラーの名前が無ければ失敗で返す()
        {
            _fake.Override("chat.postMessage", () => FakeSlack.Json(HttpStatusCode.OK, new JsonObject { ["ok"] = false }));

            var result = await _notifier.SendAsync(Message());

            AssertResult(result, SlackNotificationStatus.Failed, SlackErrorKind.InvalidRequest);
            Assert.That(result.ErrorCode, Is.Null);
        }

        [TestCase("auth.test", 400, "invalid_auth", SlackErrorKind.Authentication)]
        [TestCase("chat.postMessage", 404, "channel_not_found", SlackErrorKind.RecipientNotFound)]
        public async Task 四百番台のokがfalseのJSONはerrorで分類する(string method, int status, string error, SlackErrorKind kind)
        {
            _fake.Override(method, () => FakeSlack.Json((HttpStatusCode)status, new JsonObject { ["ok"] = false, ["error"] = error }));

            var result = await _notifier.SendAsync(Message());

            AssertResult(result, SlackNotificationStatus.Failed, kind);
            Assert.That(result.ErrorCode, Is.EqualTo(error));
        }

        [TestCase("auth.test", HttpStatusCode.Unauthorized, SlackErrorKind.Authentication)]
        [TestCase("auth.test", HttpStatusCode.Forbidden, SlackErrorKind.Forbidden)]
        [TestCase("chat.postMessage", HttpStatusCode.Unauthorized, SlackErrorKind.Authentication)]
        [TestCase("chat.postMessage", HttpStatusCode.Forbidden, SlackErrorKind.Forbidden)]
        public async Task JSONでない401と403の分類(string method, HttpStatusCode status, SlackErrorKind kind)
        {
            _fake.Override(method, () => FakeSlack.Text(status, "denied"));

            var result = await _notifier.SendAsync(Message());

            AssertResult(result, SlackNotificationStatus.Failed, kind);
        }

        [TestCase("auth.test")]
        [TestCase("conversations.open")]
        public async Task 投稿でないものの3xxと読めない応答は種類の分からない失敗(string method)
        {
            _fake.Override(method, () => FakeSlack.Text(HttpStatusCode.Found, string.Empty));
            var redirect = await _notifier.SendAsync(Message());
            _fake.Override(method, () => FakeSlack.Text(HttpStatusCode.OK, "<html>maintenance</html>"));
            var html = await _notifier.SendAsync(Message());

            AssertResult(redirect, SlackNotificationStatus.Failed, SlackErrorKind.Unknown);
            Assert.That(redirect.Message, Does.Contain("Redirects are not followed"));
            AssertResult(html, SlackNotificationStatus.Failed, SlackErrorKind.Unknown);
            Assert.That(_fake.Calls(method), Has.Count.EqualTo(2));
            Assert.That(_fake.Calls("chat.postMessage"), Is.Empty);
        }

        [Test]
        public async Task 投稿でないものの503で待ち時間が60秒を超えたら待たずに失敗で返す()
        {
            _fake.Override("conversations.open", () =>
            {
                var response = FakeSlack.Text(HttpStatusCode.ServiceUnavailable, "busy");
                response.Headers.RetryAfter = new System.Net.Http.Headers.RetryConditionHeaderValue(TimeSpan.FromSeconds(120));
                return response;
            });

            var result = await _notifier.SendAsync(Message());

            AssertResult(result, SlackNotificationStatus.Failed, SlackErrorKind.ServiceUnavailable);
            Assert.That(_delays, Is.Empty);
            Assert.That(_fake.Calls("conversations.open"), Has.Count.EqualTo(1));
        }

        [Test]
        public async Task 知らないcharsetの応答でも例外にしない()
        {
            HttpResponseMessage Bogus(string json)
            {
                var response = new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(System.Text.Encoding.UTF8.GetBytes(json)) };
                response.Content.Headers.TryAddWithoutValidation("Content-Type", "application/json; charset=bogus-charset");
                return response;
            }
            _fake.Override("auth.test", () => Bogus("{\"ok\":true,\"team_id\":\"T0FAKE001\"}"));
            _fake.Override("chat.postMessage", () => Bogus("<html>not json</html>"));

            var result = await _notifier.SendAsync(Message());

            AssertResult(result, SlackNotificationStatus.Unknown, SlackErrorKind.WriteResultUnknown);
        }

        // ---------------------------------------------------------------- 取り消し

        [Test]
        public void 取り消してあれば何も送らずに例外()
        {
            using var cancellation = new CancellationTokenSource();
            cancellation.Cancel();

            Assert.CatchAsync<OperationCanceledException>(() => _notifier.SendAsync(Message(), cancellation.Token));
            Assert.That(_fake.Requests, Is.Empty);
        }

        [TestCase("auth.test")]
        [TestCase("conversations.open")]
        [TestCase("chat.postMessage")]
        public void 送っている途中で取り消したら例外(string method)
        {
            using var cancellation = new CancellationTokenSource();
            _fake.Override(e => e.ApiMethod == method, _ =>
            {
                cancellation.Cancel();
                throw new TaskCanceledException("canceled", null, cancellation.Token);
            });

            Assert.CatchAsync<OperationCanceledException>(() => _notifier.SendAsync(Message(), cancellation.Token));
            Assert.That(_fake.Calls(method), Has.Count.EqualTo(1));
        }

        // ---------------------------------------------------------------- 文言

        static readonly Dictionary<string, Action<FakeSlack>> FailureScripts = new()
        {
            ["トークンが無効"] = f => f.Override("auth.test", () => FakeSlack.Error("invalid_auth")),
            ["ワークスペース違い"] = f => f.TeamId = "T0OTHER01",
            ["通信の失敗"] = f => f.Throw("auth.test", () => new HttpRequestException("connection to slack-api.example.test failed"), 4),
            ["429"] = f => f.Override("conversations.open", () => FakeSlack.RateLimited(120)),
            ["結果不明"] = f => f.Throw("chat.postMessage", () => new HttpRequestException("reset by slack-api.example.test")),
            ["3xx"] = f => f.Override("chat.postMessage", () => FakeSlack.Text(HttpStatusCode.Found, string.Empty)),
            ["スコープ不足"] = f => f.Override("chat.postMessage", () => FakeSlack.Error("missing_scope", new JsonObject { ["needed"] = "chat:write" })),
        };

        static IEnumerable<string> FailureScriptCases() => FailureScripts.Keys;

        [TestCaseSource(nameof(FailureScriptCases))]
        public async Task 失敗の文言にトークンとホスト名を入れない(string name)
        {
            FailureScripts[name](_fake);

            var result = await _notifier.SendAsync(Message());

            Assert.That(result.Status, Is.Not.EqualTo(SlackNotificationStatus.Sent));
            Assert.That(result.Message, Does.StartWith("Slack: "));
            Assert.That(result.Message, Does.Not.Contain(Token).And.Not.Contain(ApiHost).And.Not.Contain("slack.com"));
        }

        // ---------------------------------------------------------------- 同時に呼ぶ

        [Test]
        public async Task 同時に呼んでもワークスペースの確認は1回()
        {
            var tasks = Enumerable.Range(0, 20).Select(i => Task.Run(() => _notifier.SendAsync(Message(e => e.RecipientUserId = "U0TEST" + (i % 5).ToString("D3"))))).ToArray();
            var results = await Task.WhenAll(tasks);

            Assert.That(results.Select(e => e.Status), Is.All.EqualTo(SlackNotificationStatus.Sent));
            Assert.That(_fake.Calls("auth.test"), Has.Count.EqualTo(1));
            Assert.That(_fake.Calls("chat.postMessage"), Has.Count.EqualTo(20));
            Assert.That(results.Select(e => e.Ts).Distinct().Count(), Is.EqualTo(20));
        }
    }
}
