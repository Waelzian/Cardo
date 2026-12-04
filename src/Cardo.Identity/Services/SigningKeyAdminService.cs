using Cardo.Data;
using Cardo.Identity.Settings;
using Cardo.Identity.Models;
using Cardo.Platform;
using Microsoft.EntityFrameworkCore;

namespace Cardo.Identity.Services;

/// <summary>签名密钥查看与轮换。轮换由管理员显式触发，旧钥至少保留 24 小时。</summary>
public sealed class SigningKeyAdminService(
    IdpDbContext db,
    SigningKeyService signingKeys,
    IdpAuditEventWriter audit)
{
    public async Task<IReadOnlyList<SigningKeyInfo>> ListAsync(CancellationToken cancellationToken)
    {
        await signingKeys.GetActiveAsync(cancellationToken);

        return await db.OidcSigningKeys
            .AsNoTracking()
            .OrderByDescending(x => x.Status == "active")
            .ThenByDescending(x => x.ActivatedAt)
            .Select(x => new SigningKeyInfo(
                x.Kid,
                x.Alg,
                x.Status,
                x.CreatedAt,
                x.ActivatedAt,
                x.RetireAt,
                x.RetiredAt))
            .ToListAsync(cancellationToken);
    }

    public async Task<SigningKeyInfo> RotateAsync(
        Guid actorId,
        string? actorName,
        CancellationToken cancellationToken)
    {
        var material = await signingKeys.RotateAsync(cancellationToken);

        var key = await db.OidcSigningKeys
            .AsNoTracking()
            .FirstAsync(x => x.Kid == material.Kid, cancellationToken);

        await audit.WriteAsync(
            "oidc.signing_key.rotated",
            actorId,
            actorName,
            "oidc_signing_key",
            key.Kid,
            null,
            null,
            cancellationToken);

        return new SigningKeyInfo(
            key.Kid,
            key.Alg,
            key.Status,
            key.CreatedAt,
            key.ActivatedAt,
            key.RetireAt,
            key.RetiredAt);
    }
}
