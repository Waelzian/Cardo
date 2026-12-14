using System.Text.Json;

namespace Cardo.ServerControl.Infrastructure;

/// <summary>自更新清单的规范 JSON；签名与代理校验必须使用完全相同的字节。</summary>
public static class AgentReleaseManifest
{
    public static string Build(string version, string platform, string arch, string sha256, long size)
        => JsonSerializer.Serialize(new
        {
            version,
            platform,
            arch,
            sha256,
            size,
        });
}
