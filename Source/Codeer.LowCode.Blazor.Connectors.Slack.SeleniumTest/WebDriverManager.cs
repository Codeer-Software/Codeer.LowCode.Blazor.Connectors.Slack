using Codeer.LowCode.Blazor.Connectors.Slack.SeleniumTest.Harness;
using NUnit.Framework.Interfaces;
using OpenQA.Selenium;
using OpenQA.Selenium.Chrome;
using Selenium.StandardControls;

namespace Codeer.LowCode.Blazor.Connectors.Slack.SeleniumTest
{
    /// <summary>
    /// シナリオ (Scenario) 全体で 1 つずつ: Slack のモック (このプロセスの中)・Example の Web アプリ (別プロセス)・Chrome (ヘッドレス)。
    /// 起動と停止は Scenario の SetUpFixture (ScenarioSetUp) から呼ぶ。設定を変えて起動するテスト (LookupByEmailTest) は自分で起動する。
    /// 終わったら、ここで起動したものだけを止める。
    /// </summary>
    public static class WebDriverManager
    {
        /// <summary>画面の変化を待つ上限。超えたらフリーズとみなして失敗にする。</summary>
        public static readonly TimeSpan WaitTimeout = TimeSpan.FromSeconds(30);

        static MockServer? _mock;
        static AppServer? _server;
        static IWebDriver? _driver;

        public static MockServer Mock => _mock ?? throw new InvalidOperationException("not started");
        public static IWebDriver Driver => _driver ?? throw new InvalidOperationException("not started");
        public static AppServer Server => _server ?? throw new InvalidOperationException("not started");

        public static async Task StartAsync()
        {
            Settings.DefaultWaitTime = WaitTimeout;
            _mock = await MockServer.StartAsync();
            _server = await AppServer.StartAsync(_mock.AppSettings());
            _driver = CreateChrome();
        }

        public static async Task StopAsync()
        {
            if (_driver != null)
            {
                _driver.Quit();
                _driver.Dispose();
                _driver = null;
            }
            _server?.Dispose();
            _server = null;
            if (_mock != null) await _mock.DisposeAsync();
            _mock = null;
        }

        /// <summary>ヘッドレスの Chrome。Selenium Manager がインストール済み Chrome に合う chromedriver を自動取得する。</summary>
        public static IWebDriver CreateChrome()
        {
            var options = new ChromeOptions();
            options.AddArgument("--headless=new");
            options.AddArgument("--window-size=1600,1000");
            //パスワードの保存・漏洩の確認の吹き出しを出さない (出ているあいだ画面への入力が届かない)
            options.AddUserProfilePreference("credentials_enable_service", false);
            options.AddUserProfilePreference("profile.password_manager_enabled", false);
            options.AddUserProfilePreference("profile.password_manager_leak_detection", false);
            return new ChromeDriver(options);
        }

        /// <summary>userName でログインし直す (パスワードはユーザー識別名と同じ。Example/Data/main.sql)。</summary>
        public static void LoginAs(IWebDriver driver, string baseUrl, string userName)
        {
            //Cookie を消してログイン画面から入る (前のテストのログインを持ち越さない)
            driver.Url = baseUrl + "/login.html";
            driver.Manage().Cookies.DeleteAllCookies();
            driver.Url = baseUrl + "/login.html";
            //ログインの入力欄は、ログインの方法を問い合わせてから出る
            driver.WaitUntil(() => driver.FindElement(By.Id("Id")).Displayed && driver.FindElement(By.Id("LoginButton")).Enabled);
            driver.AttachLoginForm().Login(userName, userName);
            driver.WaitUntil(() => !driver.Url.Contains("login.html", StringComparison.OrdinalIgnoreCase));
            WaitLoading(driver);
        }

        /// <summary>driver で baseUrl のアプリのページ内の URL へ移動する ("/Main/TaskItem" のようにルート相対で渡す)。</summary>
        public static void Navigate(IWebDriver driver, string baseUrl, string relativePath)
        {
            driver.Url = baseUrl + "/" + relativePath.TrimStart('/');
            WaitLoading(driver);
        }

        /// <summary>ローディング表示 (backdrop) が無くなるまで待つ。</summary>
        public static void WaitLoading(IWebDriver driver)
            => driver.WaitUntil(() => driver.FindElements(By.ClassName("backdrop")).Count == 0);

        /// <summary>失敗したらスクリーンショット (driver) とサーバーの出力 (server) を残す。各テストの [TearDown] から呼ぶ。</summary>
        public static void FailedCleanup(IWebDriver? driver, AppServer? server)
        {
            if (TestContext.CurrentContext.Result.Outcome.Status != TestStatus.Failed) return;
            try
            {
                if (driver is ITakesScreenshot shot)
                {
                    var dir = Path.Combine(AppContext.BaseDirectory, "TestResults");
                    Directory.CreateDirectory(dir);
                    var name = string.Join("_", TestContext.CurrentContext.Test.FullName.Split(Path.GetInvalidFileNameChars()));
                    var path = Path.Combine(dir, $"{name}_{DateTime.Now:yyyyMMdd_HHmmss}.png");
                    shot.GetScreenshot().SaveAsFile(path);
                    TestContext.AddTestAttachment(path);
                }
                TestContext.Out.WriteLine("URL: " + driver?.Url);
            }
            catch (WebDriverException) { }
            if (server != null) TestContext.Out.WriteLine(server.Log);
        }
    }
}
