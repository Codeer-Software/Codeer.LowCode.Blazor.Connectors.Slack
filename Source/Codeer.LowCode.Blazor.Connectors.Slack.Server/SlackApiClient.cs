using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Codeer.LowCode.Blazor.Connectors.Slack.Server
{
    /// <summary>
    /// Slack の Web API への送信 (POST {ApiUrl}{メソッド}・JSON か form の本文・Bearer トークン)。やり直しとエラーの分類を受け持つ。
    /// リダイレクトには従わない (トークンをほかの宛先へ送らない)。メッセージにトークンと接続先のホスト名を入れない。
    /// </summary>
    sealed class SlackApiClient
    {
        const int MaxAttempts = 4;
        //待てと言われた時間がこれより長ければ待たずに失敗にする
        static readonly TimeSpan MaxRetryAfter = TimeSpan.FromSeconds(60);

        //HTTP 200 の ok:false の error の分類 (ここに無いものは InvalidRequest。internal_error・fatal_error は呼び出しの種類で変わるので別に見る)
        static readonly Dictionary<string, SlackErrorKind> ErrorKinds = new(StringComparer.Ordinal)
        {
            ["invalid_auth"] = SlackErrorKind.Authentication,
            ["not_authed"] = SlackErrorKind.Authentication,
            ["token_revoked"] = SlackErrorKind.Authentication,
            ["token_expired"] = SlackErrorKind.Authentication,
            ["account_inactive"] = SlackErrorKind.Authentication,
            ["missing_scope"] = SlackErrorKind.Forbidden,
            ["not_allowed_token_type"] = SlackErrorKind.Forbidden,
            ["no_permission"] = SlackErrorKind.Forbidden,
            ["access_denied"] = SlackErrorKind.Forbidden,
            ["team_access_not_granted"] = SlackErrorKind.Forbidden,
            ["ekm_access_denied"] = SlackErrorKind.Forbidden,
            ["user_not_found"] = SlackErrorKind.RecipientNotFound,
            ["users_not_found"] = SlackErrorKind.RecipientNotFound,
            ["user_disabled"] = SlackErrorKind.RecipientNotFound,
            ["user_not_visible"] = SlackErrorKind.RecipientNotFound,
            ["cannot_dm_bot"] = SlackErrorKind.RecipientNotFound,
            ["channel_not_found"] = SlackErrorKind.RecipientNotFound,
            ["is_archived"] = SlackErrorKind.RecipientNotFound,
            ["ratelimited"] = SlackErrorKind.ServiceUnavailable,
            ["service_unavailable"] = SlackErrorKind.ServiceUnavailable,
            ["request_timeout"] = SlackErrorKind.ServiceUnavailable,
        };

        readonly HttpClient _http;
        readonly Uri _apiUrl;
        readonly string _token;

        //テストで待ち時間を無くすための差し替え口
        internal Func<TimeSpan, Task> Delay { get; set; } = Task.Delay;

        /// <param name="handler">HTTP の送信を差し替えるとき (テスト)。null なら既定。</param>
        internal SlackApiClient(Uri apiUrl, string token, int timeoutSeconds, HttpMessageHandler? handler)
        {
            _apiUrl = apiUrl;
            _token = token;
            _http = handler == null
                ? new HttpClient(new SocketsHttpHandler { AllowAutoRedirect = false, UseCookies = false, PooledConnectionLifetime = TimeSpan.FromMinutes(5) })
                : new HttpClient(handler, false);
            _http.Timeout = TimeSpan.FromSeconds(timeoutSeconds);
        }

        //接続が出来る前の失敗 (名前の解決・接続・TLS・プロキシ)。要求は送られていない。分類の無い例外 (HTTP の送信を差し替えたときなど) は「送られたかもしれない」として扱う
        static bool IsNotSent(Exception e)
            => e is HttpRequestException { HttpRequestError: HttpRequestError.NameResolutionError or HttpRequestError.ConnectionError or HttpRequestError.SecureConnectionError or HttpRequestError.ProxyTunnelError };

        //通信の失敗・タイムアウト (呼び出し側が取り消したものは含めない)
        static bool IsTransport(Exception e, CancellationToken cancellationToken)
            => e is HttpRequestException || e is IOException || (e is TaskCanceledException && !cancellationToken.IsCancellationRequested);

        /// <summary>
        /// メソッドを呼ぶ。成功 (HTTP 200 の ok:true) は応答の JSON。失敗は SlackException。
        /// 429 はどのメソッドもやり直す (Retry-After だけ待つ。60 秒を超えるなら待たずに失敗)。
        /// 投稿でないもの (isPost が false。何度呼んでも同じ結果になるもの) は、通信の失敗・502 / 503 / 504 も 3 回までやり直す。
        /// 投稿は送り直さない: つながる前の失敗は「投稿していない」、送った後の失敗・5xx・3xx・読めない応答は「結果不明」。
        /// </summary>
        internal Task<JsonDocument> CallAsync(string method, JsonObject body, bool isPost, CancellationToken cancellationToken)
        {
            var bytes = Encoding.UTF8.GetBytes(body.ToJsonString());
            return CallCoreAsync(method, () =>
            {
                var content = new ByteArrayContent(bytes);
                content.Headers.ContentType = new MediaTypeHeaderValue("application/json") { CharSet = "utf-8" };
                return content;
            }, isPost, cancellationToken);
        }

        /// <summary>
        /// 引数を form (application/x-www-form-urlencoded) の本文で送る (JSON の本文を受け付けないメソッド用。値は URL に載せない)。
        /// 投稿でないもの (何度呼んでも同じ結果になるもの) として扱う。やり直しとエラーの扱いは <see cref="CallAsync"/> と同じ。
        /// </summary>
        internal Task<JsonDocument> CallFormAsync(string method, IReadOnlyDictionary<string, string> fields, CancellationToken cancellationToken)
        {
            var bytes = Encoding.UTF8.GetBytes(string.Join("&", fields.Select(e => Uri.EscapeDataString(e.Key) + "=" + Uri.EscapeDataString(e.Value))));
            return CallCoreAsync(method, () =>
            {
                var content = new ByteArrayContent(bytes);
                content.Headers.ContentType = new MediaTypeHeaderValue("application/x-www-form-urlencoded") { CharSet = "utf-8" };
                return content;
            }, false, cancellationToken);
        }

        async Task<JsonDocument> CallCoreAsync(string method, Func<HttpContent> createContent, bool isPost, CancellationToken cancellationToken)
        {
            for (var attempt = 1; ; attempt++)
            {
                int status;
                string? text;
                TimeSpan? retryAfter;
                using (var request = new HttpRequestMessage(HttpMethod.Post, new Uri(_apiUrl, method)))
                {
                    request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", _token);
                    request.Headers.Accept.ParseAdd("application/json");
                    //本文の無い要求は、切断の後に .NET が自動で送り直すことがある。どのメソッドにも本文 (無ければ {}) を付ける
                    request.Content = createContent();
                    try
                    {
                        using var response = await _http.SendAsync(request, cancellationToken);
                        status = (int)response.StatusCode;
                        retryAfter = GetRetryAfter(response);
                        //Slack の応答は UTF-8。Content-Type の charset は見ない (知らない charset だと ReadAsStringAsync が InvalidOperationException を投げる)
                        text = Encoding.UTF8.GetString(await response.Content.ReadAsByteArrayAsync(cancellationToken));
                    }
                    catch (Exception e) when (IsTransport(e, cancellationToken))
                    {
                        if (isPost && IsNotSent(e))
                            throw new SlackException($"Slack: {method} could not connect to Slack, so nothing was posted.", SlackErrorKind.ServiceUnavailable, null, null, e);
                        if (isPost)
                            throw new SlackException($"Slack: {method} was sent but no response was received. Whether the message was posted is unknown. Check the direct message in Slack before sending it again.",
                                SlackErrorKind.WriteResultUnknown, null, null, e);
                        if (attempt < MaxAttempts)
                        {
                            await Delay(GetBackoff(attempt));
                            continue;
                        }
                        throw new SlackException($"Slack: {method} could not reach Slack (network error or timeout).", SlackErrorKind.ServiceUnavailable, null, null, e);
                    }
                }

                //回数の上限 (処理されていない)。投稿も含めてやり直す
                if (status == 429)
                {
                    var wait = retryAfter ?? GetBackoff(attempt);
                    if (attempt < MaxAttempts && wait <= MaxRetryAfter)
                    {
                        await Delay(wait);
                        continue;
                    }
                    var reason = MaxRetryAfter < wait ? $"Slack asked to wait {FormatSeconds(wait)} seconds, which is longer than {FormatSeconds(MaxRetryAfter)} seconds" : $"rate limited {MaxAttempts.ToString(CultureInfo.InvariantCulture)} times";
                    string? limitedError;
                    using (var limited = TryParseObject(text))
                    {
                        limitedError = limited != null && limited.RootElement.TryGetProperty("error", out var e) && e.ValueKind == JsonValueKind.String ? e.GetString() : null;
                    }
                    throw new SlackException($"Slack: {method} was rate limited (HTTP 429, {reason}). Nothing was posted. Send it again after the time of RetryAfter.",
                        SlackErrorKind.ServiceUnavailable, limitedError, retryAfter);
                }

                var isTemporary = status is 502 or 503 or 504;
                if (!isPost && isTemporary && attempt < MaxAttempts)
                {
                    var wait = retryAfter ?? GetBackoff(attempt);
                    if (wait <= MaxRetryAfter)
                    {
                        await Delay(wait);
                        continue;
                    }
                }

                var json = TryParseObject(text);
                var ok = json != null && json.RootElement.TryGetProperty("ok", out var okValue) && okValue.ValueKind is JsonValueKind.True or JsonValueKind.False ? okValue.GetBoolean() : (bool?)null;
                //成功なら JSON を呼び出し側に渡す (捨てるのは呼び出し側)
                if (status == 200 && ok == true) return json!;
                try
                {
                    var error = json != null && json.RootElement.TryGetProperty("error", out var errorValue) && errorValue.ValueKind == JsonValueKind.String ? errorValue.GetString() : null;
                    if (ok == false && !string.IsNullOrEmpty(error) && (status == 200 || (400 <= status && status < 500)))
                        throw CreateError(method, error!, json!.RootElement, isPost);
                    //ok:false は受け付けなかったということ (投稿でも結果不明にしない)
                    if (ok == false && status == 200)
                        throw new SlackException($"Slack: {method} failed without an error code.", SlackErrorKind.InvalidRequest);
                    throw CreateHttpError(method, status, isPost);
                }
                finally
                {
                    json?.Dispose();
                }
            }
        }

        static SlackException CreateError(string method, string error, JsonElement root, bool isPost)
        {
            var message = new StringBuilder("Slack: ").Append(method).Append(" failed: ").Append(error);
            SlackErrorKind kind;
            if (error is "internal_error" or "fatal_error")
            {
                kind = isPost ? SlackErrorKind.WriteResultUnknown : SlackErrorKind.ServiceUnavailable;
            }
            else
            {
                kind = ErrorKinds.TryGetValue(error, out var known) ? known : SlackErrorKind.InvalidRequest;
            }
            if (error == "missing_scope" && root.TryGetProperty("needed", out var needed) && needed.ValueKind == JsonValueKind.String)
                message.Append(" (needed: ").Append(Shorten(needed.GetString()!)).Append(')');
            message.Append('.');
            message.Append(kind switch
            {
                SlackErrorKind.Authentication => " Check the bot token of the Slack app.",
                SlackErrorKind.Forbidden => " Add the needed scopes to the Slack app (chat:write and im:write to send, users:read.email to look up by email) and reinstall it to the workspace.",
                SlackErrorKind.WriteResultUnknown => " Whether the message was posted is unknown. Check the direct message in Slack before sending it again.",
                _ => string.Empty,
            });
            return new SlackException(message.ToString(), kind, error);
        }

        static SlackException CreateHttpError(string method, int status, bool isPost)
        {
            var code = status.ToString(CultureInfo.InvariantCulture);
            if (status == 200)
            {
                return isPost
                    ? new SlackException($"Slack: the response of {method} could not be read (HTTP 200). Whether the message was posted is unknown. Check the direct message in Slack before sending it again.", SlackErrorKind.WriteResultUnknown)
                    : new SlackException($"Slack: the response of {method} could not be read (HTTP 200).", SlackErrorKind.Unknown);
            }
            //投稿は、要求の誤り (4xx) のほかは受け付けられたかどうか分からない
            if (isPost && !(400 <= status && status < 500))
            {
                var redirect = 300 <= status && status < 400 ? " Redirects are not followed." : string.Empty;
                return new SlackException($"Slack: {method} returned HTTP {code}.{redirect} Whether the message was posted is unknown. Check the direct message in Slack before sending it again.", SlackErrorKind.WriteResultUnknown);
            }
            var kind = status switch
            {
                401 => SlackErrorKind.Authentication,
                403 => SlackErrorKind.Forbidden,
                _ when 500 <= status => SlackErrorKind.ServiceUnavailable,
                _ when 400 <= status => SlackErrorKind.InvalidRequest,
                _ => SlackErrorKind.Unknown,
            };
            var detail = 300 <= status && status < 400 ? " Redirects are not followed." : string.Empty;
            return new SlackException($"Slack: {method} returned HTTP {code}.{detail}", kind);
        }

        static JsonDocument? TryParseObject(string? text)
        {
            if (string.IsNullOrWhiteSpace(text)) return null;
            try
            {
                var json = JsonDocument.Parse(text);
                if (json.RootElement.ValueKind == JsonValueKind.Object) return json;
                json.Dispose();
            }
            catch (JsonException)
            {
            }
            return null;
        }

        static TimeSpan? GetRetryAfter(HttpResponseMessage response)
        {
            var retryAfter = response.Headers.RetryAfter;
            if (retryAfter?.Delta is { } delta) return delta < TimeSpan.Zero ? TimeSpan.Zero : delta;
            if (retryAfter?.Date is { } date)
            {
                var wait = date - DateTimeOffset.UtcNow;
                return wait < TimeSpan.Zero ? TimeSpan.Zero : wait;
            }
            return null;
        }

        static string FormatSeconds(TimeSpan value) => Math.Ceiling(value.TotalSeconds).ToString(CultureInfo.InvariantCulture);

        static string Shorten(string text) => text.Length <= 200 ? text : text[..200] + "...";

        static TimeSpan GetBackoff(int attempt)
            => TimeSpan.FromSeconds(Math.Pow(2, attempt - 1)) + TimeSpan.FromMilliseconds(Random.Shared.Next(0, 250));
    }
}
