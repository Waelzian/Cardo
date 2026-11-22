namespace Cardo.Shared;

/// <summary>
/// 跨模块共享的 PostgreSQL advisory lock 键。取锁方必须在事务内执行
/// <c>SELECT pg_advisory_xact_lock(...)</c>，锁随事务提交或回滚释放。
/// </summary>
public static class CardoAdvisoryLocks
{
    /// <summary>
    /// 网关配置写与发布（“CARDOGTW” 的 ASCII 十六进制）。所有配置写、
    /// 快照发布以及资源/Scope 删除前的引用复查共用同一事务级锁，
    /// 保证引用检查与删除、路由创建与资源检查互相串行化。
    /// </summary>
    public const long Configuration = 0x4D43363039475457;

    /// <summary>
    /// 按部署派生的 advisory lock，串行化同一部署的发布创建、克隆目标与凭据变更。
    /// 不同部署互不阻塞；锁随事务提交或回滚释放。
    /// </summary>
    public static long ForDeployment(Guid deploymentId)
    {
        var hash = System.Security.Cryptography.SHA256.HashData(deploymentId.ToByteArray());
        return BitConverter.ToInt64(hash, 0);
    }
}
