using System.Text.Json.Serialization;

namespace Cardo.Apps.Infrastructure;

// 运行时配置子类型：容器仓库、挂载、ulimit、多架构制品与探针。

/// <summary>私有镜像仓库凭据；服务地址为空时按镜像引用推断。</summary>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed class AppManifestRegistry
{
    public string? Server { get; set; }

    public string? Username { get; set; }

    /// <summary>secret 参数键；部署时解密后透传给节点。</summary>
    public string? PasswordParameter { get; set; }
}

/// <summary>宿主目录挂载：source 必须是绝对路径，且由节点按文件根白名单兜底校验。</summary>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed class AppManifestBind
{
    public string Source { get; set; } = string.Empty;

    public string ContainerPath { get; set; } = string.Empty;

    public bool ReadOnly { get; set; }
}

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed class AppManifestUlimit
{
    public string Name { get; set; } = string.Empty;

    public long Soft { get; set; }

    public long Hard { get; set; }
}

/// <summary>按 CPU 架构选择的制品包。</summary>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed class AppManifestArtifact
{
    /// <summary>amd64 或 arm64。</summary>
    public string Arch { get; set; } = string.Empty;

    public string Url { get; set; } = string.Empty;

    public string Sha256 { get; set; } = string.Empty;
}

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed class AppManifestHealthCheck
{
    /// <summary>command（默认）/ http / tcp；http 与 tcp 由 Agent 原生探测。</summary>
    public string Type { get; set; } = "command";

    /// <summary>容器内或宿主执行的命令；等价于 Docker CMD。</summary>
    public List<string> Command { get; set; } = [];

    /// <summary>http 探针地址，如 http://127.0.0.1:8080/health。</summary>
    public string? Url { get; set; }

    /// <summary>tcp 探针端口，探测 127.0.0.1:port。</summary>
    public int? Port { get; set; }

    public int IntervalSeconds { get; set; } = 10;

    public int TimeoutSeconds { get; set; } = 3;

    public int Retries { get; set; } = 3;

    public int StartPeriodSeconds { get; set; }
}
