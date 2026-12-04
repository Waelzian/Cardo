using Cardo.Data;
using Cardo.Identity.Settings;
using Cardo.Data.Entities;
using Cardo.Identity.Models;
using Cardo.Identity.Security;
using Cardo.Identity.Stores;
using Cardo.Platform;
using Cardo.Shared;
using Cardo.Shared.Abstractions;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;

namespace Cardo.Identity.Services;

/// <summary>设备授权请求。生成设备码与用户码，激活页由用户确认。</summary>
public sealed class DeviceAuthorizationService(
    IdpDbContext db,
    DeviceCodeStore deviceCodes,
    OidcIssuerAccessor issuerAccessor,
    IdpSettingsStore settingsStore,
    IClock clock)
{
    public async Task<DeviceAuthorizationResponse> AuthorizeAsync(
        OidcClient client,
        IFormCollection form,
        CancellationToken cancellationToken)
    {
        if (client.Type != OidcClientTypes.Device)
        {
            throw new OidcTokenException("unauthorized_client", "该客户端不能使用设备授权流程。");
        }

        var (scopeNames, resource) = await ValidateScopeAsync(client, form, cancellationToken);

        if (!string.IsNullOrEmpty(form["client_secret"]))
        {
            throw new OidcTokenException("invalid_client", "公开设备客户端不能发送客户端密钥。");
        }

        var settings = (await settingsStore.GetAsync(cancellationToken)).Oidc;
        var lifetime = Math.Clamp(
            settings.DeviceCodeLifetimeSeconds,
            60,
            OidcSettings.MaxDeviceCodeLifetimeSeconds);
        var interval = Math.Clamp(settings.DevicePollIntervalSeconds, 1, 60);
        var now = clock.UtcNow;

        for (var attempt = 0; attempt < 5; attempt++)
        {
            var deviceCode = OidcTokenGenerator.NewDeviceCode();
            var userCode = OidcTokenGenerator.NewUserCode();

            var record = new DeviceCodeRecord(
                Guid.CreateVersion7(),
                SecureTokens.Hash(deviceCode),
                userCode.Normalized,
                client.ClientId,
                UserId: null,
                Sid: null,
                TokenIssuer.JoinScopes(scopeNames),
                GrantedScope: null,
                resource?.Identifier,
                DeviceCodeStatuses.Pending,
                interval,
                LastPolledAt: null,
                OfflineAccessGranted: false,
                AuthTime: null,
                Amr: [],
                now,
                now.AddSeconds(lifetime),
                ApprovedAt: null);

            if (await deviceCodes.CreateAsync(record, cancellationToken))
            {
                var issuer = await issuerAccessor.GetIssuerAsync(cancellationToken);
                var verificationUri = issuer + "/device";
                return new DeviceAuthorizationResponse(
                    deviceCode,
                    userCode.Display,
                    verificationUri,
                    $"{verificationUri}?user_code={Uri.EscapeDataString(userCode.Display)}",
                    lifetime,
                    interval);
            }
        }

        throw new OidcTokenException("server_error", "无法生成设备码，请稍后重试。");
    }

    private async Task<(IReadOnlyList<string> Scopes, OidcResource? Resource)> ValidateScopeAsync(
        OidcClient client,
        IFormCollection form,
        CancellationToken cancellationToken)
    {
        if (form["scope"].Count > 1)
        {
            throw new OidcTokenException("invalid_request", "scope 参数重复。");
        }

        var scopeRaw = form["scope"].ToString();
        if (string.IsNullOrWhiteSpace(scopeRaw))
        {
            throw new OidcTokenException("invalid_scope", "scope 不能为空。");
        }

        var scopeNames = TokenIssuer.SplitScopes(scopeRaw)
            .Distinct(StringComparer.Ordinal)
            .ToList();

        if (scopeNames.Any(name => !IsValidScopeName(name)))
        {
            throw new OidcTokenException("invalid_scope", "scope 格式不正确。");
        }

        var rows = await db.OidcScopes
            .AsNoTracking()
            .Where(x => scopeNames.Contains(x.Name))
            .ToListAsync(cancellationToken);

        if (rows.Count != scopeNames.Count)
        {
            throw new OidcTokenException("invalid_scope", "请求包含不存在的 scope。");
        }

        var allowed = client.AllowedScopes
            .Where(x => x.Scope is not null)
            .Select(x => x.Scope!.Name)
            .ToHashSet(StringComparer.Ordinal);

        if (scopeNames.Any(scope => !allowed.Contains(scope)))
        {
            throw new OidcTokenException("invalid_scope", "请求超出客户端允许的 scope 上限。");
        }

        if (scopeNames.Contains(CardoScopes.OfflineAccess, StringComparer.Ordinal))
        {
            if (!client.AllowOfflineAccess || scopeNames.Count == 1)
            {
                throw new OidcTokenException("invalid_scope", "offline_access 不能单独使用或未被允许。");
            }
        }

        var scopeMap = rows.ToDictionary(x => x.Name, StringComparer.Ordinal);
        var resourceIdentifier = form["resource"].ToString();

        if (form["resource"].Count > 1)
        {
            throw new OidcTokenException("invalid_target", "只支持一个 resource。");
        }

        OidcResource? resource = null;

        if (!string.IsNullOrWhiteSpace(resourceIdentifier))
        {
            if (!CardoResourceIdentifiers.IsValid(resourceIdentifier))
            {
                throw new OidcTokenException("invalid_target", "resource 格式不正确。");
            }

            resource = await db.OidcResources
                .AsNoTracking()
                .FirstOrDefaultAsync(x => x.Identifier == resourceIdentifier, cancellationToken);

            if (resource is null || !resource.Enabled
                || client.AllowedResources.All(x => x.ResourceId != resource.Id))
            {
                throw new OidcTokenException("invalid_target", "resource 不存在或未授权给该客户端。");
            }

            var resourceScopes = scopeNames
                .Where(name => !CardoScopes.IsPlatformScope(name))
                .ToList();

            if (resourceScopes.Count == 0
                || resourceScopes.Any(name => scopeMap[name].ResourceId != resource.Id))
            {
                throw new OidcTokenException("invalid_scope", "scope 与 resource 不匹配。");
            }
        }
        else if (scopeNames.Any(name => scopeMap[name].ResourceId is not null))
        {
            throw new OidcTokenException("invalid_scope", "业务 scope 必须同时指定 resource。");
        }

        return (scopeNames, resource);
    }

    private static bool IsValidScopeName(string name)
        => name.Length is > 0 and <= 128
           && char.IsAsciiLetterOrDigit(name[0])
           && name.All(ch => char.IsAsciiLetterOrDigit(ch) || ch is '.' or '_' or ':' or '-');
}
