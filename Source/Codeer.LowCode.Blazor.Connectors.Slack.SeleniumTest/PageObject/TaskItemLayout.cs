using Codeer.LowCode.Blazor.SeleniumDrivers;
using OpenQA.Selenium;
using Selenium.StandardControls;
using Selenium.StandardControls.PageObjectUtility;
using Selenium.StandardControls.TestAssistant.GeneratorToolKit;

namespace Codeer.LowCode.Blazor.Connectors.Slack.SeleniumTest.PageObject
{
    //タスク (Example/Design/Modules/TaskItem.mod.json)
    public class TaskItemDetailLayout : ComponentBase
    {
        public TextFieldDriver Title => this.GetField("Title").Wait();
        public LinkFieldDriver<AppUserListLayout, ComponentBase> Assignee => this.GetField("Assignee").Wait();
        public TextFieldDriver Body => this.GetField("Body").Wait();
        public SubmitButtonFieldDriver SubmitButton => this.GetField("SubmitButton").Wait();

        public TaskItemDetailLayout(IWebElement element) : base(element) { }

        public static implicit operator TaskItemDetailLayout(ElementFinder finder) => finder.Find<TaskItemDetailLayout>();
    }

    public class TaskItemListLayout : ListLayoutBase
    {
        public TextFieldDriver Title => this.GetField("Title").Wait();

        public TaskItemListLayout(IWebElement element) : base(element) { }

        public static implicit operator TaskItemListLayout(ElementFinder finder) => finder.Find<TaskItemListLayout>();
    }

    //担当者を選ぶダイアログの一覧の行 (Example/Design/Modules/AppUser.mod.json の一覧のレイアウト)
    public class AppUserListLayout : ListLayoutBase
    {
        public TextFieldDriver DisplayName => this.GetField("表示名").Wait();

        public AppUserListLayout(IWebElement element) : base(element) { }

        public static implicit operator AppUserListLayout(ElementFinder finder) => finder.Find<AppUserListLayout>();
    }

    public class TaskItemDetailPage : DetailPage<TaskItemDetailLayout>
    {
        public TaskItemDetailPage(IWebDriver driver) : base(driver) { }
    }

    public class TaskItemListPage : ListPage<TaskItemListLayout, ComponentBase>
    {
        public TaskItemListPage(IWebDriver driver) : base(driver) { }
    }

    public static class TaskItemPageExtensions
    {
        [PageObjectIdentify(UrlCompareType.Contains, "/TaskItem/")]
        public static TaskItemDetailPage AttachTaskItemDetailPage(this IWebDriver driver)
        {
            driver.WaitForUrl(UrlCompareType.Contains, "/TaskItem/");
            return new TaskItemDetailPage(driver);
        }

        [PageObjectIdentify(UrlCompareType.IgnoreQueryEndsWith, "/TaskItem")]
        public static TaskItemListPage AttachTaskItemListPage(this IWebDriver driver)
        {
            driver.WaitForUrl(UrlCompareType.IgnoreQueryEndsWith, "/TaskItem");
            return new TaskItemListPage(driver);
        }
    }
}
