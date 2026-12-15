using System.Text.Json.Serialization;

namespace Cardo.Apps.Infrastructure;

/// <summary>
/// 原生程序组件：制品下载与校验后落盘，由 systemd（Linux）或 Windows Service 守护。
/// command 为空时使用制品本身作为可执行文件。
/// </summary>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed class AppManifestProcess
{
    public string Name { get; set; } = string.Empty;

    /// <summary>制品地址：控制面相对路径（/api/apps/artifacts/...）或完整 http(s) URL。</summary>
    public string? ArtifactUrl { get; set; }

    /// <summary>制品 SHA-256（64 位小写十六进制）；提供 artifactUrl 时必填。</summary>
    public string? Sha256 { get; set; }

    /// <summary>多架构制品；存在时优先于 artifactUrl/sha256。</summary>
    public List<AppManifestArtifact> Artifacts { get; set; } = [];

    /// <summary>启动命令；相对路径按工作目录解析。</summary>
    public string Command { get; set; } = string.Empty;

    public List<string> Args { get; set; } = [];

    /// <summary>工作目录；相对路径表示制品目录下的子目录。</summary>
    public string? WorkingDir { get; set; }

    public string? User { get; set; }

    public List<AppManifestEnv> Env { get; set; } = [];

    public List<AppManifestProcessFile> Files { get; set; } = [];

    public List<AppManifestPort> Ports { get; set; } = [];

    /// <summary>always / on-failure / never。</summary>
    public string RestartPolicy { get; set; } = "always";

    public bool EnableOnBoot { get; set; } = true;

    /// <summary>优雅停机信号；默认 SIGTERM，只接受 SIG 前缀大写信号名。</summary>
    public string? KillSignal { get; set; }

    public int TimeoutStopSeconds { get; set; } = 20;

    public int RestartDelaySeconds { get; set; } = 5;

    /// <summary>systemd After= 依赖单元。</summary>
    public List<string> After { get; set; } = [];

    /// <summary>systemd Requires= 强依赖单元。</summary>
    public List<string> Requires { get; set; } = [];

    /// <summary>热重载命令；配置变更时可执行。</summary>
    public string? ExecReload { get; set; }

    /// <summary>CPU 配额，如 150%（对应 CPUQuota=150%）。</summary>
    public string? CpuQuota { get; set; }

    /// <summary>内存硬上限，如 512M。</summary>
    public string? MemoryMax { get; set; }

    /// <summary>内存软上限，如 400M。</summary>
    public string? MemoryHigh { get; set; }

    public int? TasksMax { get; set; }

    public int? LimitNOFILE { get; set; }

    public bool NoNewPrivileges { get; set; }

    /// <summary>systemd ProtectSystem= strict / full / yes；空表示不启用。</summary>
    public string? ProtectSystem { get; set; }

    /// <summary>ProtectSystem 生效时追加的可写路径。</summary>
    public List<string> ReadWritePaths { get; set; } = [];

    /// <summary>跨修订保留的持久化目录（相对部署目录）；卸载时保留。</summary>
    public List<string> DataDirs { get; set; } = [];

    /// <summary>journal（默认）或 file。</summary>
    public string LogMode { get; set; } = "journal";

    public int LogMaxSizeMB { get; set; } = 50;

    public int LogMaxFiles { get; set; } = 3;

    public AppManifestHealthCheck? HealthCheck { get; set; }
}

/// <summary>原生程序的配置文件；path 为工作目录下的相对路径。</summary>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed class AppManifestProcessFile
{
    public string Path { get; set; } = string.Empty;

    public string Content { get; set; } = string.Empty;

    /// <summary>八进制权限，默认 0644。</summary>
    public int Mode { get; set; } = 0x1A4;
}

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed class AppManifestEnv
{
    public string Name { get; set; } = string.Empty;

    /// <summary>字面值；与 <see cref="FromParameter"/> 二选一。</summary>
    public string? Value { get; set; }

    public string? FromParameter { get; set; }
}
