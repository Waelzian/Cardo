using Cardo.Data;
using Cardo.Data.Entities;
using Cardo.Platform.Http;
using Cardo.Shared;
using Cardo.Shared.Abstractions;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;

namespace Cardo.Identity.Settings;

/// <summary>身份与登录审计写入器。只写 idp.audit_events，不碰控制面审计表。</summary>
public sealed class IdpAuditEventWriter(
    IdpDbContext db,
    IClock clock,
    IHttpContextAccessor httpContext)
{
    public const string RequestIdItemKey = Cardo.Platform.Http.RequestTrace.ItemKey;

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

        db.IdpAuditEvents.Add(new IdpAuditEvent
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

    private static int SafeLength(string value, int maxLength)
        => char.IsHighSurrogate(value[maxLength - 1]) ? maxLength - 1 : maxLength;
}

/// <summary>IdP 初始化判定：已写 initialized_at 或已有用户都视为已初始化。</summary>
public interface IIdpInitializationState
{
    Task<bool> IsInitializedAsync(CancellationToken cancellationToken);
}

public sealed class IdpInitializationState(
    IdpSettingsStore settings,
    IdpDbContext db) : IIdpInitializationState
{
    public async Task<bool> IsInitializedAsync(CancellationToken cancellationToken)
        => await settings.IsInitializedAsync(cancellationToken)
           || await db.Users.AnyAsync(cancellationToken);
}
