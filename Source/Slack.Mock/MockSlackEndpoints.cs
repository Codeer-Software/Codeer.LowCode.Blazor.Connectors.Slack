using System.Text;

namespace Slack.Mock
{
    /// <summary>モックの入口を結び付ける (POST /api/{メソッド}・GET /mock/messages・POST /mock/reset)。</summary>
    public static class MockSlackEndpoints
    {
        public static IEndpointRouteBuilder MapMockSlack(this IEndpointRouteBuilder app, MockSlack mock)
        {
            app.MapPost("/api/{method}", async (HttpContext context, string method) =>
            {
                string body;
                using (var reader = new StreamReader(context.Request.Body, Encoding.UTF8))
                {
                    body = await reader.ReadToEndAsync(context.RequestAborted);
                }
                var response = mock.Handle(method, context.Request.Headers.Authorization.ToString(), context.Request.ContentType, body);
                if (response.Abort)
                {
                    context.Abort();
                    return;
                }
                await WriteAsync(context, response.Status, response.ContentType, response.Body, response.Headers);
            });

            //確かめる道具 (実物の Slack には無い)
            app.MapGet("/mock/messages", (HttpContext context) => WriteAsync(context, 200, "application/json", mock.MessagesJson(), null));
            app.MapPost("/mock/reset", (HttpContext context) =>
            {
                mock.Reset();
                return WriteAsync(context, 200, "application/json", "{\"ok\":true}", null);
            });
            return app;
        }

        static async Task WriteAsync(HttpContext context, int status, string contentType, string body, IReadOnlyDictionary<string, string>? headers)
        {
            context.Response.StatusCode = status;
            if (headers != null)
            {
                foreach (var header in headers) context.Response.Headers[header.Key] = header.Value;
            }
            context.Response.ContentType = contentType + "; charset=utf-8";
            await context.Response.WriteAsync(body, Encoding.UTF8);
        }
    }
}
