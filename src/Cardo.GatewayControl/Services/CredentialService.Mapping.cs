using System.Security.Cryptography;
using System.Text.Json.Nodes;
using Cardo.Data;
using Cardo.Data.Entities;
using Cardo.GatewayControl.Contracts;
using Cardo.GatewayControl.Infrastructure;
using Cardo.GatewayControl.Security;
using Cardo.Platform;
using Cardo.Shared;
using Cardo.Shared.Abstractions;

namespace Cardo.GatewayControl.Services;

public sealed partial class CredentialService
{
    private static string? ReadString(JsonNode? node)
        => node is JsonValue value && value.TryGetValue<string>(out var text)
            ? text
            : null;

    private static string GenerateKey()
    {
        var bytes = RandomNumberGenerator.GetBytes(32);
        return Convert.ToBase64String(bytes)
            .TrimEnd('=')
            .Replace('+', '-')
            .Replace('/', '_');
    }

    private static string ValidateImportedKey(string value)
    {
        var key = value.Trim();

        if (key.Length < 32 || key.Length > 256 || key.Any(char.IsWhiteSpace))
        {
            throw BusinessErrorException.Invalid(
                "invalid_key",
                "导入的 API Key 长度需在 32 到 256 个字符之间，且不含空白。");
        }

        return key;
    }

    private static ConsumerCredentialResponse ToResponse(
        CardoDbContext db,
        GatewayConsumerCredential credential)
        => new(
            credential.Id,
            credential.ConsumerId,
            credential.Type,
            credential.Name,
            credential.Identifier,
            credential.SecretPrefix,
            ParseConfig(credential.Config),
            credential.ExpiresAt,
            credential.RevokedAt,
            credential.CreatedAt,
            credential.UpdatedAt,
            RowVersion.Read(db, credential));

    private static JsonObject ParseConfig(string json)
    {
        try
        {
            return JsonNode.Parse(json) as JsonObject ?? [];
        }
        catch (System.Text.Json.JsonException)
        {
            return [];
        }
    }

    private Task WriteAuditAsync(
        string action,
        Guid targetId,
        Actor actor,
        object detail,
        CancellationToken cancellationToken)
        => audit.WriteAsync(
            action,
            actor.Id,
            actor.Name,
            "gateway_credential",
            targetId.ToString(),
            System.Text.Json.JsonSerializer.Serialize(detail),
            actor.IpAddress,
            cancellationToken);
}
