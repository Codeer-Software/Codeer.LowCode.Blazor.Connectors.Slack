using System.Globalization;
using System.Net;
using System.Text;
using System.Text.Json.Nodes;

namespace Codeer.LowCode.Blazor.Connectors.Slack.Test.Harness
{
    /// <summary>記録した 1 つの要求。</summary>
    public class RecordedRequest
    {
        public string Method { get; init; } = string.Empty;
        public string Url { get; init; } = string.Empty;
        /// <summary>Slack のメソッドの名前 (URL の最後の部分。auth.test など)。</summary>
        public string ApiMethod { get; init; } = string.Empty;
        /// <summary>要求のヘッダーと本文のヘッダー (Content-Type など)。</summary>
        public Dictionary<string, string> Headers { get; } = new(StringComparer.OrdinalIgnoreCase);
        public string Body { get; init; } = string.Empty;

        public JsonObject Json => JsonNode.Parse(Body)!.AsObject();

        /// <summary>form (a=1&amp;b=2) の本文の値。</summary>
        public Dictionary<string, string> Form => Body.Split('&', StringSplitOptions.RemoveEmptyEntries)
            .Select(e => e.Split('=', 2))
            .ToDictionary(e => Uri.UnescapeDataString(e[0]), e => e.Length < 2 ? string.Empty : Uri.UnescapeDataString(e[1]));
        public string? Header(string name) => Headers.TryGetValue(name, out var v) ? v : null;

        public override string ToString() => Method + " " + ApiMethod;
    }

    /// <summary>
    /// Slack の Web API の偽物 (HttpMessageHandler)。実物の代わりではなく、送った要求の形とエラーの扱いを確かめるためのもの。
    /// 要求を記録し、台本 (<see cref="Override"/>・<see cref="Throw"/>) が無ければ成功を返す:
    /// auth.test = team_id <see cref="TeamId"/> / conversations.open = "D" + 利用者の ID / chat.postMessage = channel と、1 つずつ増える ts /
    /// users.lookupByEmail = <see cref="Emails"/> にあればその ID、無ければ users_not_found。
    /// </summary>
    public class FakeSlack : HttpMessageHandler
    {
        readonly object _lock = new();
        readonly List<(Func<RecordedRequest, bool> Match, Func<RecordedRequest, HttpResponseMessage> Respond, int Remaining)> _overrides = new();
        int _ts = 100;

        /// <summary>auth.test が返す team_id。</summary>
        public string TeamId { get; set; } = "T0FAKE001";

        /// <summary>auth.test が返す enterprise_id (null なら付けない)。</summary>
        public string? EnterpriseId { get; set; }

        /// <summary>users.lookupByEmail が引けるメールアドレス → メンバー ID。</summary>
        public Dictionary<string, string> Emails { get; } = new(StringComparer.OrdinalIgnoreCase);

        public List<RecordedRequest> Requests
        {
            get { lock (_lock) return _requests.ToList(); }
        }

        readonly List<RecordedRequest> _requests = new();

        /// <summary>メソッドの名前 (auth.test など) で絞った要求。</summary>
        public List<RecordedRequest> Calls(string apiMethod) => Requests.Where(e => e.ApiMethod == apiMethod).ToList();

        /// <summary>条件に合う要求に、times 回だけ別の応答を返す。</summary>
        public void Override(Func<RecordedRequest, bool> match, Func<RecordedRequest, HttpResponseMessage> respond, int times = 1)
        {
            lock (_lock) _overrides.Add((match, respond, times));
        }

        /// <summary>メソッドの名前が apiMethod の要求に、times 回だけ別の応答を返す。</summary>
        public void Override(string apiMethod, Func<HttpResponseMessage> respond, int times = 1)
            => Override(e => e.ApiMethod == apiMethod, _ => respond(), times);

        /// <summary>メソッドの名前が apiMethod の要求で、times 回だけ例外を投げる (通信の失敗)。</summary>
        public void Throw(string apiMethod, Func<Exception> exception, int times = 1)
            => Override(e => e.ApiMethod == apiMethod, _ => throw exception(), times);

        public static HttpResponseMessage Json(HttpStatusCode code, JsonNode body)
            => new(code) { Content = new StringContent(body.ToJsonString(), Encoding.UTF8, "application/json") };

        public static HttpResponseMessage Text(HttpStatusCode code, string body, string contentType = "text/html")
            => new(code) { Content = new StringContent(body, Encoding.UTF8, contentType) };

        /// <summary>HTTP 200 の ok:false。</summary>
        public static HttpResponseMessage Error(string error, JsonObject? extra = null)
        {
            var body = new JsonObject { ["ok"] = false, ["error"] = error };
            foreach (var property in extra?.ToList() ?? new())
            {
                extra!.Remove(property.Key);
                body[property.Key] = property.Value;
            }
            return Json(HttpStatusCode.OK, body);
        }

        /// <summary>429 (Retry-After: seconds 秒。null なら付けない)。</summary>
        public static HttpResponseMessage RateLimited(int? seconds)
        {
            var response = Json((HttpStatusCode)429, new JsonObject { ["ok"] = false, ["error"] = "ratelimited" });
            if (seconds is { } s) response.Headers.RetryAfter = new System.Net.Http.Headers.RetryConditionHeaderValue(TimeSpan.FromSeconds(s));
            return response;
        }

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var body = request.Content == null ? string.Empty : await request.Content.ReadAsStringAsync(cancellationToken);
            var uri = request.RequestUri!;
            var recorded = new RecordedRequest
            {
                Method = request.Method.Method,
                Url = uri.AbsoluteUri,
                ApiMethod = uri.AbsolutePath[(uri.AbsolutePath.LastIndexOf('/') + 1)..],
                Body = body,
            };
            foreach (var header in request.Headers) recorded.Headers[header.Key] = string.Join(", ", header.Value);
            if (request.Content != null)
            {
                foreach (var header in request.Content.Headers) recorded.Headers[header.Key] = string.Join(", ", header.Value);
            }

            Func<RecordedRequest, HttpResponseMessage>? respond = null;
            lock (_lock)
            {
                _requests.Add(recorded);
                for (var i = 0; i < _overrides.Count; i++)
                {
                    var o = _overrides[i];
                    if (!o.Match(recorded)) continue;
                    respond = o.Respond;
                    if (o.Remaining <= 1) _overrides.RemoveAt(i);
                    else _overrides[i] = (o.Match, o.Respond, o.Remaining - 1);
                    break;
                }
            }
            if (respond != null) return respond(recorded);

            switch (recorded.ApiMethod)
            {
                case "auth.test":
                    var auth = new JsonObject { ["ok"] = true, ["url"] = "https://fake.example.invalid/", ["team"] = "Fake", ["user"] = "bot", ["team_id"] = TeamId, ["user_id"] = "U0FAKEBOT" };
                    if (EnterpriseId != null) auth["enterprise_id"] = EnterpriseId;
                    return Json(HttpStatusCode.OK, auth);
                case "conversations.open":
                    var user = recorded.Json["users"]!.GetValue<string>();
                    return Json(HttpStatusCode.OK, new JsonObject { ["ok"] = true, ["channel"] = new JsonObject { ["id"] = "D" + user } });
                case "chat.postMessage":
                    int ts;
                    lock (_lock) ts = _ts++;
                    var json = recorded.Json;
                    return Json(HttpStatusCode.OK, new JsonObject
                    {
                        ["ok"] = true,
                        ["channel"] = json["channel"]!.GetValue<string>(),
                        //末尾の 0 が落ちないこと (文字のまま扱うこと) を確かめるため、6 桁目を 0 にする
                        ["ts"] = "1700000000." + (ts * 10).ToString("D6", CultureInfo.InvariantCulture),
                        ["message"] = new JsonObject { ["text"] = json["text"]!.GetValue<string>() },
                    });
                case "users.lookupByEmail":
                    return Emails.TryGetValue(recorded.Form.GetValueOrDefault("email") ?? string.Empty, out var found)
                        ? Json(HttpStatusCode.OK, new JsonObject { ["ok"] = true, ["user"] = new JsonObject { ["id"] = found, ["deleted"] = false, ["is_bot"] = false } })
                        : Error("users_not_found");
                default:
                    return Json(HttpStatusCode.OK, new JsonObject { ["ok"] = false, ["error"] = "unknown_method" });
            }
        }
    }
}
