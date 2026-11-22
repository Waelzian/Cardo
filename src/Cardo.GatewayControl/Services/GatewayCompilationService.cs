using Cardo.Data;
using Cardo.GatewayControl.Apisix;
using Cardo.GatewayControl.Compilation;
using Cardo.Shared;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace Cardo.GatewayControl.Services;

/// <summary>读取部署草稿并编译；变更集、预检与发布共用同一编译入口。</summary>
public sealed class GatewayCompilationService(
    CardoDbContext db,
    IResourceCatalog catalog,
    GatewayCompiler compiler,
    IOptions<IdentityEdgeOptions> options)
{
    public async Task<CompiledGateway> CompileAsync(Guid deploymentId, CancellationToken cancellationToken)
    {
        var applications = await db.GatewayApplications
            .Where(x => x.DeploymentId == deploymentId)
            .ToListAsync(cancellationToken);

        var routes = await db.GatewayRoutes
            .Where(x => x.DeploymentId == deploymentId)
            .ToListAsync(cancellationToken);

        var clusters = await db.GatewayUpstreamClusters
            .Include(x => x.Destinations)
            .Where(x => x.DeploymentId == deploymentId)
            .ToListAsync(cancellationToken);

        var resources = (await catalog.ListAsync(cancellationToken))
            .ToDictionary(x => x.Identifier, x => x, StringComparer.Ordinal);

        return compiler.Compile(new GatewayCompileInput(
            deploymentId,
            options.Value.AuthorizeUrl,
            applications,
            routes,
            clusters,
            resources));
    }
}
