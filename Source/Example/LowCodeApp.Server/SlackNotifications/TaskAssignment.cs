namespace LowCodeApp.Server.SlackNotifications
{
    /// <summary>
    /// 保存の中で見つけた「タスクに担当者が付いた」1 件 (応答の後で送る)。
    /// AssigneeId は保存の中で読んだ担当者。送る前に読み直して、確定した担当者と同じときだけ送る (保存が取り消されたら送らない)。
    /// </summary>
    public sealed record TaskAssignment(string TaskId, string AssigneeId, string ActorUserId);
}
