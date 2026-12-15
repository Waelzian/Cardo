using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Cardo.Data.Entities;
using Cardo.Shared.Abstractions;
using Cardo.Shared.Security;
using Microsoft.Extensions.Options;

namespace Cardo.Host.PanelAuth;

public sealed partial class PanelSessionService
{
    private async Task<PanelSessionContext> BuildContextAsync(
        PanelSession session,
        CancellationToken cancellationToken)
    {
        var accessToken = protector.Unprotect(session.AccessTokenProtected);
        var introspection = string.IsNullOrWhiteSpace(accessToken)
            ? null
            : await IntrospectAsync(accessToken, cancellationToken);

        return new PanelSessionContext(
            session.Sid,
            session.UserId,
            session.UserName,
            session.DisplayName,
            session.Email,
            introspection?.Permissions ?? [],
            introspection?.Roles ?? [],
            introspection?.AuthTime ?? session.AuthTime,
            introspection?.ElevatedAt ?? session.ElevatedAt,
            introspection?.ElevatedMethod,
            introspection?.StepUpWindowSeconds ?? 900,
            introspection?.MfaAvailable ?? false,
            introspection?.MfaStrengthMethods ?? [],
            introspection?.Amr.Count > 0 ? introspection.Amr : ParseAmr(session.Amr),
            session.BreakGlass,
            session.AccessTokenExpiresAt);
    }

    private PanelSessionContext BuildBreakGlassContext(PanelSession session)
        => new(
            session.Sid,
            session.UserId,
            session.UserName,
            session.DisplayName,
            session.Email,
            [Cardo.Shared.CardoPermissions.PlatformAdmin],
            [Cardo.Shared.CardoRoles.PlatformAdmin],
            session.AuthTime,
            session.AuthTime,
            "recovery",
            (int)Math.Round((session.AbsoluteExpiresAt - session.CreatedAt).TotalSeconds),
            true,
            ["recovery"],
            [],
            true,
            session.AccessTokenExpiresAt);

    private static string NewSid()
        => Convert.ToBase64String(RandomNumberGenerator.GetBytes(32))
            .TrimEnd('=')
            .Replace('+', '-')
            .Replace('/', '_');

    private static IReadOnlyList<string> ParseAmr(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return [];
        }

        try
        {
            return JsonSerializer.Deserialize<List<string>>(value) ?? [];
        }
        catch (JsonException)
        {
            return [];
        }
    }
}
