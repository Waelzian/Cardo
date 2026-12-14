using System.Text.Json;
using System.Text.Json.Nodes;
using Cardo.Data.Entities;
using Cardo.GatewayControl.Compilation;
using Cardo.GatewayControl.Infrastructure;
using Cardo.Platform;
using Cardo.Shared;
using Cardo.Shared.Abstractions;

namespace Cardo.GatewayControl.Services;

/// <summary>原生资源的草稿构造：密钥处理、hash、依赖与保存期 schema 校验。</summary>
public sealed class NativeResourceFactory(
    NativeResourceSecretService secrets,
    GatewaySchemaValidator validator,
    IClock clock)
{
    public async Task<(GatewayNativeResource Resource, SchemaValidationOutcome Validation)> CreateAsync(
        GatewayDeployment deployment,
        string kind,
        string resourceId,
        JsonNode? bodyNode,
        IReadOnlyList<string>? secretFields,
        bool enabled,
        string source,
        Actor actor,
        CancellationToken cancellationToken)
    {
        var body = NativeResourceRules.RequireBody(bodyNode);
        var now = clock.UtcNow;
        var resource = new GatewayNativeResource
        {
            Id = Guid.CreateVersion7(),
            DeploymentId = deployment.Id,
            Kind = kind,
            ResourceId = resourceId,
            Enabled = enabled,
            Source = source,
            CreatedAt = now,
            UpdatedAt = now,
            CreatedBy = actor.Id,
        };

        await secrets.PrepareAsync(resource, body, secretFields, cancellationToken);

        resource.Body = body.ToJsonString();
        resource.Hash = ResourceNormalizer.Hash(body);
        resource.Dependencies = JsonSerializer.Serialize(NativeResourceCompiler.DeriveDependencies(body));

        var probe = NativeResourceRules.BuildProbe(body, resourceId, deployment.Id);
        var validation = await validator.ValidateAsync(deployment, kind, probe, [], cancellationToken);

        return (resource, validation);
    }

    public Task PrepareSecretsAsync(
        GatewayNativeResource resource,
        JsonObject body,
        IReadOnlyList<string>? secretFields,
        CancellationToken cancellationToken)
        => secrets.PrepareAsync(resource, body, secretFields, cancellationToken);

    public Task<SchemaValidationOutcome> ValidateAsync(
        GatewayDeployment deployment,
        string kind,
        JsonObject body,
        CancellationToken cancellationToken)
        => validator.ValidateAsync(deployment, kind, body, [], cancellationToken);
}
