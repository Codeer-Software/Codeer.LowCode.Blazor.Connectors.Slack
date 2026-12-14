using Codeer.LowCode.Blazor.Connectors.Slack.SeleniumTest.Harness;
using Codeer.LowCode.Blazor.Connectors.Slack.SeleniumTest.PageObject;
using OpenQA.Selenium;

namespace Codeer.LowCode.Blazor.Connectors.Slack.SeleniumTest
{
    /// <summary>タスクの画面の操作 (作成・担当者の選択・保存) と、保存の結果の確かめ方 (DB)。</summary>
    public sealed class TaskScreen
    {
        readonly IWebDriver _driver;
        readonly AppServer _server;

        public TaskScreen(IWebDriver driver, AppServer server)
        {
            _driver = driver;
            _server = server;
        }

        public void LoginAs(string userName) => WebDriverManager.LoginAs(_driver, _server.BaseUrl, userName);

        /// <summary>一覧の新規作成から詳細を開く。</summary>
        public TaskItemDetailLayout OpenNew()
        {
            WebDriverManager.Navigate(_driver, _server.BaseUrl, "/Main/TaskItem");
            _driver.AttachTaskItemListPage().Create.Click();
            var detail = _driver.AttachTaskItemDetailPage().Detail;
            _driver.WaitUntil(() => detail.Title.Input.Element.Displayed);
            return detail;
        }

        /// <summary>タスクの詳細を URL で開く (件名が出るまで待つ)。</summary>
        public TaskItemDetailLayout Open(string id, string title)
        {
            WebDriverManager.Navigate(_driver, _server.BaseUrl, "/Main/TaskItem/" + id);
            var detail = _driver.AttachTaskItemDetailPage().Detail;
            _driver.WaitUntil(() => detail.Title.Input.Text == title);
            return detail;
        }

        /// <summary>担当者を選ぶ (検索のダイアログの一覧で表示名の行をダブルクリック)。</summary>
        public void SelectAssignee(TaskItemDetailLayout detail, string displayName)
        {
            detail.Assignee.Search.Click();
            var list = detail.Assignee.LinkList;
            var row = _driver.WaitUntil(() =>
            {
                var items = list.Items;
                for (var i = 0; i < items.Count; i++)
                {
                    var item = items.GetItem(i);
                    if (item.DisplayName.ReadOnlyText.Text == displayName) return item;
                }
                return null;
            })!;
            row.DisplayName.ReadOnlyText.DoubleClick();
            _driver.WaitUntil(() => _driver.FindElements(By.CssSelector("div.modal.show")).Count == 0);
            _driver.WaitUntil(() => detail.Assignee.Input.Text == displayName);
        }

        /// <summary>入力して保存し、DB に入るまで待って Id を返す。assignee が null なら担当者を選ばない。</summary>
        public string Create(string title, string? assignee, string body)
        {
            var detail = OpenNew();
            detail.Title.Input.Edit(title);
            if (assignee != null) SelectAssignee(detail, assignee);
            detail.Body.TextArea.Edit(body);
            detail.SubmitButton.Submit.Click();
            return _driver.WaitUntil(() => _server.FindTask(title))!.Id;
        }

        /// <summary>画面に失敗の表示 (エラーのトースト・MessageBox) が無いこと。</summary>
        public void AssertNoErrorOnScreen()
        {
            Assert.That(_driver.FindElements(By.CssSelector(".toast-error, .toast-warning")).Where(e => e.Displayed), Is.Empty);
            Assert.That(_driver.FindElements(By.CssSelector(".modal.show[data-system='message-box']")), Is.Empty);
        }
    }
}
