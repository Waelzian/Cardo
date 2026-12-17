using Cardo.ServerControl.Contracts;

namespace Cardo.ServerControl.Services;

/// <summary>未接入身份服务时的保守实现：始终视为存在其他审批人。</summary>
internal sealed class StrictApprovalPeerDirectory : IApprovalPeerDirectory
{
    public Task<bool> HasOtherApproverAsync(Guid excludedUserId, CancellationToken cancellationToken)
        => Task.FromResult(true);
}
