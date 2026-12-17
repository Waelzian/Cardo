using System.Text.Json.Nodes;
using Cardo.Data.Entities;
using Cardo.GatewayControl.Apisix;
using Cardo.GatewayControl.Compilation;
using Cardo.GatewayControl.Security;
using Cardo.GatewayControl.Stores;

namespace Cardo.GatewayControl.Services;

public sealed record SchemaValidationOutcome(bool Validated, IReadOnlyList<string> Warnings);

/// <summary>
/// 保存期远程 schema 校验：用部署自己的 Admin 凭据调用 APISIX schema/validate。
/// 数据面不可达时只给警告，不阻断保存；发布预检会再校验一次。
/// </summary>
public sealed class GatewaySchemaValidator(
    DeploymentCredentialStore credentials,
    IGatewayAdminEndpointSelector adminEndpoints,
    IGatewayDataPlane apisix,
    SecretScrubber scrubber)
{
    public async Task<SchemaValidationOutcome> ValidateAsync(
        GatewayDeployment deployment,
        string kind,
        JsonObject body,
        IReadOnlyList<CompiledSecret> secrets,
        CancellationToken cancellationToken)
    {
        var keys = await credentials.FindAsync(deployment.Id, cancellationToken);

        if (keys is null)
        {
            return new SchemaValidationOutcome(
                false,
                ["缺少部署 Admin 凭据，已跳过远程 schema 校验。"]);
        }

        var connection = new ApisixConnection(
            await adminEndpoints.ResolveAsync(deployment, cancellationToken),
            keys.AdminKey,
            keys.ViewerKey);
        ApisixCallResult result;

        try
        {
            result = await apisix.ValidateSchemaAsync(connection, kind, body, cancellationToken);
        }
        catch (Exception ex) when (ex is ApisixException or HttpRequestException)
        {
            return new SchemaValidationOutcome(
                false,
                [$"无法连接 Admin API，已跳过远程 schema 校验：{ex.Message}"]);
        }

        if (!result.Ok)
        {
            throw Shared.Abstractions.BusinessErrorException.Invalid(
                "schema_invalid",
                scrubber.ScrubAndTruncate(result.Error, secrets) ?? "APISIX schema 校验失败。");
        }

        return new SchemaValidationOutcome(true, []);
    }
}
