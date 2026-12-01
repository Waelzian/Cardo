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

        return new ServerEnrollmentTokenResponse(
            token,
            expiresAt,
            certificates.PanelUrl,
            certificates.ServerCertificateSha256);
    }

    public async Task<ServerEnrollmentResponse> EnrollAsync(
        ServerEnrollmentRequest request,
        CancellationToken cancellationToken)
    {
        var token = (request.Token ?? string.Empty).Trim();

        if (token.Length == 0 || string.IsNullOrWhiteSpace(request.CsrPem))
        {
            throw BusinessErrorException.Invalid("server_enrollment_invalid", "入网 token 或 CSR 不合法。");
        }

        var hash = AgentCaService.HashToken(token);
        var now = clock.UtcNow;

        var consumed = await db.ServerEnrollmentTokens
            .Where(x => x.TokenHash == hash && x.UsedAt == null && x.ExpiresAt > now)
            .ExecuteUpdateAsync(
                setters => setters.SetProperty(x => x.UsedAt, now),
                cancellationToken);

        if (consumed == 0)
        {
            throw BusinessErrorException.Invalid(
                "server_enrollment_invalid",
                "入网 token 无效、已使用或已过期。");
        }

        var row = await db.ServerEnrollmentTokens
                      .AsNoTracking()
                      .FirstAsync(x => x.TokenHash == hash, cancellationToken);

        var server = await db.Servers
                         .FirstOrDefaultAsync(
                             x => x.Id == row.ServerId
                                  && x.DeletedAt == null
                                  && x.Status == ServerStatuses.Active,
                             cancellationToken)
                     ?? throw BusinessErrorException.Invalid(
                         "server_enrollment_invalid",
                         "服务器不存在或已禁用。");

        var signed = await certificates.SignAsync(server.Id, request.CsrPem, cancellationToken);

        db.ServerAgentCertificates.Add(new ServerAgentCertificate
        {
            Id = Guid.CreateVersion7(),
            ServerId = server.Id,
            Serial = signed.Serial,
            IssuedAt = now,
            ExpiresAt = signed.ExpiresAt,
        });

        await db.SaveChangesAsync(cancellationToken);

        await audit.WriteAsync(
            "server.agent.enrolled",
            row.CreatedByUserId,
            "server-agent",
            "server",
            server.Id.ToString(),
            JsonSerializer.Serialize(new
            {
                agentVersion = Trim(request.AgentVersion, 50),
                os = Trim(request.Os, 50),
                arch = Trim(request.Arch, 50),
                serial = signed.Serial,
            }),
            null,
            cancellationToken);

        return new ServerEnrollmentResponse(
            server.Id,
            signed.CertificatePem,
            await certificates.GetCaPemAsync(cancellationToken),
            signed.ExpiresAt);
    }

    public async Task RevokeAsync(Guid id, Actor actor, CancellationToken cancellationToken)
    {
        var server = await GetEntityAsync(id, cancellationToken);
        await certificates.RevokeAsync(id, cancellationToken);
        await runtime.MarkOfflineAsync(id, "certificate revoked", cancellationToken);

        await audit.WriteAsync(
            "server.agent.revoked",
            actor.Id,
            actor.Name,
            "server",
            server.Id.ToString(),
            JsonSerializer.Serialize(new { server.Name }),
            actor.IpAddress,
            cancellationToken);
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
