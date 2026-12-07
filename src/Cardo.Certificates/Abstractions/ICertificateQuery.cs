namespace Cardo.Certificates.Abstractions;

/// <summary>单对证书与私钥；私钥只存在于内存，不进入日志/审计/快照 body。</summary>
public sealed record CertificatePairMaterial(string Cert, string Key);

/// <summary>网关编译与推送需要的证书元数据；不含私钥。</summary>
public sealed record CertificateDescriptor(
    Guid Id,
    string Name,
    string Source,
    string Status,
    int MaterialVersion,
    DateTimeOffset? NotBefore,
    DateTimeOffset? ExpiresAt,
    DateTimeOffset? LastIssuedAt,
    Guid? AcmeIssuerId,
    IReadOnlyList<string> AcmeDomains,
    bool AutoRenew,
    int RenewalLeadDays,
    bool IssuanceInProgress);

/// <summary>证书中心对网关模块提供的只读查询；跨模块不直接读对方表。</summary>
public interface ICertificateQuery
{
    Task<CertificateDescriptor?> FindAsync(Guid id, CancellationToken cancellationToken);

    /// <summary>返回全部证书的只读摘要；概览类统计使用，不含私钥。</summary>
    Task<IReadOnlyList<CertificateDescriptor>> ListAsync(CancellationToken cancellationToken);

    Task<IReadOnlyDictionary<Guid, CertificateDescriptor>> FindManyAsync(
        IReadOnlyCollection<Guid> ids,
        CancellationToken cancellationToken);

    /// <summary>返回解密后的证书材料；调用方必须只在内存中使用。</summary>
    Task<IReadOnlyDictionary<Guid, IReadOnlyList<CertificatePairMaterial>>> GetMaterialsAsync(
        IReadOnlyCollection<Guid> ids,
        CancellationToken cancellationToken);
}
