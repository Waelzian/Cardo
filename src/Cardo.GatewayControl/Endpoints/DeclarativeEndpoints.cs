using System.Text;
using System.Text.Json;
using Cardo.GatewayControl.Declarative;
using Cardo.GatewayControl.Infrastructure;
using Cardo.Platform;
using Cardo.Platform.Security;
using Cardo.Shared;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace Cardo.GatewayControl.Endpoints;

/// <summary>APISIX 原生声明式导出与导入；导入只采纳原生 kind。</summary>
public static class DeclarativeEndpoints
{
    public static void MapDeclarativeEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapGet("/api/gateway/deployments/{deploymentId:guid}/export", ExportAsync)
            .RequireAuthorization(PermissionPolicies.For(CardoPermissions.GatewayRead));

        app.MapPost("/api/gateway/deployments/{deploymentId:guid}/import", ImportAsync)
            .RequireAuthorization(PermissionPolicies.For(CardoPermissions.GatewayWrite))
            .RequireSensitiveOperation(SensitiveOperationLevels.Mfa);
    }

    private static async Task<IResult> ExportAsync(
        Guid deploymentId,
        string? format,
        string? source,
        bool? allowUnconverged,
        HttpContext context,
        DeclarativeExportService exports,
        AuditEventWriter audit,
        Cardo.Shared.Abstractions.IClock clock,
        CancellationToken cancellationToken)
    {
        var document = await exports.ExportAsync(
            deploymentId,
            source == "applied" ? "applied" : "target",
            allowUnconverged ?? false,
            cancellationToken);

        var yaml = string.Equals(format, "yaml", StringComparison.OrdinalIgnoreCase);
        var text = yaml ? DeclarativeCodec.ToYaml(document) : DeclarativeCodec.ToJson(document);
        var contentType = yaml ? "application/yaml; charset=utf-8" : "application/json; charset=utf-8";
        var fileName = $"cardo-declarative-{deploymentId:N}-{clock.UtcNow:yyyyMMdd}"
                       + (yaml ? ".yaml" : ".json");
        var actor = ActorContext.From(context);

        await audit.WriteAsync(
            "gateway.declarative.exported",
            actor.Id,
            actor.Name,
            "gateway_deployment",
            deploymentId.ToString(),
            JsonSerializer.Serialize(new
            {
                format = yaml ? "yaml" : "json",
                source = source ?? "target",
                checksum = (document["_cardo"] as System.Text.Json.Nodes.JsonObject)?["checksum"]?.GetValue<string>(),
                bytes = Encoding.UTF8.GetByteCount(text),
            }),
            actor.IpAddress,
            cancellationToken);

        return Results.File(Encoding.UTF8.GetBytes(text), contentType, fileName);
    }

    private static async Task<IResult> ImportAsync(
        Guid deploymentId,
        Contracts.DeclarativeImportRequest request,
        HttpContext context,
        DeclarativeImportService imports,
        CancellationToken cancellationToken)
        => Results.Ok(await imports.ImportAsync(
            deploymentId,
            request,
            ActorContext.From(context),
            cancellationToken));
}
