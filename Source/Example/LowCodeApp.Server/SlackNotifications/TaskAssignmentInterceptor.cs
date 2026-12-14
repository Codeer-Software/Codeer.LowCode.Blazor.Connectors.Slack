using Codeer.LowCode.Blazor.DataIO;
using Codeer.LowCode.Blazor.Repository.Data;
using Codeer.LowCode.Blazor.Repository.Match;
using Codeer.LowCode.Blazor.Utils;

namespace LowCodeApp.Server.SlackNotifications
{
    /// <summary>
    /// タスク (TaskItem) の追加と、担当者を書いた更新を保存の中で見つけ、送る分を溜める。送るのは要求の終わり (DataService の破棄 = 応答の後) に <see cref="Flush"/> から。
    /// 溜めるのは保存が成功したときだけ。何が変わったかは送信の形でなく、本体が記録した変更 (SubmitContext.ChangedRecords) で決める。
    /// ここで失敗しても保存は失敗させない (ログに出すだけ)。
    /// </summary>
    public sealed class TaskAssignmentInterceptor : IModuleDataIOInterceptor
    {
        public const string TaskModule = "TaskItem";
        public const string AssigneeField = "Assignee";

        readonly List<TaskAssignment> _pending = new();

        public async Task<List<ModuleSubmitResult>> SubmitAsync(ModuleDataIO io, SubmitContext context, List<ModuleSubmitData> transactionData, Func<Task<List<ModuleSubmitResult>>> next)
        {
            var results = await next();
            if (!TaskAssignmentNotifications.IsEnabled || results.Any(e => !string.IsNullOrEmpty(e.ExceptionMessage))) return results;

            //一括 INSERT の行は Id が分からない (ChangedRecord.Id が空) ので送らない
            var taskIds = context.ChangedRecords
                .Where(e => e.ModuleName == TaskModule && !string.IsNullOrEmpty(e.Id))
                .Where(e => e.Kind == ChangedRecordKind.Add || (e.Kind == ChangedRecordKind.Update && e.FieldNames.Contains(AssigneeField)))
                .Select(e => e.Id)
                .Distinct()
                .ToList();
            if (taskIds.Count == 0) return results;

            try
            {
                var actor = await io.AuthorizationChecker.GetCurrentUserAsync();
                var actorId = GetValue(actor, "Id");
                var access = io.CreateSystemAccess();
                foreach (var taskId in taskIds)
                {
                    var task = await access.GetWithOwnedRecordsAsync(TaskModule, taskId, _ => false);
                    var assigneeId = GetValue(task, AssigneeField);
                    if (string.IsNullOrEmpty(assigneeId)) continue;
                    lock (_pending) _pending.Add(new TaskAssignment(taskId, assigneeId, actorId));
                }
            }
            catch (Exception e)
            {
                TaskAssignmentNotifications.LogInterceptorError(e);
            }
            return results;
        }

        public Task GetListAsync(ModuleDataIO io, SearchCondition condition, Paging<ModuleData> result) => Task.CompletedTask;

        /// <summary>溜めた分を送る列に渡す (要求の終わりに呼ぶ。保存が後で取り消されていたら、送る側が読み直して送らない)。</summary>
        public void Flush()
        {
            List<TaskAssignment> items;
            lock (_pending)
            {
                items = _pending.ToList();
                _pending.Clear();
            }
            foreach (var item in items) TaskAssignmentNotifications.Enqueue(item);
        }

        internal static string GetValue(ModuleData? data, string fieldName)
        {
            if (data == null || !data.Fields.TryGetValue(fieldName, out var field)) return string.Empty;
            return field switch
            {
                IdFieldData id => id.Value ?? string.Empty,
                LinkFieldData link => link.Value ?? string.Empty,
                TextFieldData text => text.Value ?? string.Empty,
                _ => string.Empty,
            };
        }
    }
}
