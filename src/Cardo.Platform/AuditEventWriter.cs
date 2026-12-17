using Cardo.Data;
using Cardo.Data.Entities;
using Cardo.Platform.Http;
using Cardo.Shared;
using Cardo.Shared.Abstractions;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;

namespace Cardo.Platform;

public sealed class AuditEventWriter(
    CardoDbContext db,
    IClock clock,
    IHttpContextAccessor httpContext)
{
    /// <summary>服务器控制面请求 ID 的 HttpContext.Items 键，与错误包络保持一致。</summary>
    public const string RequestIdItemKey = RequestTrace.ItemKey;

    public async Task WriteAsync(
        string action,
        Guid? actorId,
        string? actorName,
        string? targetType,
        string? targetId,
        string? detail,
        string? ipAddress,
        CancellationToken cancellationToken,
        string? actorType = null,
        string? result = null,
        string? beforeHash = null,
        string? afterHash = null)
    {
        var context = httpContext.HttpContext;
        var requestId = context?.Items[RequestIdItemKey] as string;
        var userAgent = context?.Request.Headers.UserAgent.ToString();

        db.AuditEvents.Add(new AuditEvent
        {
            OccurredAt = clock.UtcNow,
            ActorId = actorId,
            ActorName = Truncate(actorName, CardoLimits.AuditActorNameMaxLength),
            ActorType = Truncate(actorType, 32) ?? (actorId is null ? "system" : "user"),
            Action = TruncateRequired(action, CardoLimits.AuditActionMaxLength),
            Result = Truncate(result, 32) ?? "success",
            TargetType = Truncate(targetType, CardoLimits.AuditTargetTypeMaxLength),
            TargetId = Truncate(targetId, CardoLimits.AuditTargetIdMaxLength),
            Detail = detail,
            IpAddress = Truncate(ipAddress, CardoLimits.AuditIpMaxLength),
            UserAgent = Truncate(userAgent, 512),
            RequestId = Truncate(requestId, 128),
            BeforeHash = Truncate(beforeHash, 64),
            AfterHash = Truncate(afterHash, 64),
        });

        await db.SaveChangesAsync(cancellationToken);
    }

    private static string? Truncate(string? value, int maxLength)
        => value is null || value.Length <= maxLength
            ? value
            : value[..SafeLength(value, maxLength)];

    private static string TruncateRequired(string value, int maxLength)
        => value.Length <= maxLength ? value : value[..SafeLength(value, maxLength)];

    /// <summary>避免在 UTF-16 代理对中间截断，否则写库时会变成非法字符串。</summary>
    private static int SafeLength(string value, int maxLength)
        => char.IsHighSurrogate(value[maxLength - 1]) ? maxLength - 1 : maxLength;
}
