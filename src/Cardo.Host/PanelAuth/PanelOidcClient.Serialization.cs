using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using Cardo.Shared.Abstractions;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;

namespace Cardo.Host.PanelAuth;

public sealed partial class PanelOidcClient
{
    private async Task<IReadOnlyList<SecurityKey>> GetSigningKeysAsync(CancellationToken cancellationToken)
    {
        if (cache.TryGetValue(JwksCacheKey, out IReadOnlyList<SecurityKey>? cached) && cached is not null)
        {
            return cached;
        }

        string json;
        try
        {
            json = await http.GetStringAsync(_internalUrl + "/connect/jwks", cancellationToken);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            throw new BusinessErrorException(
                StatusCodes.Status503ServiceUnavailable,
                "idp_unavailable",
                "身份服务暂不可用。");
        }
        catch (HttpRequestException)
        {
            throw new BusinessErrorException(
                StatusCodes.Status503ServiceUnavailable,
                "idp_unavailable",
                "身份服务暂不可用。");
        }

        var keys = new JsonWebKeySet(json).GetSigningKeys().ToList();
        cache.Set(JwksCacheKey, keys, JwksCacheLifetime);
        return keys;
    }

    private static string? GetClaim(JsonWebToken token, string type)
        => token.Claims.FirstOrDefault(x => string.Equals(x.Type, type, StringComparison.Ordinal))?.Value;

    private static string? GetString(JsonElement root, string property)
        => root.TryGetProperty(property, out var element) && element.ValueKind == JsonValueKind.String
            ? element.GetString()
            : null;

    private static string? ParseError(string body)
    {
        try
        {
            using var document = JsonDocument.Parse(body);
            var root = document.RootElement;
            var error = GetString(root, "error");
            var description = GetString(root, "error_description");

            if (error is null)
            {
                return null;
            }

            return string.IsNullOrWhiteSpace(description) ? error : $"{error}: {description}";
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private static DateTimeOffset? GetEpoch(JsonElement root, string property)
    {
        if (!root.TryGetProperty(property, out var element)
            || element.ValueKind != JsonValueKind.Number
            || !element.TryGetInt64(out var value)
            || value is < -62135596800 or > 253402300799)
        {
            return null;
        }

        return DateTimeOffset.FromUnixTimeSeconds(value);
    }

    private static int GetInt(JsonElement root, string property, int fallback)
        => root.TryGetProperty(property, out var element)
           && element.ValueKind == JsonValueKind.Number
           && element.TryGetInt32(out var value)
            ? value
            : fallback;

    private static bool GetBool(JsonElement root, string property, bool fallback)
        => root.TryGetProperty(property, out var element)
           && element.ValueKind is JsonValueKind.True or JsonValueKind.False
            ? element.GetBoolean()
            : fallback;

    private static IReadOnlyList<string> GetStringArray(JsonElement root, string property)
    {
        if (!root.TryGetProperty(property, out var element) || element.ValueKind != JsonValueKind.Array)
        {
            return [];
        }

        return element.EnumerateArray()
            .Where(x => x.ValueKind == JsonValueKind.String)
            .Select(x => x.GetString()!)
            .ToList();
    }

    private static IReadOnlyList<string> ParseAmr(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return [];
        }

        try
        {
            using var document = JsonDocument.Parse(value);
            if (document.RootElement.ValueKind != JsonValueKind.Array)
            {
                return [];
            }

            return document.RootElement.EnumerateArray()
                .Where(x => x.ValueKind == JsonValueKind.String)
                .Select(x => x.GetString()!)
                .ToList();
        }
        catch (JsonException)
        {
            return [];
        }
    }
}
