using System.Text.Json;
using System.Text.Json.Serialization;
using Mc609.Data.Entities;

namespace Mc609.Gateway.Configuration;

/// <summary>
/// 发布记录携带的管理状态基线副本：四张管理表在发布/尝试当时的全部可编辑字段。
/// 变更集以"上一条有效记录的基线"对"管理表当前值"计算差异，因此基线必须包含显示字段，
/// 使删除对象也能解析名称。字段名与前端契约一致（camelCase）。
/// </summary>
public sealed class GatewayBaselineDocument
{
    public List<GatewayBaselineApplication> Applications { get; set; } = [];

    public List<GatewayBaselineRoute> Routes { get; set; } = [];

    public List<GatewayBaselineCluster> Clusters { get; set; } = [];

    public List<GatewayBaselineDestination> Destinations { get; set; } = [];

    public static GatewayBaselineDocument FromEntities(
        IReadOnlyList<GatewayApplication> applications,
        IReadOnlyList<GatewayRoute> routes,
        IReadOnlyList<GatewayCluster> clusters,
        IReadOnlyList<GatewayDestination> destinations)
        => new()
        {
            Applications = applications.Select(GatewayBaselineApplication.From).ToList(),
            Routes = routes.Select(GatewayBaselineRoute.From).ToList(),
            Clusters = clusters.Select(GatewayBaselineCluster.From).ToList(),
            Destinations = destinations.Select(GatewayBaselineDestination.From).ToList(),
        };
}

public sealed class GatewayBaselineApplication
{
    public Guid Id { get; set; }
    public string Name { get; set; } = string.Empty;
    public string DisplayName { get; set; } = string.Empty;
    public string? Description { get; set; }
    public bool Enabled { get; set; }

    public static GatewayBaselineApplication From(GatewayApplication entity) => new()
    {
        Id = entity.Id,
        Name = entity.Name,
        DisplayName = entity.DisplayName,
        Description = entity.Description,
        Enabled = entity.Enabled,
    };
}

public sealed class GatewayBaselineCluster
{
    public Guid Id { get; set; }
    public string Name { get; set; } = string.Empty;
    public string DisplayName { get; set; } = string.Empty;
    public string? Description { get; set; }
    public bool Enabled { get; set; }
    public string Yarp { get; set; } = "{}";

    public static GatewayBaselineCluster From(GatewayCluster entity) => new()
    {
        Id = entity.Id,
        Name = entity.Name,
        DisplayName = entity.DisplayName,
        Description = entity.Description,
        Enabled = entity.Enabled,
        Yarp = entity.YarpJson,
    };
}

public sealed class GatewayBaselineDestination
{
    public Guid Id { get; set; }
    public Guid ClusterId { get; set; }
    public string Name { get; set; } = string.Empty;
    public string Address { get; set; } = string.Empty;
    public string? Host { get; set; }
    public string Metadata { get; set; } = "{}";
    public bool Enabled { get; set; }

    public static GatewayBaselineDestination From(GatewayDestination entity) => new()
    {
        Id = entity.Id,
        ClusterId = entity.ClusterId,
        Name = entity.Name,
        Address = entity.Address,
        Host = entity.Host,
        Metadata = entity.MetadataJson,
        Enabled = entity.Enabled,
    };
}

public sealed class GatewayBaselineRoute
{
    public Guid Id { get; set; }
    public Guid ApplicationId { get; set; }
    public string Name { get; set; } = string.Empty;
    public string DisplayName { get; set; } = string.Empty;
    public Guid ClusterId { get; set; }
    public string Protection { get; set; } = string.Empty;
    public string? ResourceIdentifier { get; set; }
    public List<string> RequiredScopes { get; set; } = [];
    public bool StripAuthorization { get; set; }
    public List<string> Hosts { get; set; } = [];
    public string? PathPrefix { get; set; }
    public string? PathPattern { get; set; }
    public bool StripPrefix { get; set; }
    public List<string> Methods { get; set; } = [];
    public int Order { get; set; }
    public string Yarp { get; set; } = "{}";
    public bool Enabled { get; set; }

    public static GatewayBaselineRoute From(GatewayRoute entity) => new()
    {
        Id = entity.Id,
        ApplicationId = entity.ApplicationId,
        Name = entity.Name,
        DisplayName = entity.DisplayName,
        ClusterId = entity.ClusterId,
        Protection = entity.Protection,
        ResourceIdentifier = entity.ResourceIdentifier,
        RequiredScopes = [.. entity.RequiredScopes],
        StripAuthorization = entity.StripAuthorization,
        Hosts = [.. entity.Hosts],
        PathPrefix = entity.PathPrefix,
        PathPattern = entity.PathPattern,
        StripPrefix = entity.StripPrefix,
        Methods = [.. entity.Methods],
        Order = entity.Order,
        Yarp = entity.YarpJson,
        Enabled = entity.Enabled,
    };
}

public static class GatewayBaselineJson
{
    private static readonly JsonSerializerOptions Options = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        WriteIndented = false,
    };

    public static string Serialize(GatewayBaselineDocument document)
        => JsonSerializer.Serialize(document, Options);

    public static GatewayBaselineDocument Deserialize(string json)
        => JsonSerializer.Deserialize<GatewayBaselineDocument>(json, Options)
           ?? new GatewayBaselineDocument();
}
