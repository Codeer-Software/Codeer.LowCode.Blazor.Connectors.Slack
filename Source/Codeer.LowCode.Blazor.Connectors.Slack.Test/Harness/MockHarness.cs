using Codeer.LowCode.Blazor.Connectors.Slack.Server;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Logging;
using Slack.Mock;

namespace Codeer.LowCode.Blazor.Connectors.Slack.Test.Harness
{
    /// <summary>
    /// モック (Slack.Mock) をプロセスの中で立て (実ポートは開かない)、本物の <see cref="SlackNotifier"/> をつなぐ。
    /// データは mock-data.json (架空のワークスペース。テストごとに作り直す)。
    /// </summary>
    public sealed class MockHarness : IAsyncDisposable
    {
        public const string ApiUrl = "http://localhost/api/";

        //mock-data.json の値
        public const string Token = "mock-bot-token-not-a-real-secret";
        public const string ChatWriteOnlyToken = "mock-bot-token-chat-write-only";
        public const string WithoutEmailScopeToken = "mock-bot-token-without-email-scope";
        public const string TeamId = "T0MOCK0001";
        public const string Yamada = "U0MOCK001";
        public const string Sato = "U0MOCK002";
        public const string Suzuki = "U0MOCK003";
        public const string Tanaka = "W0MOCK004";
        public const string Retired = "U0MOCK009";
        public const string Bot = "U0MOCKBOT";

        WebApplication _app = null!;
        public MockSlack Mock { get; private set; } = null!;
        public HttpMessageHandler Handler { get; private set; } = null!;

        /// <summary>やり直しで待とうとした時間 (実際には待たない)。</summary>
        public List<TimeSpan> Delays { get; } = new();

        /// <summary>待とうとしたときに呼ぶ処理 (モックの時刻を進めるなど)。</summary>
        public Action<TimeSpan>? OnDelay { get; set; }

        MockHarness() { }

        public static string DataPath => Path.Combine(AppContext.BaseDirectory, "mock-data.json");

        public static async Task<MockHarness> StartAsync()
        {
            var h = new MockHarness { Mock = MockSlack.FromFile(DataPath) };
            var builder = WebApplication.CreateBuilder(new WebApplicationOptions { EnvironmentName = "Testing" });
            builder.WebHost.UseTestServer();
            builder.Logging.ClearProviders();
            h._app = builder.Build();
            h._app.MapMockSlack(h.Mock);
            await h._app.StartAsync();
            h.Handler = new AbortAsHttpRequestExceptionHandler(h._app.GetTestServer().CreateHandler());
            return h;
        }

        public async ValueTask DisposeAsync()
        {
            await _app.StopAsync();
            await _app.DisposeAsync();
        }

        /// <summary>モックにつないだ本物の通知の部品 (待ち時間は記録するだけ)。</summary>
        public SlackNotifier CreateNotifier(Action<SlackNotificationSettings>? edit = null)
        {
            var settings = new SlackNotificationSettings { BotToken = Token, ExpectedTeamId = TeamId, ApiUrl = ApiUrl };
            edit?.Invoke(settings);
            return new SlackNotifier(settings, Handler)
            {
                Delay = e =>
                {
                    lock (Delays) Delays.Add(e);
                    OnDelay?.Invoke(e);
                    return Task.CompletedTask;
                },
            };
        }

        /// <summary>モックを直接呼ぶ HttpClient (確かめる道具の /mock/... とモックそのもののテスト用)。</summary>
        public HttpClient CreateClient() => new(Handler, false) { BaseAddress = new Uri("http://localhost/") };

        public int CallCount(string method) => Mock.Calls.Count(e => e == method);
    }

    /// <summary>
    /// TestServer はサーバーが接続を切ると OperationCanceledException を投げる。実際の通信で接続が切れたときと同じ HttpRequestException にする。
    /// </summary>
    sealed class AbortAsHttpRequestExceptionHandler : DelegatingHandler
    {
        public AbortAsHttpRequestExceptionHandler(HttpMessageHandler inner) : base(inner) { }

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            try
            {
                return await base.SendAsync(request, cancellationToken);
            }
            catch (Exception e) when (e is not HttpRequestException && !cancellationToken.IsCancellationRequested)
            {
                throw new HttpRequestException("The connection was closed by the server: " + e.Message, e);
            }
        }
    }
}
