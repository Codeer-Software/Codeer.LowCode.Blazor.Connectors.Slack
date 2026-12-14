using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.Logging;
using Slack.Mock;

namespace Codeer.LowCode.Blazor.Connectors.Slack.SeleniumTest.Harness
{
    /// <summary>
    /// Slack (Web API) のモックを Kestrel で 127.0.0.1 の空きポートに立てる (Web アプリは別プロセスなので実ポートで待ち受ける)。
    /// データはテストのプロセスの中 (<see cref="Mock"/>) にあり、テストは届いた DM をここで確かめる。
    /// </summary>
    public sealed class MockServer : IAsyncDisposable
    {
        readonly WebApplication _app;

        public MockSlack Mock { get; }
        /// <summary>Web アプリの設定 Slack:ApiUrl に渡す URL (末尾は /api/)。</summary>
        public string ApiUrl { get; }

        MockServer(WebApplication app, MockSlack mock, string apiUrl)
        {
            _app = app;
            Mock = mock;
            ApiUrl = apiUrl;
        }

        /// <summary>付いている mock-data.json の初期データで起動する。</summary>
        public static async Task<MockServer> StartAsync()
        {
            var mock = MockSlack.FromFile(Path.Combine(AppContext.BaseDirectory, "mock-data.json"));
            var url = $"http://127.0.0.1:{FreePort.Get()}";
            var builder = WebApplication.CreateBuilder(new WebApplicationOptions { EnvironmentName = "Testing" });
            builder.WebHost.UseUrls(url);
            builder.Logging.ClearProviders();
            var app = builder.Build();
            app.MapMockSlack(mock);
            await app.StartAsync();
            return new MockServer(app, mock, url + "/api/");
        }

        /// <summary>Web アプリに渡す Slack の設定 (環境変数の名前 → 値)。トークンはモックの架空のもの。</summary>
        public Dictionary<string, string> AppSettings(bool lookupByEmail = false) => new()
        {
            ["Slack__ApiUrl"] = ApiUrl,
            ["Slack__ExpectedTeamId"] = Mock.TeamId,
            ["Slack__BotToken"] = Mock.DefaultToken,
            ["Slack__LookupByEmail"] = lookupByEmail ? "true" : "false",
        };

        /// <summary>member (メンバー ID) の DM に届いたメッセージ。</summary>
        public List<MockPostedMessage> MessagesTo(string member) => Mock.Messages.Where(e => e.Recipient == member).ToList();

        public async ValueTask DisposeAsync()
        {
            await _app.StopAsync();
            await _app.DisposeAsync();
        }
    }
}
