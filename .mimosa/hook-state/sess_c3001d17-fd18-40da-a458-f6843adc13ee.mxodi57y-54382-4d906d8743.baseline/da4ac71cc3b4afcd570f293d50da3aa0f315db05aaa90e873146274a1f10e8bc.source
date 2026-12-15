using Cardo.Data;
using Cardo.Data.Entities;
using Cardo.Shared;
using Microsoft.EntityFrameworkCore;

namespace Cardo.GatewayControl.Services;

/// <summary>自动登记的名称与 Admin URL 冲突检查；只读查询，不修改数据。</summary>
internal static class GatewayAppRegistryNaming
{
    public static async Task<string?> ResolveNameAsync(
        CardoDbContext db,
        Guid? excludeId,
        AppGatewayRuntime runtime,
        CancellationToken cancellationToken)
    {
        var desired = GatewayAppTargetFactory.Truncate(
            string.IsNullOrWhiteSpace(runtime.DeploymentName)
                ? runtime.PackageSlug
                : runtime.DeploymentName.Trim(),
            100);

        if (desired.Length == 0)
        {
            desired = "gateway-app";
        }

        if (await NameAvailableAsync(db, desired, excludeId, cancellationToken))
        {
            return desired;
        }

        var prefix = GatewayAppTargetFactory.Truncate($"{desired} ({runtime.PackageSlug})", 100);
        if (await NameAvailableAsync(db, prefix, excludeId, cancellationToken))
        {
            return prefix;
        }

        for (var i = 2; i <= 100; i++)
        {
            var suffix = $" ({i})";
            var candidate = GatewayAppTargetFactory.Truncate(prefix, 100 - suffix.Length) + suffix;

            if (await NameAvailableAsync(db, candidate, excludeId, cancellationToken))
            {
                return candidate;
            }
        }

        return null;
    }

    public static async Task<bool> AdminUrlTakenAsync(
        CardoDbContext db,
        string adminUrl,
        Guid? excludeId,
        CancellationToken cancellationToken)
    {
        var deploymentTaken = await db.GatewayDeployments.AnyAsync(
            x => x.DeletedAt == null
                 && x.AdminUrl == adminUrl
                 && (excludeId == null || x.Id != excludeId),
            cancellationToken);

        if (deploymentTaken
            || !Uri.TryCreate(adminUrl, UriKind.Absolute, out var uri)
            || uri.Scheme is not ("http" or "https"))
        {
            return deploymentTaken;
        }

        var path = uri.AbsolutePath is "" or "/" ? string.Empty : uri.AbsolutePath;

        return await db.GatewayEndpoints.AnyAsync(
            x => x.Role == GatewayEndpointRoles.Admin
                 && x.DeletedAt == null
                 && x.Scheme == uri.Scheme
                 && x.Host == uri.Host
                 && x.Port == uri.Port
                 && x.Path == path
                 && (excludeId == null || x.DeploymentId != excludeId),
            cancellationToken);
    }

    private static async Task<bool> NameAvailableAsync(
        CardoDbContext db,
        string name,
        Guid? excludeId,
        CancellationToken cancellationToken)
        => !await db.GatewayDeployments.AnyAsync(
            x => x.DeletedAt == null
                 && x.Name == name
                 && (excludeId == null || x.Id != excludeId),
            cancellationToken);
}