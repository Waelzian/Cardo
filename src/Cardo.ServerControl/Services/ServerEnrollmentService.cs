using System.Text.Json;
using Cardo.Data;
using Cardo.Data.Entities;
using Cardo.Platform;
using Cardo.Platform.Security;
using Cardo.ServerControl.Contracts;
using Cardo.ServerControl.Infrastructure;
using Cardo.ServerControl.Security;
using Cardo.ServerControl.Stores;
using Cardo.Shared.Abstractions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace Cardo.ServerControl.Services;

/// <summary>服务器代理入网：一次性 token、证书签发与撤销。</summary>
public sealed class ServerEnrollmentService(
    CardoDbContext db,
    ServerAgentCertificateService certificates,
    ServerAgentRuntimeStore runtime,
    ServerAgentSessionHub hub,
    IOptions<ServerOptions> options,
    AuditEventWriter audit,
    IClock clock)
{
    public async Task<ServerEnrollmentTokenResponse> CreateTokenAsync(
        Guid id,
        Actor actor,
        CancellationToken cancellationToken)
    {
        var server = await GetEntityAsync(id, cancellationToken);

        if (server.Status != ServerStatuses.Active)
        {
            throw BusinessErrorException.Conflict("server_disabled", "服务器已禁用，不能创建入网 token。");
        }

        var token = AgentCaService.GenerateToken();
        var now = clock.UtcNow;
        var expiresAt = now.AddMinutes(options.Value.EnrollmentTokenMinutes);

        db.ServerEnrollmentTokens.Add(new ServerEnrollmentToken
        {
            Id = Guid.CreateVersion7(),
            ServerId = server.Id,
            TokenHash = AgentCaService.HashToken(token),
            ExpiresAt = expiresAt,
            CreatedByUserId = actor.Id,
            CreatedAt = now,
        });

        await using (var transaction = await db.Database.BeginTransactionAsync(cancellationToken))
        {
            await db.SaveChangesAsync(cancellationToken);

            await audit.WriteAsync(
                "server.enrollment_token_created",
                actor.Id,
                actor.Name,
                "server",
                server.Id.ToString(),
                JsonSerializer.Serialize(new { expiresAt }),
                actor.IpAddress,
                cancellationToken);

            await transaction.CommitAsync(cancellationToken);
        }

        return new ServerEnrollmentTokenResponse(
            token,
            expiresAt,
            certificates.PanelUrl,
            certificates.ServerCertificateSha256);
    }

    public async Task<ServerEnrollmentResponse> EnrollAsync(
        ServerEnrollmentRequest request,
        string? ipAddress,
        CancellationToken cancellationToken)
    {
        var token = (request.Token ?? string.Empty).Trim();
        var csrPem = (request.CsrPem ?? string.Empty).Trim();

        if (token.Length == 0
            || token.Length > 512
            || csrPem.Length == 0
            || csrPem.Length > 16_384
            || !csrPem.Contains("CERTIFICATE REQUEST", StringComparison.Ordinal))
        {
            throw BusinessErrorException.Invalid("server_enrollment_invalid", "入网 token 或 CSR 不合法。");
        }

        var hash = AgentCaService.HashToken(token);
        var now = clock.UtcNow;

        // 先校验服务器状态，再消费 token；服务器已禁用时不能把 token 白白烧掉。
        var candidate = await db.ServerEnrollmentTokens
            .AsNoTracking()
            .FirstOrDefaultAsync(x => x.TokenHash == hash, cancellationToken);

        if (candidate is null || candidate.UsedAt is not null || candidate.ExpiresAt <= now)
        {
            throw BusinessErrorException.Invalid(
                "server_enrollment_invalid",
                "入网 token 无效、已使用或已过期。");
        }

        var server = await db.Servers
                         .AsNoTracking()
                         .FirstOrDefaultAsync(
                             x => x.Id == candidate.ServerId
                                  && x.DeletedAt == null
                                  && x.Status == ServerStatuses.Active,
                             cancellationToken)
                     ?? throw BusinessErrorException.Invalid(
                         "server_enrollment_invalid",
                         "服务器不存在或已禁用。");

        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);

        var consumed = await db.ServerEnrollmentTokens
            .Where(x => x.Id == candidate.Id && x.UsedAt == null && x.ExpiresAt > now)
            .ExecuteUpdateAsync(
                setters => setters.SetProperty(x => x.UsedAt, now),
                cancellationToken);

        if (consumed == 0)
        {
            throw BusinessErrorException.Invalid(
                "server_enrollment_invalid",
                "入网 token 无效、已使用或已过期。");
        }

        var signed = await certificates.SignAsync(server.Id, csrPem, cancellationToken);

        // 新入网证书取代该服务器此前所有有效证书，避免旧证书在有效期内继续以节点身份连接。
        await certificates.RevokeActiveForEnrollmentAsync(server.Id, cancellationToken);

        db.ServerAgentCertificates.Add(new ServerAgentCertificate
        {
            Id = Guid.CreateVersion7(),
            ServerId = server.Id,
            Serial = signed.Serial,
            IssuedAt = now,
            ExpiresAt = signed.ExpiresAt,
        });

        // token 一次性使用，成功消费后直接删除，避免过期行堆积。
        await db.ServerEnrollmentTokens
            .Where(x => x.Id == candidate.Id)
            .ExecuteDeleteAsync(cancellationToken);

        await db.SaveChangesAsync(cancellationToken);

        await audit.WriteAsync(
            "server.agent.enrolled",
            null,
            "server-agent",
            "server",
            server.Id.ToString(),
            JsonSerializer.Serialize(new
            {
                agentVersion = Trim(request.AgentVersion, 50),
                os = Trim(request.Os, 50),
                arch = Trim(request.Arch, 50),
                serial = signed.Serial,
                tokenCreatedByUserId = candidate.CreatedByUserId,
            }),
            ipAddress,
            cancellationToken,
            actorType: "agent");

        await transaction.CommitAsync(cancellationToken);

        return new ServerEnrollmentResponse(
            server.Id,
            signed.CertificatePem,
            await certificates.GetCaPemAsync(cancellationToken),
            signed.ExpiresAt);
    }

    public async Task RevokeAsync(Guid id, Actor actor, CancellationToken cancellationToken)
    {
        var server = await GetEntityAsync(id, cancellationToken);

        await using (var transaction = await db.Database.BeginTransactionAsync(cancellationToken))
        {
            await certificates.RevokeAsync(id, cancellationToken);

            await audit.WriteAsync(
                "server.agent.revoked",
                actor.Id,
                actor.Name,
                "server",
                server.Id.ToString(),
                JsonSerializer.Serialize(new { server.Name }),
                actor.IpAddress,
                cancellationToken);

            await transaction.CommitAsync(cancellationToken);
        }

        await hub.TerminateAsync(id, "certificate_revoked", cancellationToken);
        await runtime.MarkOfflineAsync(id, "certificate revoked", cancellationToken);
    }

    private async Task<ServerNode> GetEntityAsync(Guid id, CancellationToken cancellationToken)
        => await db.Servers.FirstOrDefaultAsync(
               x => x.Id == id && x.DeletedAt == null,
               cancellationToken)
           ?? throw BusinessErrorException.NotFound("服务器");

    private static string? Trim(string? value, int maxLength)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return null;
        }

        var trimmed = value.Trim();
        return trimmed.Length <= maxLength ? trimmed : trimmed[..maxLength];
    }
}
