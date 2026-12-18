using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;
using Cardo.Certificates.Abstractions;
using Cardo.Data;
using Cardo.GatewayControl.Apisix;
using Cardo.GatewayControl.Stores;
using Cardo.Shared.Abstractions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Cardo.GatewayControl.Services;

/// <summary>
/// 通过 APISIX Admin API 下发高优先级临时路由响应 ACME HTTP-01 校验，校验完成后清理。
/// </summary>
public sealed class ApisixHttpChallengeResponder(
    CardoDbContext db,
    DeploymentCredentialStore credentials,
    IGatewayAdminEndpointSelector adminEndpoints,
    IGatewayDataPlane dataPlane,
    ILogger<ApisixHttpChallengeResponder> logger) : IAcmeHttpChallengeResponder
{
    public async Task TestAsync(Guid? deploymentId, CancellationToken cancellationToken)
    {
        var targets = await ResolveTargetsAsync(deploymentId, cancellationToken);
        foreach (var (name, connection) in targets)
        {
            var probe = await dataPlane.ValidateKeyAsync(connection, DataPlaneKey.Admin, cancellationToken);
            if (!probe.Ok)
            {
                throw BusinessErrorException.Conflict(
                    "http01_gateway_unreachable",
                    $"网关「{name}」Admin API 校验失败：{probe.Error ?? "不可达"}");
            }
        }
    }

    public async Task<string> PresentAsync(
        Guid? deploymentId,
        string domain,
        string token,
        string keyAuthorization,
        CancellationToken cancellationToken)
    {
        var targets = await ResolveTargetsAsync(deploymentId, cancellationToken);
        var routeId = BuildRouteId(domain, token);
        var body = new JsonObject
        {
            ["name"] = routeId,
            ["uri"] = $"/.well-known/acme-challenge/{token}",
            ["hosts"] = new JsonArray(domain),
            ["methods"] = new JsonArray("GET", "HEAD"),
            ["priority"] = 10000,
            ["plugins"] = new JsonObject
            {
                ["response-rewrite"] = new JsonObject
                {
                    ["status_code"] = 200,
                    ["headers"] = new JsonObject
                    {
                        ["Content-Type"] = "text/plain",
                    },
                    ["body"] = keyAuthorization,
                },
            },
        };

        var succeeded = 0;
        string? lastError = null;
        foreach (var (name, connection) in targets)
        {
            var result = await dataPlane.PutResourceAsync(
                connection,
                ApisixResourceKinds.Route,
                routeId,
                body,
                cancellationToken);

            if (result.Ok)
            {
                succeeded++;
            }
            else
            {
                lastError = $"{name}: {result.Error ?? $"HTTP {result.StatusCode}"}";
                logger.LogWarning(
                    "下发 HTTP-01 临时路由失败：deployment={DeploymentName} route={RouteId} error={Error}",
                    name,
                    routeId,
                    lastError);
            }
        }

        if (succeeded == 0)
        {
            throw BusinessErrorException.Conflict(
                "http01_present_failed",
                $"无法向 APISIX 下发 HTTP-01 应答路由：{lastError ?? "未知错误"}");
        }

        return routeId;
    }

    public async Task CleanupAsync(
        Guid? deploymentId,
        string domain,
        string token,
        CancellationToken cancellationToken)
    {
        List<(string Name, ApisixConnection Connection)> targets;
        try
        {
            targets = await ResolveTargetsAsync(deploymentId, cancellationToken);
        }
        catch (BusinessErrorException)
        {
            return;
        }

        var routeId = BuildRouteId(domain, token);
        foreach (var (name, connection) in targets)
        {
            try
            {
                var result = await dataPlane.DeleteResourceAsync(
                    connection,
                    ApisixResourceKinds.Route,
                    routeId,
                    cancellationToken);
                if (!result.Ok)
                {
                    logger.LogWarning(
                        "清理 HTTP-01 临时路由失败：deployment={DeploymentName} route={RouteId} error={Error}",
                        name,
                        routeId,
                        result.Error);
                }
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                logger.LogWarning(
                    ex,
                    "清理 HTTP-01 临时路由异常：deployment={DeploymentName} route={RouteId}",
                    name,
                    routeId);
            }
        }
    }

    private async Task<List<(string Name, ApisixConnection Connection)>> ResolveTargetsAsync(
        Guid? deploymentId,
        CancellationToken cancellationToken)
    {
        var query = db.GatewayDeployments
            .AsNoTracking()
            .Where(x => x.DeletedAt == null);

        if (deploymentId is { } targetId)
        {
            query = query.Where(x => x.Id == targetId);
        }

        var deployments = await query
            .OrderBy(x => x.Name)
            .ToListAsync(cancellationToken);

        var targets = new List<(string Name, ApisixConnection Connection)>(deployments.Count);
        foreach (var deployment in deployments)
        {
            var keys = await credentials.FindAsync(deployment.Id, cancellationToken);
            if (keys is null)
            {
                continue;
            }

            var adminUrl = await adminEndpoints.ResolveAsync(deployment, cancellationToken);
            if (!Uri.TryCreate(adminUrl, UriKind.Absolute, out _))
            {
                continue;
            }

            targets.Add((deployment.Name, new ApisixConnection(adminUrl, keys.AdminKey, keys.ViewerKey)));
        }

        if (targets.Count == 0)
        {
            throw BusinessErrorException.Conflict(
                "http01_no_gateway",
                deploymentId is null
                    ? "没有可用的 APISIX 网关部署承担 HTTP-01 应答。"
                    : "指定的 APISIX 网关部署不可用或缺少 Admin 凭据。");
        }

        return targets;
    }

    private static string BuildRouteId(string domain, string token)
    {
        var input = Encoding.UTF8.GetBytes($"{domain.Trim().ToLowerInvariant()}:{token}");
        var hash = Convert.ToHexStringLower(SHA256.HashData(input));
        return $"cardo-acme-http01-{hash[..16]}";
    }
}
