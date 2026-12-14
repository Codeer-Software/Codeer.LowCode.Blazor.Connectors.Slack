using Codeer.LowCode.Blazor.Connectors.Slack.Server;
using System.Globalization;
using System.Net;
using System.Net.Sockets;
using System.Text;

namespace Codeer.LowCode.Blazor.Connectors.Slack.Test
{
    /// <summary>
    /// 既定の HTTP の送信 (SocketsHttpHandler) を通すテスト。このマシンだけで待ち受ける生の HTTP のサーバー (一時的なポート) を相手にする。
    /// 偽物のハンドラーでは確かめられないもの (リダイレクトに従わない・タイムアウト) を見る。
    /// </summary>
    public class DefaultHandlerTest
    {
        /// <summary>要求のパスごとに応答を返す、最小の HTTP/1.1 のサーバー (1 つの接続で 1 つの要求)。</summary>
        sealed class LoopbackServer : IDisposable
        {
            readonly TcpListener _listener = new(IPAddress.Loopback, 0);
            readonly Func<string, string?> _respond;
            readonly CancellationTokenSource _stop = new();
            readonly List<string> _paths = new();

            public LoopbackServer(Func<string, string?> respond)
            {
                _respond = respond;
                _listener.Start();
                _ = Task.Run(AcceptAsync);
            }

            public int Port => ((IPEndPoint)_listener.LocalEndpoint).Port;
            public List<string> Paths { get { lock (_paths) return _paths.ToList(); } }

            async Task AcceptAsync()
            {
                while (!_stop.IsCancellationRequested)
                {
                    TcpClient client;
                    try
                    {
                        client = await _listener.AcceptTcpClientAsync(_stop.Token);
                    }
                    catch (Exception)
                    {
                        return;
                    }
                    _ = Task.Run(() => HandleAsync(client));
                }
            }

            async Task HandleAsync(TcpClient client)
            {
                using (client)
                {
                    var stream = client.GetStream();
                    var buffer = new List<byte>();
                    var chunk = new byte[4096];
                    int headerEnd;
                    while ((headerEnd = IndexOfHeaderEnd(buffer)) < 0)
                    {
                        var read = await stream.ReadAsync(chunk);
                        if (read == 0) return;
                        buffer.AddRange(chunk.AsSpan(0, read).ToArray());
                    }
                    var header = Encoding.ASCII.GetString(buffer.GetRange(0, headerEnd).ToArray());
                    var lines = header.Split("\r\n");
                    var path = lines[0].Split(' ')[1];
                    var length = lines.Where(e => e.StartsWith("Content-Length:", StringComparison.OrdinalIgnoreCase))
                        .Select(e => int.Parse(e["Content-Length:".Length..].Trim(), CultureInfo.InvariantCulture)).FirstOrDefault();
                    while (buffer.Count < headerEnd + 4 + length)
                    {
                        var read = await stream.ReadAsync(chunk);
                        if (read == 0) return;
                        buffer.AddRange(chunk.AsSpan(0, read).ToArray());
                    }
                    lock (_paths) _paths.Add(path);
                    var response = _respond(path);
                    //null は応答しない (タイムアウトの確かめ用。止めるまで接続を持ったまま)
                    if (response == null)
                    {
                        try { await Task.Delay(Timeout.Infinite, _stop.Token); } catch (OperationCanceledException) { }
                        return;
                    }
                    await stream.WriteAsync(Encoding.UTF8.GetBytes(response));
                }
            }

            static int IndexOfHeaderEnd(List<byte> buffer)
            {
                for (var i = 0; i + 3 < buffer.Count; i++)
                {
                    if (buffer[i] == '\r' && buffer[i + 1] == '\n' && buffer[i + 2] == '\r' && buffer[i + 3] == '\n') return i;
                }
                return -1;
            }

            public void Dispose()
            {
                _stop.Cancel();
                _listener.Stop();
            }
        }

        static string Json(string body)
        {
            var bytes = Encoding.UTF8.GetByteCount(body);
            return $"HTTP/1.1 200 OK\r\nContent-Type: application/json; charset=utf-8\r\nContent-Length: {bytes}\r\nConnection: close\r\n\r\n{body}";
        }

        //auth.test と conversations.open には成功を返し、投稿は postMessage で決める
        static Func<string, string?> Script(Func<string?> postMessage) => path => path switch
        {
            "/api/auth.test" => Json("{\"ok\":true,\"team_id\":\"T0LOOP001\"}"),
            "/api/conversations.open" => Json("{\"ok\":true,\"channel\":{\"id\":\"D0LOOP001\"}}"),
            "/api/chat.postMessage" => postMessage(),
            _ => Json("{\"ok\":true,\"channel\":\"D0LOOP001\",\"ts\":\"1.000000\"}"),
        };

        static SlackNotifier CreateNotifier(LoopbackServer server, int timeoutSeconds = 100)
            => new(new SlackNotificationSettings
            {
                BotToken = "fake-bot-token-for-tests",
                ExpectedTeamId = "T0LOOP001",
                ApiUrl = $"http://127.0.0.1:{server.Port}/api/",
                TimeoutSeconds = timeoutSeconds,
            });

        static SlackDirectMessage Message() => new() { RecipientUserId = "U0LOOP001", Text = "test" };

        [Test]
        public async Task 既定の送信で届く()
        {
            using var server = new LoopbackServer(Script(() => Json("{\"ok\":true,\"channel\":\"D0LOOP001\",\"ts\":\"1700000000.000100\"}")));

            var result = await CreateNotifier(server).SendAsync(Message());

            Assert.That((result.Status, result.Ts), Is.EqualTo((SlackNotificationStatus.Sent, "1700000000.000100")), result.Message);
        }

        [Test]
        public async Task 既定の送信はリダイレクトに従わない()
        {
            using var server = new LoopbackServer(_ => Json("{}"));
            using var redirecting = new LoopbackServer(Script(() =>
                $"HTTP/1.1 302 Found\r\nLocation: http://127.0.0.1:{server.Port}/elsewhere\r\nContent-Length: 0\r\nConnection: close\r\n\r\n"));

            var result = await CreateNotifier(redirecting).SendAsync(Message());

            Assert.That((result.Status, result.ErrorKind), Is.EqualTo((SlackNotificationStatus.Unknown, (SlackErrorKind?)SlackErrorKind.WriteResultUnknown)), result.Message);
            Assert.That(result.Message, Does.Contain("Redirects are not followed"));
            Assert.That(server.Paths, Is.Empty);
        }

        [Test]
        public async Task 投稿の応答がタイムアウトしたら結果不明で送り直さない()
        {
            using var server = new LoopbackServer(Script(() => null));

            var result = await CreateNotifier(server, timeoutSeconds: 1).SendAsync(Message());

            Assert.That((result.Status, result.ErrorKind), Is.EqualTo((SlackNotificationStatus.Unknown, (SlackErrorKind?)SlackErrorKind.WriteResultUnknown)), result.Message);
            Assert.That(server.Paths.Count(e => e == "/api/chat.postMessage"), Is.EqualTo(1));
        }

        [Test]
        public async Task つながらなければ何も投稿せずに失敗で返す()
        {
            //ポートを取ってすぐ閉じる (接続を拒まれる)
            var listener = new TcpListener(IPAddress.Loopback, 0);
            listener.Start();
            var port = ((IPEndPoint)listener.LocalEndpoint).Port;
            listener.Stop();
            var notifier = new SlackNotifier(new SlackNotificationSettings { BotToken = "fake-bot-token-for-tests", ExpectedTeamId = "T0LOOP001", ApiUrl = $"http://127.0.0.1:{port}/api/" })
            {
                Delay = _ => Task.CompletedTask,
            };

            var result = await notifier.SendAsync(Message());

            //auth.test が 4 回つながらない (投稿まで進まない)
            Assert.That((result.Status, result.ErrorKind), Is.EqualTo((SlackNotificationStatus.Failed, (SlackErrorKind?)SlackErrorKind.ServiceUnavailable)), result.Message);
        }
    }
}
