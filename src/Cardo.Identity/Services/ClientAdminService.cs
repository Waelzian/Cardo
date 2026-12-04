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
public sealed class ClientAdminService(
    IdpDbContext db,
    NpgsqlDataSource dataSource,
    TokenRevocationStore revocations,
    IdpAuditEventWriter audit,
    IClock clock,
    ILogger<ClientAdminService> logger)
{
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

    public async Task<CreatedClientResult> CreateAsync(
        CreateClientInput input,
        Guid actorId,
        string? actorName,
        CancellationToken cancellationToken)
    {
        var clientId = input.ClientId.Trim();
        OidcValidation.ValidateClientId(clientId);
        OidcValidation.ValidateClientInput(
            input.DisplayName,
            input.Description,
            input.Type,
            input.ConsentMode,
            input.AllowOfflineAccess,
            input.RedirectUris,
            input.PostLogoutRedirectUris,
            input.AccessTokenLifetimeSeconds,
            input.IdTokenLifetimeSeconds,
            input.RefreshTokenLifetimeDays);

        if (await db.OidcClients.AnyAsync(x => x.ClientId == clientId, cancellationToken))
        {
            throw BusinessErrorException.Conflict("duplicate_client_id", "该 client_id 已被使用。");
        }

        var (resources, scopes) = await ValidateAllowedAsync(
            input.AllowedResourceIds,
            input.AllowedScopeIds,
            input.AllowOfflineAccess,
            input.Type,
            cancellationToken);

        var now = clock.UtcNow;
        var client = new OidcClient
        {
            Id = Guid.CreateVersion7(),
            ClientId = clientId,
            DisplayName = input.DisplayName.Trim(),
            Description = Clean(input.Description),
            Type = input.Type,
            Enabled = input.Enabled,
            ConsentMode = input.ConsentMode,
            AllowOfflineAccess = input.AllowOfflineAccess,
            AccessTokenLifetimeSeconds = input.AccessTokenLifetimeSeconds,
            IdTokenLifetimeSeconds = input.IdTokenLifetimeSeconds,
            RefreshTokenLifetimeDays = input.RefreshTokenLifetimeDays,
            CreatedAt = now,
            UpdatedAt = now,
        };

        AddRedirectUris(client, input.RedirectUris, input.PostLogoutRedirectUris, now);
        AddAllowed(client, resources, scopes, now);

        string? secret = null;
        if (OidcClientTypes.IsConfidential(client.Type))
        {
            var generated = OidcTokenGenerator.NewClientSecret();
            secret = generated.Plaintext;

            client.Secrets.Add(new OidcClientSecret
            {
                Id = Guid.CreateVersion7(),
                ClientId = client.Id,
                SecretHash = generated.Hash,
                Hint = generated.Hint,
                CreatedAt = now,
                CreatedBy = actorId,
            });
        }

        db.OidcClients.Add(client);

        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException ex) when (DbErrors.IsUniqueViolation(ex, out _))
        {
            throw BusinessErrorException.Conflict("duplicate_client_id", "该 client_id 已被使用。");
        }

        await RefreshCorsAsync(cancellationToken);
        await WriteAuditAsync("oidc.client.created", actorId, actorName, client.Id, null, cancellationToken);

        var created = await LoadAsync(client.Id, tracking: false, cancellationToken);
        return new CreatedClientResult(ToDetail(created), secret);
    }

    public async Task<ClientDetail> UpdateAsync(
        Guid id,
        UpdateClientInput input,
        Guid actorId,
        string? actorName,
        CancellationToken cancellationToken)
    {
        var client = await LoadAsync(id, tracking: true, cancellationToken);

        OidcValidation.ValidateClientInput(
            input.DisplayName,
            input.Description,
            client.Type,
            input.ConsentMode,
            input.AllowOfflineAccess,
            input.RedirectUris,
            input.PostLogoutRedirectUris,
            input.AccessTokenLifetimeSeconds,
            input.IdTokenLifetimeSeconds,
            input.RefreshTokenLifetimeDays);

        var existingResourceIds = client.AllowedResources.Select(x => x.ResourceId).ToHashSet();
        var (resources, scopes) = await ValidateAllowedAsync(
            input.AllowedResourceIds,
            input.AllowedScopeIds,
            input.AllowOfflineAccess,
            client.Type,
            cancellationToken,
            allowDisabledExisting: !input.Enabled,
            existingResourceIds: existingResourceIds);

        var wasEnabled = client.Enabled;
        var previousOfflineAccess = client.AllowOfflineAccess;
        var previousScopeNames = client.AllowedScopes
            .Where(x => x.Scope is not null)
            .Select(x => x.Scope!.Name)
            .ToHashSet(StringComparer.Ordinal);
        var previousResourceIdentifiers = client.AllowedResources
            .Where(x => x.Resource is not null)
            .Select(x => x.Resource!.Identifier)
            .ToHashSet(StringComparer.Ordinal);

        var now = clock.UtcNow;
        client.DisplayName = input.DisplayName.Trim();
        client.Description = Clean(input.Description);
        client.Enabled = input.Enabled;
        client.ConsentMode = input.ConsentMode;
        client.AllowOfflineAccess = input.AllowOfflineAccess;
        client.AccessTokenLifetimeSeconds = input.AccessTokenLifetimeSeconds;
        client.IdTokenLifetimeSeconds = input.IdTokenLifetimeSeconds;
        client.RefreshTokenLifetimeDays = input.RefreshTokenLifetimeDays;
        client.UpdatedAt = now;

        SyncRedirectUris(client, input.RedirectUris, input.PostLogoutRedirectUris, now);
        SyncAllowed(client, resources, scopes, now);

        var currentScopeNames = scopes.Select(x => x.Name).ToHashSet(StringComparer.Ordinal);
        var removedScopes = previousScopeNames
            .Where(scope => !currentScopeNames.Contains(scope))
            .ToList();
        var currentResourceIdentifiers = resources.Select(x => x.Identifier).ToHashSet(StringComparer.Ordinal);
        var removedResources = previousResourceIdentifiers
            .Where(identifier => !currentResourceIdentifiers.Contains(identifier))
            .ToList();

        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);

        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException)
        {
            throw BusinessErrorException.Conflict("concurrency_conflict", "该客户端已被他人修改，请刷新后重试。");
        }

        var npgsqlTransaction = transaction.AsNpgsql();

        // 停用客户端时立即撤销其全部运行面令牌与待处理授权。
        if (wasEnabled && !input.Enabled)
        {
            await revocations.RevokeByClientAsync(
                client.ClientId,
                cancellationToken,
                npgsqlTransaction);
        }
        else if (input.Enabled
                 && ((previousOfflineAccess && !input.AllowOfflineAccess)
                     || removedScopes.Contains(CardoScopes.OfflineAccess)))
        {
            // 关闭离线访问：该客户端的 refresh 族全部失效。
            await revocations.RevokeFamiliesByClientAsync(
                client.ClientId,
                cancellationToken,
                npgsqlTransaction);
        }
        else if (input.Enabled)
        {
            // 移除资源或 scope 时只撤销受影响的 refresh 族（含其 access token）。
            foreach (var resourceIdentifier in removedResources)
            {
                await revocations.RevokeFamiliesByClientResourceAsync(
                    client.ClientId,
                    resourceIdentifier,
                    cancellationToken,
                    npgsqlTransaction);
            }

            foreach (var scopeName in removedScopes)
            {
                await revocations.RevokeFamiliesByClientScopeAsync(
                    client.ClientId,
                    scopeName,
                    cancellationToken,
                    npgsqlTransaction);
            }
        }

        await transaction.CommitAsync(cancellationToken);

        await RefreshCorsAsync(cancellationToken);
        await WriteAuditAsync("oidc.client.updated", actorId, actorName, client.Id, null, cancellationToken);

        var updated = await LoadAsync(client.Id, tracking: false, cancellationToken);
        return ToDetail(updated);
    }

    /// <summary>删除客户端并撤销其全部运行面令牌与待处理授权。</summary>
    public async Task DeleteAsync(
        Guid id,
        Guid actorId,
        string? actorName,
        CancellationToken cancellationToken)
    {
        var client = await LoadAsync(id, tracking: true, cancellationToken);

        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        await revocations.RevokeByClientAsync(
            client.ClientId,
            cancellationToken,
            transaction.AsNpgsql());

        db.OidcClients.Remove(client);
        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);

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
        var secret = await db.OidcClientSecrets
                         .FirstOrDefaultAsync(x => x.Id == secretId && x.ClientId == client.Id, cancellationToken)
                     ?? throw BusinessErrorException.NotFound("客户端密钥");

        if (secret.RevokedAt is not null)
        {
            return;
        }

        secret.RevokedAt = clock.UtcNow;
        await db.SaveChangesAsync(cancellationToken);
        await WriteAuditAsync("oidc.client.secret.revoked", actorId, actorName, secret.Id, null, cancellationToken);
    }

    private async Task<OidcClient> LoadAsync(Guid id, bool tracking, CancellationToken cancellationToken)
    {
        var query = db.OidcClients
            .Include(x => x.RedirectUris)
            .Include(x => x.Secrets)
            .Include(x => x.AllowedResources).ThenInclude(x => x.Resource)
            .Include(x => x.AllowedScopes).ThenInclude(x => x.Scope).ThenInclude(x => x!.Resource)
            .AsQueryable();

        if (!tracking)
        {
            query = query.AsNoTracking();
        }

        return await query.FirstOrDefaultAsync(x => x.Id == id, cancellationToken)
               ?? throw BusinessErrorException.NotFound("客户端");
    }

    private async Task<(IReadOnlyList<OidcResource> Resources, IReadOnlyList<OidcScope> Scopes)> ValidateAllowedAsync(
        IReadOnlyCollection<Guid> resourceIds,
        IReadOnlyCollection<Guid> scopeIds,
        bool allowOfflineAccess,
        string clientType,
        CancellationToken cancellationToken,
        bool allowDisabledExisting = false,
        IReadOnlySet<Guid>? existingResourceIds = null)
    {
        var wantedResources = resourceIds.Distinct().ToList();
        var resources = await db.OidcResources
            .Where(x => wantedResources.Contains(x.Id))
            .ToListAsync(cancellationToken);

        if (resources.Count != wantedResources.Count)
        {
            throw BusinessErrorException.Invalid("unknown_resource", "包含不存在的资源。");
        }

        if (resources.Any(x => !x.Enabled
                               && !(allowDisabledExisting
                                    && existingResourceIds?.Contains(x.Id) == true)))
        {
            throw BusinessErrorException.Invalid("resource_disabled", "不能给客户端绑定已停用的资源。");
        }

        var wantedScopes = scopeIds.Distinct().ToList();
        var scopes = await db.OidcScopes
            .Where(x => wantedScopes.Contains(x.Id))
            .ToListAsync(cancellationToken);

        if (scopes.Count != wantedScopes.Count)
        {
            throw BusinessErrorException.Invalid("unknown_scope", "包含不存在的 Scope。");
        }

        var offline = await db.OidcScopes
            .FirstOrDefaultAsync(x => x.Name == CardoScopes.OfflineAccess, cancellationToken);

        if (offline is not null)
        {
            scopes.RemoveAll(x => x.Id == offline.Id);

            if (allowOfflineAccess && OidcClientTypes.AllowsRefreshToken(clientType))
            {
                scopes.Add(offline);
            }
        }

        foreach (var scope in scopes.Where(x => x.ResourceId is not null))
        {
            if (!wantedResources.Contains(scope.ResourceId!.Value))
            {
                throw BusinessErrorException.Invalid(
                    "scope_resource_mismatch",
                    $"Scope {scope.Name} 属于未选择的资源。");
            }
        }

        return (resources, scopes);
    }

    private static void AddRedirectUris(
        OidcClient client,
        IReadOnlyList<string> redirectUris,
        IReadOnlyList<string> postLogoutUris,
        DateTimeOffset now)
    {
        foreach (var uri in Distinct(redirectUris))
        {
            client.RedirectUris.Add(new OidcClientRedirectUri
            {
                Id = Guid.CreateVersion7(),
                ClientId = client.Id,
                Uri = uri,
                Kind = OidcRedirectUriKinds.Redirect,
                CreatedAt = now,
            });
        }

        foreach (var uri in Distinct(postLogoutUris))
        {
            client.RedirectUris.Add(new OidcClientRedirectUri
            {
                Id = Guid.CreateVersion7(),
                ClientId = client.Id,
                Uri = uri,
                Kind = OidcRedirectUriKinds.PostLogout,
                CreatedAt = now,
            });
        }
    }

    private void SyncRedirectUris(
        OidcClient client,
        IReadOnlyList<string> redirectUris,
        IReadOnlyList<string> postLogoutUris,
        DateTimeOffset now)
    {
        var desired = Distinct(redirectUris)
            .Select(x => (Uri: x, Kind: OidcRedirectUriKinds.Redirect))
            .Concat(Distinct(postLogoutUris)
                .Select(x => (Uri: x, Kind: OidcRedirectUriKinds.PostLogout)))
            .ToList();

        var toRemove = client.RedirectUris
            .Where(current => !desired.Any(x => x.Uri == current.Uri && x.Kind == current.Kind))
            .ToList();

        db.OidcClientRedirectUris.RemoveRange(toRemove);

        foreach (var item in desired.Where(x => !client.RedirectUris.Any(c => c.Uri == x.Uri && c.Kind == x.Kind)))
        {
            db.OidcClientRedirectUris.Add(new OidcClientRedirectUri
            {
                Id = Guid.CreateVersion7(),
                ClientId = client.Id,
                Uri = item.Uri,
                Kind = item.Kind,
                CreatedAt = now,
            });
        }
    }

    private static void AddAllowed(
        OidcClient client,
        IReadOnlyList<OidcResource> resources,
        IReadOnlyList<OidcScope> scopes,
        DateTimeOffset now)
    {
        foreach (var resource in resources)
        {
            client.AllowedResources.Add(new OidcClientAllowedResource
            {
                ClientId = client.Id,
                ResourceId = resource.Id,
                CreatedAt = now,
            });
        }

        foreach (var scope in scopes)
        {
            client.AllowedScopes.Add(new OidcClientAllowedScope
            {
                ClientId = client.Id,
                ScopeId = scope.Id,
                CreatedAt = now,
            });
        }
    }

    private void SyncAllowed(
        OidcClient client,
        IReadOnlyList<OidcResource> resources,
        IReadOnlyList<OidcScope> scopes,
        DateTimeOffset now)
    {
        var wantedResourceIds = resources.Select(x => x.Id).ToHashSet();
        var wantedScopeIds = scopes.Select(x => x.Id).ToHashSet();

        db.OidcClientAllowedResources.RemoveRange(
            client.AllowedResources.Where(x => !wantedResourceIds.Contains(x.ResourceId)));
        db.OidcClientAllowedScopes.RemoveRange(
            client.AllowedScopes.Where(x => !wantedScopeIds.Contains(x.ScopeId)));

        foreach (var resource in resources.Where(x => client.AllowedResources.All(a => a.ResourceId != x.Id)))
        {
            db.OidcClientAllowedResources.Add(new OidcClientAllowedResource
            {
                ClientId = client.Id,
                ResourceId = resource.Id,
                CreatedAt = now,
            });
        }

        foreach (var scope in scopes.Where(x => client.AllowedScopes.All(a => a.ScopeId != x.Id)))
        {
            db.OidcClientAllowedScopes.Add(new OidcClientAllowedScope
            {
                ClientId = client.Id,
                ScopeId = scope.Id,
                CreatedAt = now,
            });
        }
    }

    private static ClientSummary ToSummary(OidcClient client)
        => new(
            client.Id,
            client.ClientId,
            client.DisplayName,
            client.Type,
            client.Enabled,
            client.ConsentMode,
            client.AllowOfflineAccess,
            OidcClientTypes.GrantTypes(client.Type),
            client.CreatedAt,
            client.UpdatedAt);

    private static ClientDetail ToDetail(OidcClient client)
        => new(
            ToSummary(client),
            client.Description,
            client.RedirectUris
                .Where(x => x.Kind == OidcRedirectUriKinds.Redirect)
                .OrderBy(x => x.Uri)
                .Select(x => x.Uri)
                .ToList(),
            client.RedirectUris
                .Where(x => x.Kind == OidcRedirectUriKinds.PostLogout)
                .OrderBy(x => x.Uri)
                .Select(x => x.Uri)
                .ToList(),
            client.Secrets
                .OrderByDescending(x => x.CreatedAt)
                .Select(x => new ClientSecretInfo(x.Id, x.Hint, x.CreatedAt, x.ExpiresAt, x.RevokedAt))
                .ToList(),
            client.AllowedResources
                .Where(x => x.Resource is not null)
                .OrderBy(x => x.Resource!.Identifier)
                .Select(x => new ClientResourceInfo(
                    x.Resource!.Id,
                    x.Resource.Identifier,
                    x.Resource.DisplayName,
                    x.Resource.Enabled))
                .ToList(),
            client.AllowedScopes
                .Where(x => x.Scope is not null)
                .OrderBy(x => x.Scope!.Name)
                .Select(x => new ClientScopeInfo(
                    x.Scope!.Id,
                    x.Scope.Name,
                    x.Scope.DisplayName,
                    x.Scope.Description,
                    x.Scope.ResourceId,
                    x.Scope.Resource?.Identifier,
                    x.Scope.Resource?.DisplayName,
                    x.Scope.IsBuiltin))
                .ToList(),
            client.AccessTokenLifetimeSeconds,
            client.IdTokenLifetimeSeconds,
            client.RefreshTokenLifetimeDays,
            BuildWarnings(client));

    /// <summary>
    /// 保存与读取时都给出警示：绑定了资源却没有任何该资源下的业务 Scope，
    /// 令牌无法携带业务授权。平台 Scope 不计入业务 Scope。
    /// </summary>
    private static IReadOnlyList<string> BuildWarnings(OidcClient client)
    {
        var resourceIdsWithScopes = client.AllowedScopes
            .Where(x => x.Scope?.ResourceId is not null)
            .Select(x => x.Scope!.ResourceId!.Value)
            .ToHashSet();

        return client.AllowedResources
            .Where(x => x.Resource is not null && !resourceIdsWithScopes.Contains(x.ResourceId))
            .OrderBy(x => x.Resource!.Identifier)
            .Select(x => $"资源「{x.Resource!.DisplayName}」未授权任何业务 Scope，令牌无法获得该资源的业务权限。")
            .ToList();
    }

    private static List<string> Distinct(IReadOnlyList<string> values)
        => values
            .Select(x => x.Trim())
            .Where(x => x.Length > 0)
            .Distinct(StringComparer.Ordinal)
            .ToList();

    private static string? Clean(string? value)
        => string.IsNullOrWhiteSpace(value) ? null : value.Trim();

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
