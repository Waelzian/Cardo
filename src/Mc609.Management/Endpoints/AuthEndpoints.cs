using Microsoft.AspNetCore.Builder;
using System.Security.Claims;
using Mc609.Data.Entities;
using Mc609.IdP.Security;
using Mc609.IdP.Services;
using Mc609.Management.Contracts;
using Mc609.Platform;
using Mc609.Shared;
using Mc609.Shared.Abstractions;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace Mc609.Management.Endpoints;

public static class AuthEndpoints
{
    private static readonly string DummyHash =
        new Argon2PasswordHasher().Hash("mc609-timing-equalizer");

    public static void MapAuthEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/auth");

        group.MapPost("/login", LoginAsync);
        group.MapPost("/logout", LogoutAsync).RequireAuthorization();
        group.MapGet("/me", MeAsync).RequireAuthorization();
    }

    private static async Task<IResult> LoginAsync(
        LoginRequest request,
        UserService users,
        Argon2PasswordHasher hasher,
        AuditLogWriter audit,
        IClock clock,
        HttpContext httpContext,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(request.UserName) || string.IsNullOrEmpty(request.Password))
        {
            return Results.Json(
                new ApiError("invalid_request", "请输入登录名和密码。"),
                statusCode: StatusCodes.Status400BadRequest);
        }

        var user = await users.FindByUserNameAsync(request.UserName, cancellationToken);

        if (user is null)
        {
            // 与存在用户的耗时保持一致，避免通过响应时间枚举账号。
            hasher.Verify(request.Password, DummyHash);
            await audit.WriteAsync(
                "auth.login.failed",
                null,
                request.UserName.Trim(),
                "user",
                null,
                """{"reason":"unknown_user"}""",
                httpContext.Connection.RemoteIpAddress?.ToString(),
                cancellationToken);

            return Unauthorized();
        }

        var verification = await users.VerifyPasswordAsync(user, request.Password, cancellationToken);

        if (verification == PasswordVerificationResult.Failed)
        {
            await audit.WriteAsync(
                "auth.login.failed",
                user.Id,
                user.UserName,
                "user",
                user.Id.ToString(),
                """{"reason":"bad_password"}""",
                httpContext.Connection.RemoteIpAddress?.ToString(),
                cancellationToken);

            return Unauthorized();
        }

        if (!user.IsEnabled)
        {
            await audit.WriteAsync(
                "auth.login.blocked",
                user.Id,
                user.UserName,
                "user",
                user.Id.ToString(),
                """{"reason":"disabled"}""",
                httpContext.Connection.RemoteIpAddress?.ToString(),
                cancellationToken);

            return Results.Json(
                new ApiError("account_disabled", "账号已停用，请联系管理员。"),
                statusCode: StatusCodes.Status403Forbidden);
        }

        await users.RecordLoginAsync(user, cancellationToken);

        var claims = new List<Claim>
        {
            new(ClaimTypes.NameIdentifier, user.Id.ToString()),
            new(ClaimTypes.Name, user.UserName),
            new("display_name", user.DisplayName),
            new(Mc609Defaults.PlatformAdminClaim, user.IsPlatformAdmin ? "true" : "false"),
        };

        if (!string.IsNullOrWhiteSpace(user.Email))
        {
            claims.Add(new Claim(ClaimTypes.Email, user.Email));
        }

        var identity = new ClaimsIdentity(claims, Mc609Defaults.CookieScheme);

        await httpContext.SignInAsync(
            Mc609Defaults.CookieScheme,
            new ClaimsPrincipal(identity),
            new AuthenticationProperties
            {
                IsPersistent = true,
                ExpiresUtc = clock.UtcNow.AddHours(8),
            });

        await audit.WriteAsync(
            "auth.login.succeeded",
            user.Id,
            user.UserName,
            "user",
            user.Id.ToString(),
            null,
            httpContext.Connection.RemoteIpAddress?.ToString(),
            cancellationToken);

        return Results.Ok(ToMe(user));
    }

    private static async Task<IResult> LogoutAsync(HttpContext httpContext)
    {
        await httpContext.SignOutAsync(Mc609Defaults.CookieScheme);
        return Results.NoContent();
    }

    private static async Task<IResult> MeAsync(
        ClaimsPrincipal principal,
        UserService users,
        CancellationToken cancellationToken)
    {
        if (!Guid.TryParse(principal.FindFirstValue(ClaimTypes.NameIdentifier), out var userId))
        {
            return Unauthorized();
        }

        var user = await users.FindByIdAsync(userId, cancellationToken);
        return user is null ? Unauthorized() : Results.Ok(ToMe(user));
    }

    private static MeResponse ToMe(User user)
        => new(user.Id, user.UserName, user.DisplayName, user.Email, user.IsPlatformAdmin);

    private static IResult Unauthorized()
        => Results.Json(
            new ApiError("invalid_credentials", "登录名或密码不正确。"),
            statusCode: StatusCodes.Status401Unauthorized);
}
