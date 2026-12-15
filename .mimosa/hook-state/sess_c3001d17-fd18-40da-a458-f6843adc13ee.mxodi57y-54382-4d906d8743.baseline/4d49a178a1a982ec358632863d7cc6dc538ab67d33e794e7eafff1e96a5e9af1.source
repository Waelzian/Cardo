namespace Cardo.Certificates.Abstractions;

/// <summary>证书在某个目标上的附件视图；由目标模块（当前为网关）实现。</summary>
public sealed record CertificateTargetBindingInfo(
    Guid BindingId,
    Guid TargetId,
    string TargetName,
    string Usage,
    string Status,
    int MaterialVersion,
    int AppliedMaterialVersion,
    string? LastError,
    DateTimeOffset UpdatedAt);

public sealed record CertificateTargetSummary(
    int Total,
    int Server,
    int Client,
    int Failed,
    int Blocked);

/// <summary>
/// 证书中心的推送目标。证书中心只发出“证书已签发/材料已变化”通知，
/// 具体如何生成发布、如何落数据面由目标模块负责。
/// </summary>
public interface ICertificateTarget
{
    string TargetType { get; }

    Task<IReadOnlyDictionary<Guid, IReadOnlyList<CertificateTargetBindingInfo>>> ListBindingsAsync(
        IReadOnlyCollection<Guid> certificateIds,
        CancellationToken cancellationToken);

    Task<CertificateTargetSummary> GetSummaryAsync(CancellationToken cancellationToken);

    /// <summary>ACME 签发/续期成功：目标应立即推送已开启证书推送的绑定。</summary>
    Task OnIssuedAsync(Guid certificateId, int materialVersion, CancellationToken cancellationToken);

    /// <summary>手工材料变化：目标应把绑定标记为待发布，不自动写数据面。</summary>
    Task OnMaterialChangedAsync(Guid certificateId, int materialVersion, CancellationToken cancellationToken);
}
