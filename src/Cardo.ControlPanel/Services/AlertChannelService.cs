using System.Text.Json;
using Cardo.ControlPanel.Contracts;
using Cardo.Data;
using Cardo.Data.Entities;
using Cardo.Platform;
using Cardo.Platform.Http;
using Cardo.Platform.Notifications;
using Cardo.Shared;
using Cardo.Shared.Abstractions;
using Microsoft.EntityFrameworkCore;

namespace Cardo.ControlPanel.Services;

/// <summary>告警多渠道通知目标的管理与测试发送。</summary>
public sealed class AlertChannelService(
    CardoDbContext db,
    AlertChannelSecretProtector protector,
    AlertChannelDispatcher dispatcher,
    IEnvironmentContext envContext,
    AuditEventWriter audit,
    IClock clock)
{
    public async Task<IReadOnlyList<AlertChannelView>> ListAsync(CancellationToken cancellationToken)
        => (await db.AlertNotificationChannels
                .AsNoTracking()
                .Where(x => x.EnvironmentId == envContext.EnvironmentId)
                .OrderBy(x => x.Name)
                .ToListAsync(cancellationToken))
            .Select(ToView)
            .ToList();

    public async Task<AlertChannelView> CreateAsync(
        CreateAlertChannelRequest request,
        Guid? actorId,
        string? actorName,
        string? ip,
        CancellationToken cancellationToken)
    {
        var name = request.Name.Trim();
        var kind = request.Kind.Trim().ToLowerInvariant();
        var minSeverity = request.MinSeverity.Trim().ToLowerInvariant();
        var urlUri = new Uri(request.Url.Trim(), UriKind.Absolute);
        var secret = string.IsNullOrWhiteSpace(request.Secret) ? null : request.Secret.Trim();
        var now = clock.UtcNow;

        if (await db.AlertNotificationChannels.AnyAsync(
                x => x.EnvironmentId == envContext.EnvironmentId && x.Name == name,
                cancellationToken))
        {
            throw BusinessErrorException.Conflict("alert_channel_name_exists", "通知渠道名称已存在。");
        }

        var entity = new AlertNotificationChannel
        {
            Id = Guid.CreateVersion7(),
            EnvironmentId = envContext.EnvironmentId,
            Name = name,
            Kind = kind,
            Enabled = request.Enabled,
            MinSeverity = minSeverity,
            NotifyOnResolved = request.NotifyOnResolved,
            EncryptedUrl = protector.Protect(urlUri.ToString()),
            UrlHint = AlertChannelSecretProtector.BuildUrlHint(urlUri),
            EncryptedSecret = secret is null ? null : protector.Protect(secret),
            CreatedAt = now,
            UpdatedAt = now,
        };

        await using var tx = await db.Database.BeginTransactionAsync(cancellationToken);
        db.AlertNotificationChannels.Add(entity);
        await db.SaveChangesAsync(cancellationToken);
        await audit.WriteAsync(
            "alert.channel.created",
            actorId,
            actorName,
            "alert_channel",
            entity.Id.ToString(),
            JsonSerializer.Serialize(new { entity.Name, entity.Kind, entity.Enabled, entity.MinSeverity }),
            ip,
            cancellationToken);
        await tx.CommitAsync(cancellationToken);

        return ToView(entity);
    }

    public async Task<AlertChannelView> UpdateAsync(
        Guid id,
        UpdateAlertChannelRequest request,
        Guid? actorId,
        string? actorName,
        string? ip,
        CancellationToken cancellationToken)
    {
        var entity = await db.AlertNotificationChannels.FirstOrDefaultAsync(
                x => x.Id == id && x.EnvironmentId == envContext.EnvironmentId,
                cancellationToken)
            ?? throw BusinessErrorException.NotFound("通知渠道");

        var name = request.Name.Trim();
        if (await db.AlertNotificationChannels.AnyAsync(
                x => x.EnvironmentId == envContext.EnvironmentId && x.Name == name && x.Id != id,
                cancellationToken))
        {
            throw BusinessErrorException.Conflict("alert_channel_name_exists", "通知渠道名称已存在。");
        }

        entity.Name = name;
        entity.Kind = request.Kind.Trim().ToLowerInvariant();
        entity.Enabled = request.Enabled;
        entity.MinSeverity = request.MinSeverity.Trim().ToLowerInvariant();
        entity.NotifyOnResolved = request.NotifyOnResolved;

        if (!string.IsNullOrWhiteSpace(request.Url))
        {
            var urlUri = new Uri(request.Url.Trim(), UriKind.Absolute);
            entity.EncryptedUrl = protector.Protect(urlUri.ToString());
            entity.UrlHint = AlertChannelSecretProtector.BuildUrlHint(urlUri);
        }

        if (request.ClearSecret)
        {
            entity.EncryptedSecret = null;
        }
        else if (!string.IsNullOrWhiteSpace(request.Secret))
        {
            entity.EncryptedSecret = protector.Protect(request.Secret.Trim());
        }

        entity.UpdatedAt = clock.UtcNow;

        await using var tx = await db.Database.BeginTransactionAsync(cancellationToken);
        await db.SaveChangesAsync(cancellationToken);
        await audit.WriteAsync(
            "alert.channel.updated",
            actorId,
            actorName,
            "alert_channel",
            entity.Id.ToString(),
            JsonSerializer.Serialize(new { entity.Name, entity.Kind, entity.Enabled, entity.MinSeverity }),
            ip,
            cancellationToken);
        await tx.CommitAsync(cancellationToken);

        return ToView(entity);
    }

    public async Task DeleteAsync(
        Guid id,
        Guid? actorId,
        string? actorName,
        string? ip,
        CancellationToken cancellationToken)
    {
        var entity = await db.AlertNotificationChannels.FirstOrDefaultAsync(
                x => x.Id == id && x.EnvironmentId == envContext.EnvironmentId,
                cancellationToken)
            ?? throw BusinessErrorException.NotFound("通知渠道");

        await using var tx = await db.Database.BeginTransactionAsync(cancellationToken);
        db.AlertNotificationChannels.Remove(entity);
        await db.SaveChangesAsync(cancellationToken);
        await audit.WriteAsync(
            "alert.channel.deleted",
            actorId,
            actorName,
            "alert_channel",
            entity.Id.ToString(),
            JsonSerializer.Serialize(new { entity.Name, entity.Kind }),
            ip,
            cancellationToken);
        await tx.CommitAsync(cancellationToken);
    }

    public async Task<TestAlertChannelResponse> TestAsync(Guid id, CancellationToken cancellationToken)
    {
        var entity = await db.AlertNotificationChannels.FirstOrDefaultAsync(
                x => x.Id == id && x.EnvironmentId == envContext.EnvironmentId,
                cancellationToken)
            ?? throw BusinessErrorException.NotFound("通知渠道");

        var now = clock.UtcNow;
        var sample = new AlertNotificationMessage(
            EventKind: "alert.test",
            Severity: entity.MinSeverity,
            Title: $"[Cardo] 通知渠道测试：{entity.Name}",
            Summary: "这是一条来自 Cardo 控制面的告警通知测试消息。",
            SubjectType: "platform",
            SubjectName: entity.Name,
            Resolved: false,
            StartedAt: now,
            ResolvedAt: null,
            Fields: new Dictionary<string, string>
            {
                ["渠道类型"] = entity.Kind,
                ["最低级别"] = entity.MinSeverity,
            });

        var result = await dispatcher.SendSingleAsync(entity, sample, cancellationToken);
        entity.LastTestedAt = now;
        entity.LastTestOk = result.Success;
        entity.LastTestError = result.Error is null
            ? null
            : (result.Error.Length <= 512 ? result.Error : result.Error[..512]);
        await db.SaveChangesAsync(cancellationToken);

        return new TestAlertChannelResponse(result.Success, result.Error, now);
    }

    public static Dictionary<string, string[]> ValidateCreate(CreateAlertChannelRequest request)
    {
        var errors = ValidateCommon(request.Name, request.Kind, request.MinSeverity);
        ValidateUrl(request.Url, required: true, errors);
        return errors;
    }

    public static Dictionary<string, string[]> ValidateUpdate(UpdateAlertChannelRequest request)
    {
        var errors = ValidateCommon(request.Name, request.Kind, request.MinSeverity);
        ValidateUrl(request.Url, required: false, errors);
        return errors;
    }

    private static Dictionary<string, string[]> ValidateCommon(string? name, string? kind, string? minSeverity)
    {
        var errors = new Dictionary<string, string[]>();
        var trimmedName = name?.Trim() ?? string.Empty;
        if (trimmedName.Length is 0 or > 100)
        {
            errors["name"] = ["渠道名称不能为空且不能超过 100 个字符。"];
        }

        if (!AlertChannelKinds.IsValid(kind?.Trim().ToLowerInvariant()))
        {
            errors["kind"] = ["渠道类型必须是 feishu、dingtalk、wecom、slack 或 webhook。"];
        }

        if (!AlertChannelSeverities.IsValid(minSeverity?.Trim().ToLowerInvariant()))
        {
            errors["minSeverity"] = ["最低告警级别必须是 info、warning 或 critical。"];
        }

        return errors;
    }

    private static void ValidateUrl(string? rawUrl, bool required, Dictionary<string, string[]> errors)
    {
        if (string.IsNullOrWhiteSpace(rawUrl))
        {
            if (required)
            {
                errors["url"] = ["Webhook URL 不能为空。"];
            }

            return;
        }

        if (!Uri.TryCreate(rawUrl.Trim(), UriKind.Absolute, out var uri)
            || !SafeOutboundHttp.IsLiteralAllowed(uri))
        {
            errors["url"] = ["Webhook URL 必须是合法的公网 http/https 地址，不允许本机或内网地址。"];
        }
    }

    private static AlertChannelView ToView(AlertNotificationChannel entity)
        => new(
            entity.Id,
            entity.Name,
            entity.Kind,
            entity.Enabled,
            entity.MinSeverity,
            entity.NotifyOnResolved,
            entity.UrlHint,
            entity.EncryptedSecret is not null,
            entity.LastTestedAt,
            entity.LastTestOk,
            entity.LastTestError,
            entity.CreatedAt,
            entity.UpdatedAt);
}
