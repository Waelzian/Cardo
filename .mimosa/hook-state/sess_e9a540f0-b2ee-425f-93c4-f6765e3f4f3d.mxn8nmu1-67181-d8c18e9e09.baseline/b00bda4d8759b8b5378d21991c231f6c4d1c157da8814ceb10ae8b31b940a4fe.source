using Cardo.Data;
using Cardo.GatewayControl.Models;
using Microsoft.EntityFrameworkCore;

namespace Cardo.GatewayControl.Services;

/// <summary>插件包删除前的引用扫描：路由、全局插件、调用方分组与插件元数据。</summary>
public sealed class PluginPackReferenceService(CardoDbContext db)
{
    public async Task<IReadOnlyList<string>> FindAsync(
        string name,
        CancellationToken cancellationToken)
    {
        var references = new List<string>();

        var routes = await db.GatewayRoutes
            .AsNoTracking()
            .Select(x => new { x.Name, x.Plugins })
            .ToListAsync(cancellationToken);

        references.AddRange(routes
            .Where(x => RouteModelJson.ParsePlugins(x.Plugins).ContainsKey(name))
            .Select(x => $"路由 {x.Name}"));

        var global = await db.GatewayGlobalPlugins
            .AsNoTracking()
            .Select(x => x.Plugins)
            .ToListAsync(cancellationToken);

        references.AddRange(global
            .Where(x => RouteModelJson.ParsePlugins(x).ContainsKey(name))
            .Select(_ => "全局插件"));

        var groups = await db.GatewayConsumerGroups
            .AsNoTracking()
            .Select(x => new { x.Name, x.Plugins })
            .ToListAsync(cancellationToken);

        references.AddRange(groups
            .Where(x => RouteModelJson.ParsePlugins(x.Plugins).ContainsKey(name))
            .Select(x => $"调用方分组 {x.Name}"));

        if (await db.GatewayPluginMetadata.AnyAsync(x => x.PluginName == name, cancellationToken))
        {
            references.Add("插件元数据");
        }

        return references.Distinct(StringComparer.Ordinal).Take(20).ToList();
    }
}
