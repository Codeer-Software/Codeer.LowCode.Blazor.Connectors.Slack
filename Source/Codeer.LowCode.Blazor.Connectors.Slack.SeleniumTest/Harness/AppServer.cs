using Codeer.LowCode.Blazor.DesignLogic;
using Microsoft.Data.Sqlite;
using System.Diagnostics;
using System.Text;

namespace Codeer.LowCode.Blazor.Connectors.Slack.SeleniumTest.Harness
{
    /// <summary>
    /// Example の Web アプリ (LowCodeApp.Server のビルド出力) を別プロセスで 127.0.0.1 の空きポートに起動する。
    /// 一時フォルダに SQLite (Example/Data/main.sql)・App.zip (Example/Design) を作り、appsettings の値は環境変数で上書きして渡す。
    /// 止めるときは、ここで起動したプロセスだけを止める。
    /// </summary>
    /// <summary>DB のタスクの行 (Id・担当者の Id・内容)。</summary>
    public sealed record TaskRow(string Id, string? AssigneeId, string? Body);

    public sealed class AppServer : IDisposable
    {
        static readonly TimeSpan StartTimeout = TimeSpan.FromSeconds(120);

        readonly Process _process;
        readonly StringBuilder _log = new();

        public string Root { get; }
        public string BaseUrl { get; }
        /// <summary>Web アプリが使う SQLite の接続文字列 (保存の結果を確かめる)。</summary>
        public string DbConnectionString { get; }

        /// <summary>サーバーの標準出力・標準エラー (失敗の原因を調べる・送り終わりを待つ)。</summary>
        public string Log
        {
            get
            {
                lock (_log) return _log.ToString();
            }
        }

        AppServer(string root, string baseUrl, string dbConnectionString, Process process)
        {
            Root = root;
            BaseUrl = baseUrl;
            DbConnectionString = dbConnectionString;
            _process = process;
        }

        /// <param name="settings">
        /// 足す設定 (環境変数の名前 → 値。appsettings のキーを __ 区切りで)。Slack の設定 (Slack__*) は、テストを動かす環境に実物の値があっても、いつもこれで上書きする。
        /// </param>
        public static async Task<AppServer> StartAsync(IReadOnlyDictionary<string, string> settings)
        {
            var source = FindSourceDirectory();
            var example = Path.Combine(source, "Example");
            var serverDll = Path.Combine(example, "LowCodeApp.Server", "bin", Configuration, "net10.0", "LowCodeApp.Server.dll");
            if (!File.Exists(serverDll)) throw new FileNotFoundException("Build Example/LowCodeApp.Server first.", serverDll);

            var root = Path.Combine(Path.GetTempPath(), "SlackSeleniumTest", Guid.NewGuid().ToString("N"));
            var designDirectory = Path.Combine(root, "Design");
            Directory.CreateDirectory(designDirectory);
            Directory.CreateDirectory(Path.Combine(root, "Font"));
            Directory.CreateDirectory(Path.Combine(root, "Storages"));

            //ログインするユーザーとタスクの SQLite (起動ごとに新しく作る)
            var dbPath = Path.Combine(root, "main.db");
            var dbConnectionString = $"Data Source={dbPath};Pooling=False";
            using (var connection = new SqliteConnection(dbConnectionString))
            {
                connection.Open();
                using var command = connection.CreateCommand();
                command.CommandText = File.ReadAllText(Path.Combine(example, "Data", "main.sql"));
                command.ExecuteNonQuery();
            }

            //デザイナの送信 (デプロイ) と同じ App.zip
            using (var zip = DesignDataFileManager.CreateZipAsync(Path.Combine(example, "Design")))
            using (var file = File.Create(Path.Combine(designDirectory, "App.zip")))
            {
                zip.CopyTo(file);
            }

            var baseUrl = $"http://127.0.0.1:{FreePort.Get()}";
            var startInfo = new ProcessStartInfo("dotnet")
            {
                WorkingDirectory = Path.GetDirectoryName(serverDll)!,
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                CreateNoWindow = true,
                StandardOutputEncoding = Encoding.UTF8,
                StandardErrorEncoding = Encoding.UTF8,
            };
            startInfo.ArgumentList.Add(serverDll);
            var environment = startInfo.Environment;
            environment["ASPNETCORE_ENVIRONMENT"] = "Development";
            environment["ASPNETCORE_URLS"] = baseUrl;
            environment["ConnectionStrings__Main"] = $"Data Source={dbPath};";
            environment["DesignFileDirectory"] = designDirectory;
            environment["FontFileDirectory"] = Path.Combine(root, "Font");
            environment["FileSystemStorages__0__Directory"] = Path.Combine(root, "Storages");
            //DM のリンクはこのアプリの URL
            environment["Slack__AppOrigin"] = baseUrl;
            foreach (var (key, value) in settings) environment[key] = value;

            var process = new Process { StartInfo = startInfo };
            var server = new AppServer(root, baseUrl, dbConnectionString, process);
            process.OutputDataReceived += (_, e) => server.Append(e.Data);
            process.ErrorDataReceived += (_, e) => server.Append(e.Data);
            process.Start();
            process.BeginOutputReadLine();
            process.BeginErrorReadLine();
            try
            {
                await server.WaitReadyAsync();
            }
            catch
            {
                server.Dispose();
                throw;
            }
            return server;
        }

        void Append(string? line)
        {
            if (line == null) return;
            lock (_log) _log.AppendLine(line);
        }

        async Task WaitReadyAsync()
        {
            using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(5) };
            var watch = Stopwatch.StartNew();
            while (watch.Elapsed < StartTimeout)
            {
                if (_process.HasExited) throw new InvalidOperationException($"The server exited ({_process.ExitCode}).\n{Log}");
                try
                {
                    using var response = await http.GetAsync(BaseUrl + "/login.html");
                    if (response.IsSuccessStatusCode) return;
                }
                catch (HttpRequestException) { }
                catch (TaskCanceledException) { }
                await Task.Delay(500);
            }
            throw new TimeoutException($"The server did not start within {StartTimeout.TotalSeconds} seconds.\n{Log}");
        }

        /// <summary>
        /// タスク taskId の Slack の通知の結果の行 ("Slack notification: task {Id} {結果} ({詳細})") の index 番目 (0 から) がログに出るまで待ち、結果と詳細を返す。
        /// 同じタスクの 2 回目の通知 (担当者を変えた更新) は index = 1。送るのは応答の後なので、DM の数はこの行が出てから確かめる。
        /// </summary>
        public (string Outcome, string Detail) WaitNotification(string taskId, int index = 0)
        {
            var watch = Stopwatch.StartNew();
            while (watch.Elapsed < WebDriverManager.WaitTimeout)
            {
                var lines = Notifications(taskId);
                if (index < lines.Count) return lines[index];
                Thread.Sleep(100);
            }
            throw new TimeoutException($"No Slack notification log #{index} for task {taskId}.\n{Log}");
        }

        /// <summary>タスク taskId の Slack の通知の結果の行 (出た順)。</summary>
        public List<(string Outcome, string Detail)> Notifications(string taskId)
        {
            var prefix = $"Slack notification: task {taskId} ";
            return Log.Split('\n').Select(e => e.Trim()).Where(e => e.StartsWith(prefix, StringComparison.Ordinal)).Select(e =>
            {
                var rest = e[prefix.Length..];
                var space = rest.IndexOf(' ');
                return space < 0 ? (rest, string.Empty) : (rest[..space], rest[(space + 1)..].Trim('(', ')'));
            }).ToList();
        }

        /// <summary>タスクを件名で探す (無ければ null)。Id と担当者の Id と内容。</summary>
        public TaskRow? FindTask(string title)
        {
            using var connection = new SqliteConnection(DbConnectionString);
            connection.Open();
            using var command = connection.CreateCommand();
            command.CommandText = "SELECT id, assignee_id, body FROM tasks WHERE title = $title";
            command.Parameters.AddWithValue("$title", title);
            using var reader = command.ExecuteReader();
            if (!reader.Read()) return null;
            return new TaskRow(reader.GetValue(0).ToString()!, reader.IsDBNull(1) ? null : reader.GetValue(1).ToString(), reader.IsDBNull(2) ? null : reader.GetString(2));
        }

        public void Dispose()
        {
            try
            {
                if (!_process.HasExited)
                {
                    _process.Kill(entireProcessTree: true);
                    _process.WaitForExit(10000);
                }
            }
            catch (InvalidOperationException) { }
            _process.Dispose();
            try
            {
                if (Directory.Exists(Root)) Directory.Delete(Root, true);
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }

        //このテストと同じ構成 (Debug / Release) のビルド出力を使う: bin/<Configuration>/net10.0/
        static string Configuration => new DirectoryInfo(AppContext.BaseDirectory.TrimEnd(Path.DirectorySeparatorChar)).Parent!.Name;

        static string FindSourceDirectory()
        {
            for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir != null; dir = dir.Parent)
            {
                if (Directory.Exists(Path.Combine(dir.FullName, "Example", "Design"))) return dir.FullName;
            }
            throw new DirectoryNotFoundException("Source/Example/Design was not found above the test output folder.");
        }
    }
}
