using Cardo.Data;
using Cardo.Data.Entities;
using Cardo.Identity.Security;
using Cardo.Identity.Services;
using Cardo.Identity.Stores;
using Cardo.Shared;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;

namespace Cardo.Identity.Endpoints;

public static class UserInfoEndpoint
{
    public static void MapUserInfoEndpoint(this IEndpointRouteBuilder app)
    {
        app.MapMethods("/connect/userinfo", ["GET", "POST"], HandleAsync)
            .RequireCors(CardoDefaults.OidcCorsPolicy)
            .AddEndpointFilter<OidcReadyFilter>()
            .RequireRateLimiting(OidcRateLimitPolicies.UserInfo);
    }

    private static async Task<IResult> HandleAsync(
        HttpContext httpContext,
        AccessTokenStore accessTokens,
        ClientStore clients,
        CardoDbContext db,
        GroupService groups,
        CancellationToken cancellationToken)
    {
        httpContext.Response.Headers.CacheControl = "no-store";

        if (httpContext.Request.Query.ContainsKey("access_token"))
        {
            return Error(httpContext, StatusCodes.Status400BadRequest, "invalid_request", "不接受查询参数中的令牌。");
        }

        var token = await ReadBearerAsync(httpContext.Request, cancellationToken);
        if (string.IsNullOrWhiteSpace(token))
        {
            return Error(httpContext, StatusCodes.Status401Unauthorized, "invalid_token", "缺少 Bearer 令牌。");
        }

        var record = await accessTokens.FindActiveAsync(SecureTokens.Hash(token), cancellationToken);
        if (record is null || record.UserId is null)
        {
            return Error(httpContext, StatusCodes.Status401Unauthorized, "invalid_token", "令牌无效或已过期。");
        }

        var client = await clients.FindByClientIdAsync(record.ClientId, cancellationToken);
        var scopes = TokenIssuer.SplitScopes(record.Scope);

        // 客户端缩权后，已签发令牌不能再读取被移除 scope 对应的身份信息。
        if (client is null
            || !client.Enabled
            || !OidcGrantPolicy.ClientAllowsScopes(client, scopes))
        {
            return Error(httpContext, StatusCodes.Status401Unauthorized, "invalid_token", "令牌所属客户端当前不允许该 scope。");
        }

        if (!scopes.Contains(CardoScopes.OpenId, StringComparer.Ordinal))
        {
            return Error(httpContext, StatusCodes.Status403Forbidden, "insufficient_scope", "令牌缺少 openid scope。");
        }

        var user = await db.Users
            .AsNoTracking()
            .FirstOrDefaultAsync(x => x.Id == record.UserId, cancellationToken);

        if (user is null || user.Status != UserStatuses.Active)
        {
            return Error(httpContext, StatusCodes.Status401Unauthorized, "invalid_token", "用户当前不可用。");
        }

        var claims = new Dictionary<string, object?>
        {
            ["sub"] = user.Id.ToString(),
        };

        if (scopes.Contains(CardoScopes.Profile, StringComparer.Ordinal))
        {
            claims["name"] = user.DisplayName;
            claims["preferred_username"] = user.UserName;
            claims["updated_at"] = user.UpdatedAt.ToUnixTimeSeconds();
        }

        if (scopes.Contains(CardoScopes.Email, StringComparer.Ordinal)
            && !string.IsNullOrWhiteSpace(user.Email))
        {
            claims["email"] = user.Email;
            claims["email_verified"] = user.EmailVerifiedAt is not null;
        }

        if (scopes.Contains(CardoScopes.Groups, StringComparer.Ordinal))
        {
            var names = await groups.GroupNamesForUsersAsync([user.Id], cancellationToken);
            claims["groups"] = names.TryGetValue(user.Id, out var values) ? values : [];
        }

        return Results.Json(claims);
    }

    private static async Task<string?> ReadBearerAsync(
        HttpRequest request,
        CancellationToken cancellationToken)
    {
        var header = request.Headers.Authorization.ToString();
        if (!string.IsNullOrWhiteSpace(header)
            && header.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase))
        {
            var value = header[7..].Trim();
            return value.Length == 0 ? null : value;
        }

        if (HttpMethods.IsPost(request.Method) && request.HasFormContentType)
        {
            var form = await request.ReadFormAsync(cancellationToken);
            var value = form["access_token"].ToString();
            return string.IsNullOrWhiteSpace(value) ? null : value;
        }

        return null;
    }

    private static IResult Error(HttpContext httpContext, int statusCode, string error, string description)
    {
        httpContext.Response.Headers.WWWAuthenticate = $"Bearer error=\"{error}\"";
        return Results.Json(
            new Dictionary<string, string?>
            {
                ["error"] = error,
                ["error_description"] = description,
            },
            statusCode: statusCode);
    }
}
