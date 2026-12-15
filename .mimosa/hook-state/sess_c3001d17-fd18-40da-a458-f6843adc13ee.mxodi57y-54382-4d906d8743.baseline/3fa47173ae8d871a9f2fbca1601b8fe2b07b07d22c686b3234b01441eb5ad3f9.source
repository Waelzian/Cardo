using System.Text.Json;
using System.Text.Json.Nodes;
using Cardo.Data;
using Cardo.Data.Entities;
using Cardo.GatewayControl.Contracts;
using Cardo.GatewayControl.Infrastructure;

namespace Cardo.GatewayControl.Services;

/// <summary>原生资源实体到 API 响应；body 与密钥字段保持脱敏形态。</summary>
public static class NativeResourceMapper
{
    public static NativeResourceResponse ToResponse(CardoDbContext db, GatewayNativeResource resource)
    {
        JsonNode body;

        try
        {
            body = JsonNode.Parse(resource.Body) ?? new JsonObject();
        }
        catch (JsonException)
        {
            body = new JsonObject();
        }

        var dependencies = new List<NativeResourceDependencyResponse>();

        try
        {
            if (JsonNode.Parse(resource.Dependencies) is JsonArray array)
            {
                dependencies.AddRange(array
                    .OfType<JsonObject>()
                    .Select(x => new NativeResourceDependencyResponse(
                        x["kind"]?.GetValue<string>() ?? string.Empty,
                        x["id"]?.GetValue<string>() ?? string.Empty)));
            }
        }
        catch (JsonException)
        {
            // 依赖字段损坏不影响资源本身展示。
        }

        return new NativeResourceResponse(
            resource.Kind,
            resource.ResourceId,
            resource.Enabled,
            resource.Source,
            body,
            NativeResourceSecretService.SecretPathsOf(resource),
            dependencies,
            resource.CreatedAt,
            resource.UpdatedAt,
            resource.CreatedBy,
            RowVersion.Read(db, resource));
    }
}
