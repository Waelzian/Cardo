namespace Cardo.Shared;

/// <summary>只读业务资源目录条目：标识符、显示名、启用状态与所属 Scope。</summary>
public sealed record CatalogResource(
    string Identifier,
    string DisplayName,
    bool Enabled,
    IReadOnlyList<string> Scopes);

/// <summary>
/// 业务资源目录的只读接口。Identity 实现，GatewayControl 通过它校验应用资源绑定与
/// Scope 归属，避免网关模块反向依赖身份模块。
/// </summary>
public interface IResourceCatalog
{
    Task<IReadOnlyList<CatalogResource>> ListAsync(CancellationToken cancellationToken);

    Task<CatalogResource?> FindAsync(string identifier, CancellationToken cancellationToken);
}
