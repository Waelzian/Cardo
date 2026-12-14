using Cardo.Data.Entities;
using Cardo.ServerControl.Contracts;

namespace Cardo.ServerControl.Services;

/// <summary>任务状态与计数投影：任务本身不落终态，始终由子命令聚合。</summary>
internal static class ServerTaskProjection
{
    public static ServerTaskSummaryResponse ToSummary(
        ServerTask task,
        IReadOnlyList<ServerCommand> commands)
        => ToSummary(task, commands.Select(x => x.Status).ToList());

    public static ServerTaskSummaryResponse ToSummary(
        ServerTask task,
        IReadOnlyList<string> statuses)
    {
        var pending = statuses.Count(x => x == ServerCommandStatuses.PendingApproval);
        var queued = statuses.Count(x => x == ServerCommandStatuses.Queued);
        var running = statuses.Count(x => x == ServerCommandStatuses.Running);
        var succeeded = statuses.Count(x => x == ServerCommandStatuses.Succeeded);
        var failed = statuses.Count(x => x == ServerCommandStatuses.Failed);
        var rejected = statuses.Count(x => x == ServerCommandStatuses.Rejected);

        return new ServerTaskSummaryResponse(
            task.Id,
            task.Action,
            task.Target,
            task.TargetMode,
            DisplayDetail(task.TargetDetail),
            task.Reason,
            task.RequestedByUserId,
            task.RequestedByName,
            task.CreatedAt,
            DeriveStatus(statuses.Count, pending, queued, running, succeeded, failed, rejected),
            statuses.Count,
            pending,
            queued,
            running,
            succeeded,
            failed,
            rejected);
    }

    private static string DisplayDetail(string detail)
        => detail.Length <= 512 ? detail : detail[..512] + "…";

    private static string DeriveStatus(
        int total,
        int pending,
        int queued,
        int running,
        int succeeded,
        int failed,
        int rejected)
    {
        if (total == 0)
        {
            return ServerTaskStatuses.Failed;
        }

        if (pending > 0)
        {
            return ServerTaskStatuses.PendingApproval;
        }

        if (queued > 0 || running > 0)
        {
            return ServerTaskStatuses.Running;
        }

        if (succeeded == total)
        {
            return ServerTaskStatuses.Succeeded;
        }

        if (rejected == total)
        {
            return ServerTaskStatuses.Rejected;
        }

        if (succeeded == 0 && rejected == 0)
        {
            return ServerTaskStatuses.Failed;
        }

        return ServerTaskStatuses.Partial;
    }
}
