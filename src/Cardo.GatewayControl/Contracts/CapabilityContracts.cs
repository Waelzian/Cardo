namespace Cardo.GatewayControl.Contracts;

/// <summary>能力档案：最近一次成功探测的版本、插件清单、stream/Control API 与警告。</summary>
public sealed record CapabilityProfileResponse(
    Guid DeploymentId,
    string? ApisixVersion,
    IReadOnlyList<string> HttpPlugins,
    IReadOnlyList<string> StreamPlugins,
    bool? StreamSupported,
    bool? ControlApiSupported,
    bool? CardoAuthPresent,
    string? CardoAuthVersion,
    string? CatalogHash,
    IReadOnlyList<string> Warnings,
    DateTimeOffset ProbedAt,
    string Verdict);

/// <summary>升级检查：存档档案与实时探测的差异。</summary>
public sealed record UpgradeCheckResponse(
    string? StoredVersion,
    string? LiveVersion,
    bool VersionChanged,
    IReadOnlyList<string> AddedHttpPlugins,
    IReadOnlyList<string> RemovedHttpPlugins,
    IReadOnlyList<string> AddedStreamPlugins,
    IReadOnlyList<string> RemovedStreamPlugins,
    bool StreamSupportedChanged,
    bool CatalogHashChanged,
    string Verdict,
    IReadOnlyList<string> Warnings,
    DateTimeOffset CheckedAt);
