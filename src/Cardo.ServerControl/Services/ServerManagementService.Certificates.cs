using System.Text.Json;
using Cardo.ServerControl.Contracts;
using Cardo.ServerControl.Infrastructure;
using Cardo.Shared.Abstractions;
using Microsoft.EntityFrameworkCore;

namespace Cardo.ServerControl.Services;

/// <summary>代理客户端证书查询。</summary>
public sealed partial class ServerManagementService
{
    /// <summary>当前有效的代理客户端证书；尚未入网时返回 <c>null</c>。</summary>
    public async Task<ServerAgentCertificateResponse?> GetCertificateAsync(
        Guid id,
        Actor actor,
        CancellationToken cancellationToken)
    {
        await GetEntityAsync(id, cancellationToken);

        var row = await db.ServerAgentCertificates
            .AsNoTracking()
            .Where(x => x.ServerId == id && x.RevokedAt == null)
            .OrderByDescending(x => x.IssuedAt)
            .FirstOrDefaultAsync(cancellationToken);

        if (row is null)
        {
            return null;
        }

        await audit.WriteAsync(
            "server.agent.certificate_read",
            actor.Id,
            actor.Name,
            "server",
            id.ToString(),
            JsonSerializer.Serialize(new { row.Serial, row.ExpiresAt }),
            actor.IpAddress,
            cancellationToken);

        return new ServerAgentCertificateResponse(
            row.Serial,
            row.PreviousSerial,
            row.IssuedAt,
            row.ExpiresAt);
    }
}
