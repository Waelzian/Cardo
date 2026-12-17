using System.Net.Http.Json;
using Cardo.ServerControl.Contracts;
using Microsoft.Extensions.Logging;

namespace Cardo.Host.PanelAuth;

/// <summary>通过 IdP 内部 API 判断是否存在其他可审批管理员；不可用时按保守值保持双人审批。</summary>
public sealed class IdpApprovalPeerDirectory(
    IdpProxyClient idp,
    ILogger<IdpApprovalPeerDirectory> logger) : IApprovalPeerDirectory
{
    public async Task<bool> HasOtherApproverAsync(
        Guid excludedUserId,
        CancellationToken cancellationToken)
    {
        try
        {
            using var response = await idp.SendServiceAsync(
                HttpMethod.Get,
                $"/api/internal/approval-peers?exclude={excludedUserId:D}",
                content: null,
                source: null,
                cancellationToken);

            if (!response.IsSuccessStatusCode)
            {
                logger.LogWarning("读取审批人目录失败：HTTP {StatusCode}", (int)response.StatusCode);
                return true;
            }

            var payload = await response.Content.ReadFromJsonAsync<ApprovalPeerPayload>(cancellationToken);
            return payload?.HasOtherApprovers ?? true;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogWarning(ex, "读取审批人目录异常，保持严格双人审批。");
            return true;
        }
    }

    private sealed record ApprovalPeerPayload(bool HasOtherApprovers);
}
