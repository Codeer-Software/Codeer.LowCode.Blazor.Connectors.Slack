using System.Globalization;
using System.Text.Json.Nodes;

namespace Slack.Mock
{
    public sealed partial class MockSlack
    {
        enum FaultTiming { Before, AfterPost }

        sealed class Fault
        {
            public FaultTiming Timing { get; init; }
            public string? Method { get; init; }
            public int Remaining { get; set; }
            public int Status { get; init; }
            public int? RetryAfterSeconds { get; init; }
            public string? Error { get; init; }
            public string? Needed { get; init; }
            public bool Disconnect { get; init; }
        }

        readonly List<Fault> _faults = new();

        void AddFault(Fault fault)
        {
            if (fault.Remaining < 1) throw new ArgumentOutOfRangeException("count", "count must be 1 or more.");
            lock (_lock) _faults.Add(fault);
        }

        Fault? TakeFault(FaultTiming timing, string method)
        {
            var fault = _faults.FirstOrDefault(e => e.Timing == timing && e.Remaining > 0 && (e.Method == null || e.Method == method));
            if (fault == null) return null;
            if (--fault.Remaining == 0) _faults.Remove(fault);
            return fault;
        }

        /// <summary>次の count 回の要求 (method で絞れる) に、何もせずに 429 (Retry-After: retryAfterSeconds 秒・error ratelimited) を返す。</summary>
        public void RateLimitNext(int retryAfterSeconds, int count = 1, string? method = null)
            => AddFault(new Fault { Timing = FaultTiming.Before, Status = 429, Error = "ratelimited", RetryAfterSeconds = retryAfterSeconds, Remaining = count, Method = method });

        /// <summary>次の count 回の要求 (method で絞れる) に、何もせずに HTTP の status (5xx など) を、JSON でない本文で返す。</summary>
        public void FailNextWithStatus(int status, int count = 1, string? method = null)
            => AddFault(new Fault { Timing = FaultTiming.Before, Status = status, Remaining = count, Method = method });

        /// <summary>次の count 回の要求 (method で絞れる) に、何もせずに HTTP 200 の ok:false (error。missing_scope なら needed も) を返す。</summary>
        public void FailNextWithError(string error, int count = 1, string? method = null, string? needed = null)
            => AddFault(new Fault { Timing = FaultTiming.Before, Status = 200, Error = error, Needed = needed, Remaining = count, Method = method });

        /// <summary>次の count 回の要求 (method で絞れる) で、何もせずに接続を切る。</summary>
        public void DisconnectNext(int count = 1, string? method = null)
            => AddFault(new Fault { Timing = FaultTiming.Before, Disconnect = true, Remaining = count, Method = method });

        /// <summary>次の count 回の投稿 (chat.postMessage のうち受け付けたもの) を、記録したうえで応答を返さずに接続を切る。</summary>
        public void DisconnectAfterPost(int count = 1)
            => AddFault(new Fault { Timing = FaultTiming.AfterPost, Disconnect = true, Remaining = count, Method = "chat.postMessage" });

        /// <summary>仕込んだ障害を全部取り消す。</summary>
        public void ClearFaults()
        {
            lock (_lock) _faults.Clear();
        }

        static MockResponse FaultResponse(Fault fault)
        {
            if (fault.Disconnect) return new MockResponse { Abort = true };
            MockResponse response;
            if (fault.Error != null)
            {
                var body = new JsonObject { ["ok"] = false, ["error"] = fault.Error };
                if (fault.Needed != null) body["needed"] = fault.Needed;
                response = new MockResponse { Status = fault.Status, Body = body.ToJsonString(ResponseJsonOptions) };
            }
            else
            {
                response = new MockResponse { Status = fault.Status, Body = $"Injected fault (HTTP {fault.Status.ToString(CultureInfo.InvariantCulture)}).", ContentType = "text/plain" };
            }
            if (fault.RetryAfterSeconds is { } seconds) response.Headers["Retry-After"] = seconds.ToString(CultureInfo.InvariantCulture);
            return response;
        }
    }
}
