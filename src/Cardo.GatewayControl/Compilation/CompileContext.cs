using System.Text.Json.Nodes;
using Cardo.Certificates.Abstractions;
using Cardo.Data.Entities;

namespace Cardo.GatewayControl.Compilation;

/// <summary>编译期的只读索引与资源收集器；单个路由/上游编译器共享同一上下文。</summary>
public sealed class CompileContext
{
    private readonly Dictionary<string, string> _pluginSecrets;

    public CompileContext(GatewayCompileInput input)
    {
        Input = input;
        Applications = input.Applications.ToDictionary(x => x.Id);
        Clusters = input.Clusters.ToDictionary(x => x.Id);
        CertificateBindings = input.CertificateBindings.ToDictionary(x => x.Id);
        Certificates = input.Certificates;
        CertificateMaterials = input.CertificateMaterials;
        CredentialSecrets = input.CredentialSecrets;
        Consumers = input.Consumers.ToDictionary(x => x.Id);
        Groups = input.ConsumerGroups.ToDictionary(x => x.Id);
        CredentialsByConsumer = input.Credentials
            .GroupBy(x => x.ConsumerId)
            .ToDictionary(x => x.Key, x => (IReadOnlyList<GatewayConsumerCredential>)x.ToList());
        BindingsByRoute = input.Bindings
            .GroupBy(x => x.RouteId)
            .ToDictionary(x => x.Key, x => (IReadOnlyList<GatewayRouteConsumerBinding>)x.ToList());
        _pluginSecrets = new Dictionary<string, string>(input.PluginSecrets, StringComparer.Ordinal);
    }

    public GatewayCompileInput Input { get; }

    public IReadOnlyDictionary<Guid, GatewayApplication> Applications { get; }

    public IReadOnlyDictionary<Guid, GatewayUpstreamCluster> Clusters { get; }

    public IReadOnlyDictionary<Guid, GatewayCertificateBinding> CertificateBindings { get; }

    public IReadOnlyDictionary<Guid, CertificateDescriptor> Certificates { get; }

    public IReadOnlyDictionary<Guid, IReadOnlyList<CertificatePairMaterial>> CertificateMaterials { get; }

    public IReadOnlyDictionary<Guid, IReadOnlyDictionary<string, string>> CredentialSecrets { get; }

    public IReadOnlyDictionary<Guid, GatewayConsumer> Consumers { get; }

    public IReadOnlyDictionary<Guid, GatewayConsumerGroup> Groups { get; }

    public IReadOnlyDictionary<Guid, IReadOnlyList<GatewayConsumerCredential>> CredentialsByConsumer { get; }

    public IReadOnlyDictionary<Guid, IReadOnlyList<GatewayRouteConsumerBinding>> BindingsByRoute { get; }

    public List<CompiledResource> Resources { get; } = [];

    private readonly HashSet<Guid> _compiledUpstreams = [];

    public void EnsureUpstream(GatewayUpstreamCluster cluster)
    {
        if (_compiledUpstreams.Add(cluster.Id))
        {
            UpstreamCompiler.Build(this, cluster);
        }
    }

    public List<CompileIssue> Blocking { get; } = [];

    public List<string> Warnings { get; } = [];

    public JsonObject? Schema(string pluginName, bool stream)
        => (stream ? Input.StreamPluginSchemas : Input.PluginSchemas).GetValueOrDefault(pluginName);

    public string? PluginSecret(string ownerKind, string ownerId, string fieldPath)
        => _pluginSecrets.GetValueOrDefault($"{ownerKind}:{ownerId}:{fieldPath}");

    public void Block(string code, string message, string? kind = null, string? resourceId = null, string? name = null)
        => Blocking.Add(new CompileIssue(code, message, kind, resourceId, name));

    public void Warn(string message)
    {
        if (!Warnings.Contains(message, StringComparer.Ordinal))
        {
            Warnings.Add(message);
        }
    }

    public CompiledResource Add(
        string kind,
        string resourceId,
        JsonObject body,
        IReadOnlyList<CompiledSecret> secrets,
        IReadOnlyList<ResourceDependency>? dependencies = null)
    {
        var normalized = (JsonObject)ResourceNormalizer.Normalize(body);
        var resource = new CompiledResource(
            kind,
            resourceId,
            normalized,
            ResourceNormalizer.HashWithSecrets(normalized, secrets),
            secrets,
            dependencies ?? []);

        Resources.Add(resource);
        return resource;
    }
}

public static class CompileJson
{
    public static JsonArray Strings(IEnumerable<string> values)
    {
        var array = new JsonArray();
        foreach (var value in values)
        {
            array.Add(value);
        }

        return array;
    }

    public static JsonArray Ints(IEnumerable<int> values)
    {
        var array = new JsonArray();
        foreach (var value in values)
        {
            array.Add(value);
        }

        return array;
    }

    public static JsonObject Labels(Dictionary<string, string> labels)
    {
        var result = new JsonObject();
        foreach (var pair in labels)
        {
            result[pair.Key] = pair.Value;
        }

        return result;
    }
}
