using Cardo.ControlPanel.Contracts;
using Cardo.Data;
using Microsoft.EntityFrameworkCore;

namespace Cardo.ControlPanel.Services;

/// <summary>只读审计查询：动作前缀、操作者、目标与时间范围过滤，倒序分页。</summary>
public sealed class AuditQueryService(CardoDbContext db)
{
    private const int MaxPageSize = 100;
    private const int DetailLimit = 4096;

    public async Task<AuditQueryResponse> QueryAsync(AuditQuery query, CancellationToken cancellationToken)
    {
        var source = db.AuditEvents.AsNoTracking();

        if (!string.IsNullOrWhiteSpace(query.Action))
        {
            var action = query.Action.Trim();
            source = source.Where(x => x.Action.StartsWith(action));
        }

        if (query.ActorId is { } actorId)
        {
            source = source.Where(x => x.ActorId == actorId);
        }

        if (!string.IsNullOrWhiteSpace(query.ActorName))
        {
            var actorName = query.ActorName.Trim();
            source = source.Where(x => x.ActorName != null && EF.Functions.ILike(x.ActorName, $"%{actorName}%"));
        }

        if (!string.IsNullOrWhiteSpace(query.TargetType))
        {
            var targetType = query.TargetType.Trim();
            source = source.Where(x => x.TargetType == targetType);
        }

        if (!string.IsNullOrWhiteSpace(query.TargetId))
        {
            var targetId = query.TargetId.Trim();
            source = source.Where(x => x.TargetId == targetId);
        }

        if (query.From is { } from)
        {
            source = source.Where(x => x.OccurredAt >= from);
        }

        if (query.To is { } to)
        {
            source = source.Where(x => x.OccurredAt < to);
        }

        var total = await source.CountAsync(cancellationToken);
        var page = query.Page < 1 ? 1 : query.Page;
        var pageSize = query.PageSize switch
        {
            < 1 => 25,
            > MaxPageSize => MaxPageSize,
            _ => query.PageSize,
        };

        var rows = await source
            .OrderByDescending(x => x.OccurredAt)
            .ThenByDescending(x => x.Id)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .Select(x => new
            {
                x.Id,
                x.OccurredAt,
                x.ActorId,
                x.ActorName,
                x.Action,
                x.TargetType,
                x.TargetId,
                x.Detail,
                x.IpAddress,
            })
            .ToListAsync(cancellationToken);

        var items = rows.Select(x =>
        {
            var truncated = x.Detail is { Length: > DetailLimit };
            var detail = truncated ? x.Detail![..DetailLimit] + "…(truncated)" : x.Detail;

            return new AuditEventResponse(
                x.Id,
                x.OccurredAt,
                x.ActorId,
                x.ActorName,
                x.Action,
                x.TargetType,
                x.TargetId,
                detail,
                truncated,
                x.IpAddress);
        }).ToList();

        return new AuditQueryResponse(items, total);
    }
}
