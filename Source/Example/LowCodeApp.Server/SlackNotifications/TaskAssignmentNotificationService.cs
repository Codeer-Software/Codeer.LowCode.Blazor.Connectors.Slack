using Codeer.LowCode.Blazor.Connectors.Slack.Server;
using LowCodeApp.Server.Infrastructure;

namespace LowCodeApp.Server.SlackNotifications
{
    /// <summary>
    /// 送る列 (<see cref="TaskAssignmentNotifications"/>) から 1 件ずつ取り出して、担当者の Slack の DM に送る (応答の後・画面の要求とは別)。
    /// 送る前にタスクを読み直し、確定した担当者が保存の中で読んだ担当者と同じときだけ送る (保存が取り消されたら送らない)。
    /// 送らない: 自分を担当者にした / 担当者の SlackメンバーID が空 (LookupByEmail が true ならメールアドレスで引く) / Slack への送信の失敗 (送り直さない。ログに出すだけ)。
    /// DM の本文は決まった文と送った人の表示名だけ (タスクの件名・内容は載せない)。リンクはタスクの詳細の画面。
    /// </summary>
    public sealed class TaskAssignmentNotificationService : BackgroundService
    {
        const string UserModule = "AppUser";

        protected override async Task ExecuteAsync(CancellationToken stoppingToken)
        {
            try
            {
                await foreach (var item in TaskAssignmentNotifications.Queue.ReadAllAsync(stoppingToken))
                {
                    try
                    {
                        await ProcessAsync(item, stoppingToken);
                    }
                    catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
                    {
                        return;
                    }
                    catch (Exception e)
                    {
                        TaskAssignmentNotifications.LogProcessError(item, e);
                    }
                }
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
            }
        }

        static async Task ProcessAsync(TaskAssignment item, CancellationToken cancellationToken)
        {
            var notifier = TaskAssignmentNotifications.Notifier;
            if (notifier == null) return;
            if (item.AssigneeId == item.ActorUserId)
            {
                TaskAssignmentNotifications.LogOutcome(item, "Skipped", "self");
                return;
            }

            //要求の外なので、保存した人の権限の DataService で、システムの権限で読む (読んだ値は画面に返さない)
            await using var data = new DataService(item.ActorUserId);
            var access = data.ModuleDataIO.CreateSystemAccess();
            var task = await access.GetWithOwnedRecordsAsync(TaskAssignmentInterceptor.TaskModule, item.TaskId, _ => false);
            if (task == null || TaskAssignmentInterceptor.GetValue(task, TaskAssignmentInterceptor.AssigneeField) != item.AssigneeId)
            {
                TaskAssignmentNotifications.LogOutcome(item, "Skipped", "not saved or changed");
                return;
            }
            var assignee = await access.GetWithOwnedRecordsAsync(UserModule, item.AssigneeId, _ => false);
            if (assignee == null)
            {
                TaskAssignmentNotifications.LogOutcome(item, "Skipped", "assignee not found");
                return;
            }

            var memberId = TaskAssignmentInterceptor.GetValue(assignee, "SlackMemberId").Trim();
            if (memberId.Length == 0)
            {
                var email = TaskAssignmentInterceptor.GetValue(assignee, "メール");
                if (!TaskAssignmentNotifications.Settings.LookupByEmail || string.IsNullOrWhiteSpace(email))
                {
                    TaskAssignmentNotifications.LogOutcome(item, "Skipped", "no Slack member ID");
                    return;
                }
                var lookup = await notifier.LookupUserIdByEmailAsync(email, cancellationToken);
                if (lookup.Status == SlackUserLookupStatus.NotFound)
                {
                    TaskAssignmentNotifications.LogOutcome(item, "Skipped", "no Slack user with the email");
                    return;
                }
                if (lookup.Status != SlackUserLookupStatus.Found)
                {
                    TaskAssignmentNotifications.LogOutcome(item, "Failed", $"lookup by email: {lookup.ErrorKind} {lookup.ErrorCode}".TrimEnd());
                    return;
                }
                memberId = lookup.UserId!;
            }

            var actor = string.IsNullOrEmpty(item.ActorUserId) ? null : await access.GetWithOwnedRecordsAsync(UserModule, item.ActorUserId, _ => false);
            var actorName = TaskAssignmentInterceptor.GetValue(actor, "表示名");
            var text = string.IsNullOrWhiteSpace(actorName) ? "タスクの担当になりました。" : $"タスクの担当になりました。({actorName} さんから)";
            var link = TaskAssignmentNotifications.Settings.AppOrigin.TrimEnd('/') + "/Main/" + TaskAssignmentInterceptor.TaskModule + "/" + Uri.EscapeDataString(item.TaskId);

            var result = await notifier.SendAsync(new SlackDirectMessage { RecipientUserId = memberId, Text = text, LinkUrl = link }, cancellationToken);
            TaskAssignmentNotifications.LogOutcome(item, result.Status.ToString(), result.Status == SlackNotificationStatus.Sent ? "sent" : $"{result.ErrorKind} {result.ErrorCode}".TrimEnd());
        }
    }
}
