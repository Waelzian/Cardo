using System.Text.Json.Nodes;
using Cardo.Data.Entities;

namespace Cardo.GatewayControl.Services;

/// <summary>恢复应用、调用方组、调用方与凭据。</summary>
public sealed partial class DeploymentRestoreService
{
    private void WriteConsumers(RestoreWriteContext context)
    {
        foreach (var row in context.Applications)
        {
            var oldId = ParseGuid(Text(row, "id"));
            var id = Guid.CreateVersion7();
            context.ApplicationMap[oldId] = id;

            db.GatewayApplications.Add(new GatewayApplication
            {
                Id = id,
                DeploymentId = context.DeploymentId,
                Name = Text(row, "name") ?? "application",
                Description = Text(row, "description"),
                ResourceIdentifier = Text(row, "resourceIdentifier"),
                Enabled = Bool(row, "enabled", fallback: true),
                CreatedAt = context.Now,
                UpdatedAt = context.Now,
                CreatedBy = context.ActorId,
            });
        }

        foreach (var row in context.Groups)
        {
            var oldId = ParseGuid(Text(row, "id"));
            var id = Guid.CreateVersion7();
            context.GroupMap[oldId] = id;

            db.GatewayConsumerGroups.Add(new GatewayConsumerGroup
            {
                Id = id,
                DeploymentId = context.DeploymentId,
                Name = Text(row, "name") ?? "group",
                Description = Text(row, "description"),
                Plugins = Raw(row["plugins"]) ?? "{}",
                Enabled = Bool(row, "enabled", fallback: true),
                CreatedAt = context.Now,
                UpdatedAt = context.Now,
                CreatedBy = context.ActorId,
            });
        }

        foreach (var row in context.Consumers)
        {
            var oldId = ParseGuid(Text(row, "id"));
            var id = Guid.CreateVersion7();
            context.ConsumerMap[oldId] = id;
            var groupId = Text(row, "consumerGroupId") is { } groupRef ? ParseGuid(groupRef) : (Guid?)null;

            db.GatewayConsumers.Add(new GatewayConsumer
            {
                Id = id,
                DeploymentId = context.DeploymentId,
                Username = Text(row, "username") ?? "consumer",
                DisplayName = Text(row, "displayName") ?? Text(row, "username") ?? "consumer",
                Enabled = Bool(row, "enabled", fallback: true),
                ConsumerGroupId = groupId is { } g && context.GroupMap.TryGetValue(g, out var mapped) ? mapped : null,
                CreatedAt = context.Now,
                UpdatedAt = context.Now,
                CreatedBy = context.ActorId,
            });
        }

        foreach (var row in context.Credentials)
        {
            var consumerRef = Text(row, "consumerId");

            if (consumerRef is null
                || !context.ConsumerMap.TryGetValue(ParseGuid(consumerRef), out var consumerId))
            {
                continue;
            }

            var type = Text(row, "type") ?? "key-auth";
            var hash = Text(row, "identityHash") ?? Text(row, "keyHash");

            if (string.IsNullOrWhiteSpace(hash))
            {
                hash = $"legacy:{Guid.NewGuid():N}";
            }

            if (context.Ids.ExistingKeyHashes.Contains(hash))
            {
                continue;
            }

            context.Ids.ExistingKeyHashes.Add(hash);

            var secrets = new List<GatewayConsumerCredentialSecret>();

            if (row["secrets"] is JsonArray secretRows)
            {
                foreach (var secretRow in secretRows.OfType<JsonObject>())
                {
                    if (Text(secretRow, "fieldPath") is not { } fieldPath
                        || Text(secretRow, "ciphertext") is not { } ciphertext)
                    {
                        continue;
                    }

                    secrets.Add(new GatewayConsumerCredentialSecret
                    {
                        CredentialId = Guid.Empty,
                        FieldPath = fieldPath,
                        Ciphertext = ciphertext,
                        UpdatedAt = context.Now,
                    });
                }
            }
            else if (Text(row, "keyCiphertext") is { } legacyKey)
            {
                secrets.Add(new GatewayConsumerCredentialSecret
                {
                    CredentialId = Guid.Empty,
                    FieldPath = "plugins.key-auth.key",
                    Ciphertext = legacyKey,
                    UpdatedAt = context.Now,
                });
            }

            var credentialId = Guid.CreateVersion7();

            foreach (var secret in secrets)
            {
                secret.CredentialId = credentialId;
            }

            db.GatewayConsumerCredentials.Add(new GatewayConsumerCredential
            {
                Id = credentialId,
                ConsumerId = consumerId,
                Type = type,
                Name = Text(row, "name"),
                Identifier = Text(row, "identifier"),
                SecretPrefix = Text(row, "secretPrefix") ?? Text(row, "keyPrefix") ?? string.Empty,
                IdentityHash = hash,
                Config = Raw(row["config"]) ?? "{}",
                ExpiresAt = DateTime(row, "expiresAt"),
                CreatedAt = context.Now,
                UpdatedAt = context.Now,
                CreatedBy = context.ActorId,
                Secrets = secrets,
            });
        }
    }
}
