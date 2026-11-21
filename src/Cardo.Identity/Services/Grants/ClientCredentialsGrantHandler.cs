using Cardo.Data;
using Cardo.Data.Entities;
using Cardo.Identity.Models;
using Cardo.Shared;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;

namespace Cardo.Identity.Services.Grants;

/// <summary>client_credentials。只允许服务型客户端，必须指定一个资源和业务 scope。</summary>
public sealed class ClientCredentialsGrantHandler(
    CardoDbContext db,
    TokenIssuer issuer,
    InternalTokenService internalTokens)
{
    public async Task<TokenResponse> HandleAsync(
        OidcClient client,
        IFormCollection form,
        CancellationToken cancellationToken)
    {
        if (!OidcClientTypes.AllowsClientCredentials(client.Type))
        {
            throw new OidcTokenException("unauthorized_client", "该客户端不能使用客户端凭据。");
        }

        if (form["resource"].Count > 1)
        {
            throw new OidcTokenException("invalid_target", "只支持一个 resource。");
        }

        if (form["scope"].Count > 1)
        {
            throw new OidcTokenException("invalid_request", "scope 参数重复。");
        }

        var resourceIdentifier = form["resource"].ToString();
        if (string.IsNullOrWhiteSpace(resourceIdentifier)
            || !CardoResourceIdentifiers.IsValid(resourceIdentifier))
        {
            throw new OidcTokenException("invalid_target", "resource 缺失或格式不正确。");
        }

        var resource = await db.OidcResources
            .AsNoTracking()
            .FirstOrDefaultAsync(x => x.Identifier == resourceIdentifier, cancellationToken);

        if (resource is null || !resource.Enabled
            || client.AllowedResources.All(x => x.ResourceId != resource.Id))
        {
            throw new OidcTokenException("invalid_target", "resource 不存在或未授权给该客户端。");
        }

        var scopeRaw = form["scope"].ToString();
        if (string.IsNullOrWhiteSpace(scopeRaw))
        {
            throw new OidcTokenException("invalid_scope", "scope 不能为空。");
        }

        var scopeNames = TokenIssuer.SplitScopes(scopeRaw).Distinct(StringComparer.Ordinal).ToList();
        if (scopeNames.Count == 0
            || scopeNames.Any(CardoScopes.IsPlatformScope))
        {
            throw new OidcTokenException("invalid_scope", "客户端凭据不支持平台 scope。");
        }

        var rows = await db.OidcScopes
            .AsNoTracking()
            .Where(x => scopeNames.Contains(x.Name))
            .ToListAsync(cancellationToken);

        if (rows.Count != scopeNames.Count
            || rows.Any(x => x.ResourceId != resource.Id))
        {
            throw new OidcTokenException("invalid_scope", "scope 与 resource 不匹配。");
        }

        var allowed = client.AllowedScopes
            .Where(x => x.Scope is not null)
            .Select(x => x.Scope!.Name)
            .ToHashSet(StringComparer.Ordinal);

        if (scopeNames.Any(scope => !allowed.Contains(scope)))
        {
            throw new OidcTokenException("invalid_scope", "请求超出客户端允许的 scope 上限。");
        }

        var issued = await issuer.IssueClientCredentialsAsync(
            client,
            resource.Identifier,
            scopeNames,
            cancellationToken);

        // 无事务路径，签发即提交；预烘焙失败不影响令牌响应。
        await internalTokens.PrebakeAsync(issued.AccessRecord, cancellationToken);
        return issued.Response;
    }
}
