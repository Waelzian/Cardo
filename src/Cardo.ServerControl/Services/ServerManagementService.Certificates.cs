using System.Text.Json;
using Cardo.ServerControl.Contracts;
using Cardo.ServerControl.Infrastructure;
using Cardo.Shared.Abstractions;
using Microsoft.EntityFrameworkCore;

namespace Cardo.ServerControl.Services;

/// <summary>代理客户端证书查询。</summary>
public sealed partial class ServerManagementService
{
    /// <summary>
    /// 最近一条代理客户端证书记录；尚未入网时返回 <c>null</c>。
    /// 已吊销的证书也要返回，前端据此区分“未入网”与“已吊销”并给出重新入网引导。
    /// </summary>
    public async Task<ServerAgentCertificateResponse?> GetCertificateAsync(
        Guid id,
        Actor actor,
        CancellationToken cancellationToken)
    {
        await GetEntityAsync(id, cancellationToken);

        var row = await db.ServerAgentCertificates
            .AsNoTracking()
            .Where(x => x.ServerId == id)
            .OrderByDescending(x => x.IssuedAt)
            .ThenByDescending(x => x.Id)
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
            JsonSerializer.Serialize(new { row.Serial, row.ExpiresAt, row.RevokedAt }),
            actor.IpAddress,
            cancellationToken);

        return new ServerAgentCertificateResponse(
            row.Serial,
            row.PreviousSerial,
            row.IssuedAt,
            row.ExpiresAt,
            row.RevokedAt);
    }
}
