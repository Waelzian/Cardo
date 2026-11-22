using System.Text.Json.Nodes;
using Cardo.Data.Entities;
using Cardo.Shared;

namespace Cardo.GatewayControl.Compilation;

public sealed record GatewayCompileInput(
    Guid DeploymentId,
    string AuthorizeUrl,
    IReadOnlyList<GatewayApplication> Applications,
    IReadOnlyList<GatewayRoute> Routes,
    IReadOnlyList<GatewayUpstreamCluster> Clusters,
    IReadOnlyDictionary<string, CatalogResource> Resources);

public sealed record CompiledResource(string Kind, string ResourceId, JsonObject Body, string Hash);

public sealed record CompiledRoutePolicy(
    string RouteId,
    string Protection,
    string? ResourceIdentifier,
    IReadOnlyList<string> RequiredScopes);

public sealed record CompileIssue(
    string Code,
    string Message,
    string? Kind = null,
    string? ResourceId = null,
    string? ResourceName = null);

public sealed record CompiledGateway(
    IReadOnlyList<CompiledResource> Upstreams,
    IReadOnlyList<CompiledResource> Routes,
    IReadOnlyList<CompiledRoutePolicy> Policies,
    string Baseline,
    string Hash,
    IReadOnlyList<CompileIssue> Blocking,
    IReadOnlyList<string> Warnings)
{
    public bool CanPublish => Blocking.Count == 0;

    public IReadOnlyList<CompiledResource> AllResources
        => Upstreams.Concat(Routes).ToList();
}
