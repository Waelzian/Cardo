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

public sealed partial class ClientAdminService
{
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

        clientCache.InvalidateAll();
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
        EnsureNotSystem(client);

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
        clientCache.InvalidateAll();

        await RefreshCorsAsync(cancellationToken);
        await WriteAuditAsync("oidc.client.updated", actorId, actorName, client.Id, null, cancellationToken);

        var updated = await LoadAsync(client.Id, tracking: false, cancellationToken);
        return ToDetail(updated);
    }
}
