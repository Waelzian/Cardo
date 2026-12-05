using System.Text.Json;

namespace Cardo.Observability.Contracts;

public sealed record PlatformAlertResponse(
    Guid Id,
    string Kind,
    string SubjectType,
    string SubjectId,
    string? SubjectName,
    string Severity,
    string State,
    string Summary,
    JsonElement? Detail,
    DateTimeOffset StartedAt,
    DateTimeOffset LastSeenAt,
    DateTimeOffset? ResolvedAt,
    DateTimeOffset? NotifiedAt);

public sealed record PlatformAlertPage(
    IReadOnlyList<PlatformAlertResponse> Items,
    int Total,
    int OpenCritical,
    int OpenWarning);

public sealed record GatewayObservabilityItem(
    Guid DeploymentId,
    string Name,
    string EnvironmentName,
    string Kind,
    string HealthStatus,
    DateTimeOffset? LastHealthAt,
    bool MetricsRead,
    bool LogRead,
    long Requests,
    long Denied,
    double DenyRate,
    long RedisUnavailable,
    long IdpUnavailable,
    long RefreshFail,
    long BreakerOpen,
    int OpenAlerts);

public sealed record GatewaySeriesPoint(
    DateTimeOffset BucketAt,
    long Requests,
    long Allowed,
    long Denied,
    long RedisUnavailable,
    long IdpUnavailable,
    long RefreshFail,
    long BreakerOpen);

public sealed record GatewaySeriesResponse(
    Guid DeploymentId,
    IReadOnlyList<GatewaySeriesPoint> Items);

public sealed record ObservabilityCounts(
    int Gateways,
    int GatewaysHealthy,
    int GatewaysMetricsRead,
    int OpenCritical,
    int OpenWarning,
    int CertificatesAttention,
    int AgentsOffline);

public sealed record ObservabilityOverview(
    ObservabilityCounts Counts,
    IReadOnlyList<GatewayObservabilityItem> Gateways,
    IReadOnlyList<PlatformAlertResponse> RecentAlerts);
