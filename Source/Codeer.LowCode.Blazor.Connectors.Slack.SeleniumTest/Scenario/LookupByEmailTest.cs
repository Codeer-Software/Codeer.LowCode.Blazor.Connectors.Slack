using Codeer.LowCode.Blazor.Connectors.Slack.SeleniumTest.Harness;
using OpenQA.Selenium;

namespace Codeer.LowCode.Blazor.Connectors.Slack.SeleniumTest.Scenario
{
    /// <summary>
    /// 設定 Slack:LookupByEmail が true のとき、担当者の SlackメンバーID が空ならメールアドレスで Slack のメンバー ID を引いて送る。
    /// 設定を変えた Web アプリを、このクラスの間だけ別に立てる (モックと Chrome もこのクラスのもの)。
    /// </summary>
    public class LookupByEmailTest
    {
        MockServer _mock = default!;
        AppServer _server = default!;
        IWebDriver _driver = default!;
        TaskScreen _screen = default!;

        [OneTimeSetUp]
        public async Task OneTimeSetUp()
        {
            _mock = await MockServer.StartAsync();
            _server = await AppServer.StartAsync(_mock.AppSettings(lookupByEmail: true));
            _driver = WebDriverManager.CreateChrome();
            _screen = new TaskScreen(_driver, _server);
        }

        [OneTimeTearDown]
        public async Task OneTimeTearDown()
        {
            _driver?.Quit();
            _driver?.Dispose();
            _server?.Dispose();
            if (_mock != null) await _mock.DisposeAsync();
        }

        [SetUp]
        public void SetUp() => _mock.Mock.Reset();

        [TearDown]
        public void TearDown() => WebDriverManager.FailedCleanup(_driver, _server);

        static string Unique(string prefix) => prefix + "-" + Guid.NewGuid().ToString("N")[..8];

        [Test]
        public void メールアドレスがSlackの利用者と同じならその人のDMに届く()
        {
            _screen.LoginAs("yamada");
            var title = Unique("メールで引く");

            //田中 次郎 は SlackメンバーID が空で、メールアドレスがモックの W0MOCK004 と同じ
            var id = _screen.Create(title, "田中 次郎", "内容");

            Assert.That(_server.WaitNotification(id).Outcome, Is.EqualTo("Sent"));
            Assert.That(_mock.Mock.Messages.Select(e => e.Recipient), Is.EqualTo(new[] { "W0MOCK004" }));
            Assert.That(_mock.Mock.Calls, Does.Contain("users.lookupByEmail"));
        }

        [Test]
        public void メールアドレスがSlackにいなければ送らず保存はできる()
        {
            _screen.LoginAs("yamada");
            var title = Unique("メールで引けない");

            var id = _screen.Create(title, "加藤 三郎", "内容");

            Assert.That(_server.WaitNotification(id), Is.EqualTo(("Skipped", "no Slack user with the email")));
            Assert.That(_mock.Mock.Messages, Is.Empty);
            Assert.That(_server.FindTask(title), Is.Not.Null);
            _screen.AssertNoErrorOnScreen();
        }

        [Test]
        public void SlackメンバーIDがあればメールアドレスでは引かない()
        {
            _screen.LoginAs("yamada");
            var id = _screen.Create(Unique("IDで送る"), "佐藤 花子", "内容");

            Assert.That(_server.WaitNotification(id).Outcome, Is.EqualTo("Sent"));
            Assert.That(_mock.Mock.Messages.Select(e => e.Recipient), Is.EqualTo(new[] { "U0MOCK002" }));
            Assert.That(_mock.Mock.Calls, Does.Not.Contain("users.lookupByEmail"));
        }
    }
}
