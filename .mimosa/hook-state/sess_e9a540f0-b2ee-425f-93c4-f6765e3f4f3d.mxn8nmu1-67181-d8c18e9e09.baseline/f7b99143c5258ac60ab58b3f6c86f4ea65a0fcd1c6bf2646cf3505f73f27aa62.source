using Cardo.Data;
using Microsoft.EntityFrameworkCore;

namespace Cardo.GatewayControl.Infrastructure;

/// <summary>
/// 受管对象删除或失去编译产物时同步清理字段补丁，避免留下“补丁目标不存在”的阻断。
/// </summary>
public static class ResourcePatchCleanup
{
    public static async Task RemoveAsync(
        CardoDbContext db,
        Guid deploymentId,
        string kind,
        string resourceId,
        CancellationToken cancellationToken)
    {
        var rows = await db.GatewayResourcePatches
            .Where(x => x.DeploymentId == deploymentId
                        && x.Kind == kind
                        && x.ResourceId == resourceId)
            .ToListAsync(cancellationToken);

        db.GatewayResourcePatches.RemoveRange(rows);
    }
}
