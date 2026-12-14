using Slack.Mock;
using System.Text.Encodings.Web;
using System.Text.Json;

//Slack の Web API (DM の通知に使う 3 つのメソッド) のモック。
//  dotnet run --project Source/Slack.Mock [-- --urls http://localhost:5090] [--data <mock-data.json>]
var builder = WebApplication.CreateBuilder(args);
builder.Logging.AddFilter("Microsoft.AspNetCore", LogLevel.Warning);
if (string.IsNullOrEmpty(builder.Configuration["urls"])) builder.WebHost.UseUrls("http://localhost:5089");

var dataPath = builder.Configuration["data"];
dataPath = string.IsNullOrEmpty(dataPath) ? Path.Combine(AppContext.BaseDirectory, "mock-data.json") : Path.GetFullPath(dataPath);
MockSlack mock;
try
{
    mock = MockSlack.FromFile(dataPath);
}
catch (Exception e) when (e is InvalidDataException || e is JsonException || e is IOException)
{
    Console.Error.WriteLine($"データのファイルを読めません ({dataPath}): {e.Message}");
    return 1;
}

var app = builder.Build();
app.MapMockSlack(mock);

app.Lifetime.ApplicationStarted.Register(() =>
{
    var url = app.Urls.FirstOrDefault() ?? "http://localhost:5089";
    var uri = new UriBuilder(url);
    if (uri.Host is "0.0.0.0" or "[::]" or "::" or "+" or "*") uri.Host = "localhost";
    var host = uri.Uri.GetLeftPart(UriPartial.Authority);

    var settings = new Dictionary<string, string>
    {
        ["BotToken"] = mock.DefaultToken,
        ["ExpectedTeamId"] = mock.TeamId,
        ["ApiUrl"] = host + "/api/",
    };
    var json = JsonSerializer.Serialize(settings, new JsonSerializerOptions { WriteIndented = true, Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping });

    Console.WriteLine();
    Console.WriteLine($"Slack (Web API) のモックを起動しました: {host}/api/");
    Console.WriteLine("データ: " + dataPath);
    Console.WriteLine("SlackNotificationSettings に、次の値を書いてください:");
    Console.WriteLine();
    Console.WriteLine(json);
    Console.WriteLine();
    Console.WriteLine("送れる宛先 (RecipientUserId): " + string.Join(", ", mock.Users.Where(e => !e.Deleted && !e.IsBot).Select(e => $"{e.Id} ({e.RealName}{(string.IsNullOrEmpty(e.Email) ? "" : " / " + e.Email)})")));
    Console.WriteLine($"投稿された内容: GET {host}/mock/messages ・ 初期データに戻す: POST {host}/mock/reset");
    Console.WriteLine("データはこのプロセスの中だけにあります。止めると初期データに戻ります。終了は Ctrl+C。");
    Console.WriteLine();
});

app.Run();
return 0;
