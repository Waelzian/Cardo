using Cardo.Data;
using Cardo.Identity.Settings;
using Cardo.Data.Entities;
using Cardo.Identity.Models;
using Cardo.Identity.Security;
using Cardo.Identity.Stores;
using Cardo.Platform;
using Cardo.Shared;
using Cardo.Shared.Abstractions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Npgsql;

namespace Cardo.Identity.Services;

/// <summary>客户端管理。类型决定允许的授权模式；client_id 与类型创建后不可变。</summary>
public sealed partial class ClientAdminService
{
    private readonly IdpDbContext db;
    private readonly NpgsqlDataSource dataSource;
    private readonly TokenRevocationStore revocations;
    private readonly ClientAuthCache clientCache;
    private readonly IdpAuditEventWriter audit;
    private readonly IClock clock;
    private readonly ILogger<ClientAdminService> logger;

    public ClientAdminService(
        IdpDbContext db,
        NpgsqlDataSource dataSource,
        TokenRevocationStore revocations,
        ClientAuthCache clientCache,
        IdpAuditEventWriter audit,
        IClock clock,
        ILogger<ClientAdminService> logger)
    {
        this.db = db;
        this.dataSource = dataSource;
        this.revocations = revocations;
        this.clientCache = clientCache;
        this.audit = audit;
        this.clock = clock;
        this.logger = logger;
    }

    public async Task<ClientListResult> ListAsync(
        string? search,
        string? type,
        bool? enabled,
        int page,
        int pageSize,
        CancellationToken cancellationToken)
    {
        page = Math.Max(page, 1);
        pageSize = Math.Clamp(pageSize, 1, 100);

        var query = db.OidcClients.AsNoTracking();

        if (!string.IsNullOrWhiteSpace(search))
        {
            var term = $"%{search.Trim()}%";
            query = query.Where(x => EF.Functions.ILike(x.ClientId, term)
                                     || EF.Functions.ILike(x.DisplayName, term));
        }

        if (!string.IsNullOrWhiteSpace(type) && OidcClientTypes.IsValid(type))
        {
            query = query.Where(x => x.Type == type);
        }

        if (enabled is not null)
        {
            query = query.Where(x => x.Enabled == enabled);
        }

        var total = await query.CountAsync(cancellationToken);
        var rows = await query
            .OrderBy(x => x.ClientId)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync(cancellationToken);

        return new ClientListResult(rows.Select(ToSummary).ToList(), total);
    }

    public async Task<ClientDetail> GetAsync(Guid id, CancellationToken cancellationToken)
    {
        var client = await LoadAsync(id, tracking: false, cancellationToken);
        return ToDetail(client);
    }

    /// <summary>删除客户端并撤销其全部运行面令牌与待处理授权。</summary>
    public async Task DeleteAsync(
        Guid id,
        Guid actorId,
        string? actorName,
        CancellationToken cancellationToken)
    {
        var client = await LoadAsync(id, tracking: true, cancellationToken);
        EnsureNotSystem(client);

        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        await revocations.RevokeByClientAsync(
            client.ClientId,
            cancellationToken,
            transaction.AsNpgsql());

        db.OidcClients.Remove(client);
        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        clientCache.InvalidateAll();

        await RefreshCorsAsync(cancellationToken);
        await WriteAuditAsync("oidc.client.deleted", actorId, actorName, id, null, cancellationToken);
    }

    public async Task<CreatedClientSecret> CreateSecretAsync(
        Guid id,
        Guid actorId,
        string? actorName,
        CancellationToken cancellationToken)
    {
        var client = await LoadAsync(id, tracking: false, cancellationToken);
        EnsureNotSystem(client);

        if (!OidcClientTypes.IsConfidential(client.Type))
        {
            throw BusinessErrorException.Invalid("public_client", "公开客户端不持有客户端密钥。");
        }

        var activeCount = client.Secrets.Count(x => x.RevokedAt is null);
        if (activeCount >= 5)
        {
            throw BusinessErrorException.Conflict("too_many_secrets", "同一客户端最多保留 5 个可用密钥。");
        }

        var generated = OidcTokenGenerator.NewClientSecret();
        var secret = new OidcClientSecret
        {
            Id = Guid.CreateVersion7(),
            ClientId = client.Id,
            SecretHash = generated.Hash,
            Hint = generated.Hint,
            CreatedAt = clock.UtcNow,
            CreatedBy = actorId,
        };

        db.OidcClientSecrets.Add(secret);
        await db.SaveChangesAsync(cancellationToken);
        clientCache.InvalidateAll();

        await WriteAuditAsync("oidc.client.secret.created", actorId, actorName, secret.Id, null, cancellationToken);

        return new CreatedClientSecret(secret.Id, secret.Hint, generated.Plaintext, secret.CreatedAt);
    }

    public async Task RevokeSecretAsync(
        Guid id,
        Guid secretId,
        Guid actorId,
        string? actorName,
        CancellationToken cancellationToken)
    {
        var client = await LoadAsync(id, tracking: false, cancellationToken);
        EnsureNotSystem(client);
        var secret = await db.OidcClientSecrets
                         .FirstOrDefaultAsync(x => x.Id == secretId && x.ClientId == client.Id, cancellationToken)
                     ?? throw BusinessErrorException.NotFound("客户端密钥");

        if (secret.RevokedAt is not null)
        {
            return;
        }

        secret.RevokedAt = clock.UtcNow;
        await db.SaveChangesAsync(cancellationToken);
        clientCache.InvalidateAll();
        await WriteAuditAsync("oidc.client.secret.revoked", actorId, actorName, secret.Id, null, cancellationToken);
    }

    private static void EnsureNotSystem(OidcClient client)
    {
        if (client.IsSystem)
        {
            throw BusinessErrorException.Conflict(
                "system_client_protected",
                "系统客户端由平台维护，不能通过管理 API 修改、删除或轮换密钥。");
        }
    }

    private async Task RefreshCorsAsync(CancellationToken cancellationToken)
    {
        try
        {
            await OidcCorsOrigins.RefreshAsync(dataSource, cancellationToken);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogWarning(ex, "客户端变更后刷新 CORS origin 白名单失败。");
        }
    }

    private Task WriteAuditAsync(
        string action,
        Guid actorId,
        string? actorName,
        Guid targetId,
        string? detail,
        CancellationToken cancellationToken)
        => audit.WriteAsync(
            action,
            actorId,
            actorName,
            "oidc_client",
            targetId.ToString(),
            detail,
            null,
            cancellationToken);
}
