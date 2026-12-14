using Codeer.LowCode.Blazor.Connectors.Slack.SeleniumTest.Harness;
using Codeer.LowCode.Blazor.Connectors.Slack.SeleniumTest.PageObject;
using OpenQA.Selenium;

namespace Codeer.LowCode.Blazor.Connectors.Slack.SeleniumTest.Scenario
{
    /// <summary>
    /// タスクの担当者になった人の Slack の DM に知らせる (Example の SlackNotifications)。届いた DM はモックで、送ったかどうかはサーバーのログの行で確かめる
    /// (送るのは応答の後なので、ログの行が出てから DM の数を見る)。テストごとにモックを初期データに戻し、件名はテストごとに変える。
    /// 利用者は Example/Data/main.sql: yamada = 山田 太郎 (U0MOCK001)・sato = 佐藤 花子 (U0MOCK002)・suzuki = 鈴木 一郎 (U0MOCK003)・tanaka = 田中 次郎 / kato = 加藤 三郎 (SlackメンバーID なし)。
    /// </summary>
    public class TaskAssignmentTest
    {
        const string Yamada = "U0MOCK001";
        const string Sato = "U0MOCK002";
        const string Suzuki = "U0MOCK003";

        IWebDriver _driver = default!;
        MockServer _mock = default!;
        AppServer _server = default!;
        TaskScreen _screen = default!;

        [SetUp]
        public void SetUp()
        {
            _driver = WebDriverManager.Driver;
            _mock = WebDriverManager.Mock;
            _server = WebDriverManager.Server;
            _mock.Mock.Reset();
            _screen = new TaskScreen(_driver, _server);
        }

        [TearDown]
        public void TearDown() => WebDriverManager.FailedCleanup(_driver, _server);

        static string Unique(string prefix) => prefix + "-" + Guid.NewGuid().ToString("N")[..8];

        [Test]
        public void 担当者を付けて作るとその人のDMに一通届く_件名と内容は載らずリンクはそのタスクの詳細()
        {
            _screen.LoginAs("yamada");
            var title = Unique("見積書の確認");
            var body = Unique("先方の要望");

            var id = _screen.Create(title, "佐藤 花子", body);

            Assert.That(_server.WaitNotification(id).Outcome, Is.EqualTo("Sent"));
            var message = _mock.Mock.Messages.Single();
            Assert.That(message.Recipient, Is.EqualTo(Sato));
            Assert.That(message.Text, Does.Not.Contain(title).And.Not.Contain(body));
            Assert.That(message.Text, Is.EqualTo($"タスクの担当になりました。(山田 太郎 さんから)\n<{_server.BaseUrl}/Main/TaskItem/{id}>"));
            Assert.That(_server.FindTask(title)!.AssigneeId, Is.EqualTo("3"));
            _screen.AssertNoErrorOnScreen();
        }

        [Test]
        public void DMのリンクを担当者が開くとそのタスクの詳細が出る()
        {
            _screen.LoginAs("yamada");
            var title = Unique("議事録の作成");
            var id = _screen.Create(title, "佐藤 花子", "内容");
            Assert.That(_server.WaitNotification(id).Outcome, Is.EqualTo("Sent"));
            var text = _mock.MessagesTo(Sato).Single().Text;
            var link = text[(text.IndexOf('<') + 1)..text.LastIndexOf('>')];

            _screen.LoginAs("sato");
            _driver.Url = link;
            var detail = _driver.AttachTaskItemDetailPage().Detail;

            _driver.WaitUntil(() => detail.Title.Input.Text == title);
            Assert.That(detail.Assignee.Input.Text, Is.EqualTo("佐藤 花子"));
        }

        [Test]
        public void 担当者を変えない更新では送らず_担当者を変えると新しい担当者に一通届く()
        {
            _screen.LoginAs("yamada");
            var title = Unique("請求書の発行");
            var id = _screen.Create(title, "佐藤 花子", "最初の内容");
            Assert.That(_server.WaitNotification(id).Outcome, Is.EqualTo("Sent"));
            _mock.Mock.Reset();

            //内容だけ直す
            var detail = _screen.Open(id, title);
            detail.Body.TextArea.Edit("直した内容");
            detail.SubmitButton.Submit.Click();
            _driver.WaitUntil(() => _server.FindTask(title)!.Body == "直した内容");

            //担当者を変える
            detail = _screen.Open(id, title);
            _screen.SelectAssignee(detail, "鈴木 一郎");
            detail.SubmitButton.Submit.Click();
            _driver.WaitUntil(() => _server.FindTask(title)!.AssigneeId == "4");

            //送る列は 1 つずつ順に処理するので、担当者を変えた分の結果が出た時点で、内容だけの更新の分は済んでいる (= 何も出ていない)
            Assert.That(_server.WaitNotification(id, 1).Outcome, Is.EqualTo("Sent"));
            Assert.That(_server.Notifications(id), Has.Count.EqualTo(2));
            Assert.That(_mock.Mock.Messages.Select(e => e.Recipient), Is.EqualTo(new[] { Suzuki }));
        }

        [TestCase("田中 次郎", "no Slack member ID")]
        [TestCase("加藤 三郎", "no Slack member ID")]
        [TestCase("山田 太郎", "self")]
        public void SlackメンバーIDの無い人と自分を担当者にしても送らず保存はできる(string assignee, string reason)
        {
            _screen.LoginAs("yamada");
            var title = Unique("送らない");

            var id = _screen.Create(title, assignee, "内容");

            Assert.That(_server.WaitNotification(id), Is.EqualTo(("Skipped", reason)));
            Assert.That(_mock.Mock.Messages, Is.Empty);
            Assert.That(_server.FindTask(title), Is.Not.Null);
            _screen.AssertNoErrorOnScreen();
        }

        [Test]
        public void 担当者の無いタスクは送らない()
        {
            _screen.LoginAs("yamada");
            var title = Unique("担当者なし");
            _screen.Create(title, null, "内容");

            //担当者の無いタスクは送る列に入れない。後から送る分が済めば、それより前の分も済んでいる
            var next = _screen.Create(Unique("後の分"), "佐藤 花子", "内容");
            Assert.That(_server.WaitNotification(next).Outcome, Is.EqualTo("Sent"));
            Assert.That(_server.Notifications(_server.FindTask(title)!.Id), Is.Empty);
            Assert.That(_mock.Mock.Messages.Select(e => e.Recipient), Is.EqualTo(new[] { Sato }));
        }

        static readonly Dictionary<string, (Action<MockServer> Arrange, string Outcome, int Posted)> SlackFailures = new()
        {
            //トークンが取り消された
            ["トークンの取り消し"] = (m => m.Mock.RevokeToken(m.Mock.DefaultToken), "Failed", 0),
            //回数の上限で 60 秒より長く待てと言われた (待たずに諦める)
            ["回数の上限"] = (m => m.Mock.RateLimitNext(120, 1, "chat.postMessage"), "Failed", 0),
            //投稿を受け付けた後に切れた (届いたかどうか分からない。送り直さない)
            ["投稿の後の切断"] = (m => m.Mock.DisconnectAfterPost(), "Unknown", 1),
        };

        static IEnumerable<string> SlackFailureCases() => SlackFailures.Keys;

        [TestCaseSource(nameof(SlackFailureCases))]
        public void Slackに送れなくてもタスクは保存され画面に失敗は出ない(string name)
        {
            var (arrange, outcome, posted) = SlackFailures[name];
            _screen.LoginAs("yamada");
            arrange(_mock);
            var title = Unique("障害");

            var id = _screen.Create(title, "佐藤 花子", "内容");

            Assert.That(_server.WaitNotification(id).Outcome, Is.EqualTo(outcome));
            Assert.That(_mock.Mock.Messages, Has.Count.EqualTo(posted));
            Assert.That(_server.FindTask(title)!.AssigneeId, Is.EqualTo("3"));
            _screen.AssertNoErrorOnScreen();
        }

        [Test]
        public void 保存に失敗したら送らない()
        {
            _screen.LoginAs("yamada");
            var detail = _screen.OpenNew();
            var body = Unique("件名なし");
            _screen.SelectAssignee(detail, "佐藤 花子");
            detail.Body.TextArea.Edit(body);

            //件名 (必須) が空なので保存できない
            detail.SubmitButton.Submit.Click();
            _driver.WaitUntil(() => _driver.FindElements(By.CssSelector(".is-invalid")).Count > 0);

            //件名を入れて保存し直す。送るのはこの 1 回分だけ
            var title = Unique("件名あり");
            detail.Title.Input.Edit(title);
            detail.SubmitButton.Submit.Click();
            var id = _driver.WaitUntil(() => _server.FindTask(title))!.Id;
            Assert.That(_server.WaitNotification(id).Outcome, Is.EqualTo("Sent"));
            Assert.That(_mock.Mock.Messages, Has.Count.EqualTo(1));
        }
    }
}
