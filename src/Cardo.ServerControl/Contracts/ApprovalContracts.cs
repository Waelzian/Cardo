namespace Cardo.ServerControl.Contracts;

/// <summary>审批人目录：用于判断除指定用户外是否还有具备审批权限的其他管理员。</summary>
public interface IApprovalPeerDirectory
{
    /// <summary>存在其他可审批管理员时返回 true；查询失败时应按保守值 true 处理。</summary>
    Task<bool> HasOtherApproverAsync(Guid excludedUserId, CancellationToken cancellationToken);
}
