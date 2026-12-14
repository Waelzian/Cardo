using Cardo.Data.Entities;
using Cardo.Shared.Abstractions;

namespace Cardo.GatewayControl.Infrastructure;

/// <summary>原生资源与字段补丁共用的高级模式门禁。</summary>
public static class NativeModeGuard
{
    public static void EnsureEnabled(GatewayDeployment deployment)
    {
        if (!deployment.NativeResourcesEnabled)
        {
            throw BusinessErrorException.Conflict(
                "native_resources_disabled",
                "该部署尚未开启原生资源高级模式；请在部署设置中开启后再操作。");
        }
    }
}
