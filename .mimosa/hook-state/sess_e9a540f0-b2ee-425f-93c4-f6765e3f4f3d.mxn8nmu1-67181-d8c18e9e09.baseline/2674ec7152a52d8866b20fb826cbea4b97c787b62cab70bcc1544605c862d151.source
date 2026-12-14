namespace Cardo.ControlPanel.Contracts;

/// <summary>
/// 从节点/容器/应用部署一键暴露到网关；服务负责创建应用、上游集群、目标实例与路由，
/// 并尽力立即发布。发布失败时保留草稿并返回警告。
/// </summary>
public sealed record ExposeToGatewayRequest(
    Guid GatewayDeploymentId,
    string ApplicationName,
    string NetworkMode,
    int TargetPort,
    string Protocol,
    Guid? ServerId,
    string? UpstreamHost,
    string? Domain,
    string PathPrefix,
    string AuthMode,
    string? ResourceIdentifier,
    Guid? ConsumerGroupId,
    string? RoleScopes,
    int? ListenPort,
    string? SourceType,
    string? SourceId);

public sealed record GatewayExposureResponse(
    Guid GatewayDeploymentId,
    Guid ApplicationId,
    Guid ClusterId,
    Guid RouteId,
    string RouteName,
    string UpstreamHost,
    int TargetPort,
    string AccessUrl,
    bool Published,
    Guid? ReleaseId,
    string? PublishWarning);

public sealed record GatewayExposureItem(
    Guid GatewayDeploymentId,
    Guid RouteId,
    string RouteName,
    Guid ApplicationId,
    string ApplicationName,
    string Kind,
    IReadOnlyList<string> Hosts,
    IReadOnlyList<string> Paths,
    string UpstreamHost,
    int UpstreamPort,
    int? ListenPort,
    string Protection,
    string? SourceType,
    string? SourceId,
    bool Enabled,
    DateTimeOffset CreatedAt);

public sealed record GatewayExposureListResponse(IReadOnlyList<GatewayExposureItem> Items);
