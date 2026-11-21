using Cardo.Data;
using Cardo.Data.Entities;
using Cardo.Identity.Contracts;
using Cardo.Identity.Security;
using Cardo.Identity.Stores;
using Cardo.Shared;
using Cardo.Shared.Abstractions;
using Microsoft.EntityFrameworkCore;

namespace Cardo.Identity.Services;

public enum DeviceActivationStatus
{
    Ok,
    InvalidUserCode,
    AlreadyDecided,
    ClientUnavailable,
}

public sealed record DeviceDetailsResult(
    DeviceActivationStatus Status,
    DeviceActivationDetailsResponse? Details);

public sealed record DeviceDecisionResult(DeviceActivationStatus Status, string? State);

/// <summary>设备激活页的后端流程：用户确认设备码，写入同意并推进设备码状态。</summary>
public sealed class DeviceActivationService(
    DeviceCodeStore deviceCodes,
    ClientStore clients,
    ConsentService consents,
    IClock clock,
    CardoDbContext db)
{
    public async Task<DeviceDetailsResult> GetAsync(
        string? userCode,
        Guid userId,
        CancellationToken cancellationToken)
    {
        var (record, client, status) = await LoadPendingAsync(userCode, cancellationToken);
        if (record is null || client is null)
        {
            return new DeviceDetailsResult(status, null);
        }

        return new DeviceDetailsResult(
            DeviceActivationStatus.Ok,
            await BuildDetailsAsync(record, client, userId, cancellationToken));
    }

    public async Task<DeviceDecisionResult> DecideAsync(
        DeviceActivationDecisionRequest request,
        Guid userId,
        Guid sid,
        DateTimeOffset authTime,
        IReadOnlyList<string> amr,
        CancellationToken cancellationToken)
    {
        var (record, client, status) = await LoadPendingAsync(request.UserCode, cancellationToken);
        if (record is null || client is null)
        {
            return new DeviceDecisionResult(status, null);
        }

        if (!request.Approve)
        {
            var denied = await deviceCodes.DenyAsync(record.Id, cancellationToken);
            return denied
                ? new DeviceDecisionResult(DeviceActivationStatus.Ok, "denied")
                : new DeviceDecisionResult(DeviceActivationStatus.AlreadyDecided, null);
        }

        var requested = TokenIssuer.SplitScopes(record.Scope);
        var offlineRequested = requested.Contains(CardoScopes.OfflineAccess);
        var offlineGranted = offlineRequested && request.AllowOfflineAccess;

        var grantedScopes = requested
            .Where(scope => scope != CardoScopes.OfflineAccess || offlineGranted)
            .ToList();

        await consents.GrantAsync(
            userId,
            client.Id,
            grantedScopes,
            client.ConsentMode == OidcConsentModes.Preauthorized
                ? OidcConsentSources.Preauthorized
                : OidcConsentSources.User,
            record.ResourceIdentifier,
            cancellationToken);

        if (offlineRequested && !offlineGranted)
        {
            await consents.RevokeOfflineAccessAsync(
                userId,
                client.Id,
                client.ClientId,
                record.ResourceIdentifier,
                cancellationToken);
        }

        var approved = await deviceCodes.ApproveAsync(
            record.Id,
            userId,
            sid,
            authTime,
            amr,
            TokenIssuer.JoinScopes(grantedScopes),
            offlineGranted,
            cancellationToken);

        return approved
            ? new DeviceDecisionResult(DeviceActivationStatus.Ok, "approved")
            : new DeviceDecisionResult(DeviceActivationStatus.AlreadyDecided, null);
    }

    private async Task<(DeviceCodeRecord? Record, OidcClient? Client, DeviceActivationStatus Status)> LoadPendingAsync(
        string? userCode,
        CancellationToken cancellationToken)
    {
        var normalized = OidcTokenGenerator.NormalizeUserCode(userCode ?? string.Empty);
        if (normalized.Length != 8)
        {
            return (null, null, DeviceActivationStatus.InvalidUserCode);
        }

        var record = await deviceCodes.FindByUserCodeAsync(normalized, cancellationToken);
        if (record is null || record.ExpiresAt <= clock.UtcNow)
        {
            return (null, null, DeviceActivationStatus.InvalidUserCode);
        }

        if (record.Status != DeviceCodeStatuses.Pending)
        {
            return (null, null, DeviceActivationStatus.AlreadyDecided);
        }

        var client = await clients.FindByClientIdAsync(record.ClientId, cancellationToken);
        if (client is null || !client.Enabled)
        {
            return (null, null, DeviceActivationStatus.ClientUnavailable);
        }

        return (record, client, DeviceActivationStatus.Ok);
    }

    private async Task<DeviceActivationDetailsResponse> BuildDetailsAsync(
        DeviceCodeRecord record,
        OidcClient client,
        Guid userId,
        CancellationToken cancellationToken)
    {
        var requested = TokenIssuer.SplitScopes(record.Scope);
        var granted = await consents.GetGrantedScopesAsync(userId, client.Id, cancellationToken);
        var offlineGranted = requested.Contains(CardoScopes.OfflineAccess)
                             && await consents.HasOfflineAccessAsync(
                                 userId,
                                 client.Id,
                                 record.ResourceIdentifier,
                                 cancellationToken);
        var rows = await db.OidcScopes
            .AsNoTracking()
            .Where(x => requested.Contains(x.Name))
            .ToListAsync(cancellationToken);

        var rowMap = rows.ToDictionary(x => x.Name, StringComparer.Ordinal);
        var scopes = requested
            .Select(name =>
            {
                rowMap.TryGetValue(name, out var row);
                var isOffline = name == CardoScopes.OfflineAccess;
                var alreadyGranted = isOffline
                    ? offlineGranted
                    : client.ConsentMode == OidcConsentModes.Preauthorized || granted.Contains(name);

                return new ConsentScopeResponse(
                    name,
                    row?.DisplayName ?? name,
                    row?.Description,
                    isOffline,
                    alreadyGranted);
            })
            .ToList();

        string? resourceDisplayName = null;
        if (!string.IsNullOrWhiteSpace(record.ResourceIdentifier))
        {
            resourceDisplayName = await db.OidcResources
                .AsNoTracking()
                .Where(x => x.Identifier == record.ResourceIdentifier)
                .Select(x => x.DisplayName)
                .FirstOrDefaultAsync(cancellationToken);
        }

        return new DeviceActivationDetailsResponse(
            $"{record.UserCode[..4]}-{record.UserCode[4..]}",
            client.ClientId,
            client.DisplayName,
            client.Description,
            record.ResourceIdentifier,
            resourceDisplayName,
            client.ConsentMode == OidcConsentModes.Preauthorized,
            requested.Contains(CardoScopes.OfflineAccess),
            offlineGranted,
            scopes);
    }
}
