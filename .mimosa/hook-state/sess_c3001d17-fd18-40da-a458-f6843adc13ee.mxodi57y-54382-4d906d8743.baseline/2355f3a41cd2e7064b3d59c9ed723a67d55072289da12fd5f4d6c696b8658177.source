using System.Text.Json.Serialization;

namespace Cardo.Apps.Infrastructure;

/// <summary>
/// 应用包 manifest v1。字段名按 camelCase 序列化；未知字段直接拒绝，避免拼写错误被静默忽略。
/// </summary>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed class AppPackageManifest
{
    public string ApiVersion { get; set; } = "cardo.dev/v1";

    public string Kind { get; set; } = "Application";

    public AppManifestMetadata Metadata { get; set; } = new();

    public AppManifestSpec Spec { get; set; } = new();
}

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed class AppManifestMetadata
{
    public string Slug { get; set; } = string.Empty;

    public string Name { get; set; } = string.Empty;

    public string Version { get; set; } = string.Empty;

    public string? Description { get; set; }

    public string? IconUrl { get; set; }

    /// <summary>系统应用：生命周期动作需要双人审批。</summary>
    public bool System { get; set; }

    public string? Vendor { get; set; }

    /// <summary>网关应用元数据；存在时部署收敛后自动进入 Gateway Registry。</summary>
    public AppManifestGateway? Gateway { get; set; }
}

/// <summary>网关应用如何把运行端口和密钥映射到 Gateway Registry。</summary>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed class AppManifestGateway
{
    public string AdminPort { get; set; } = "admin";

    public string DataPlanePort { get; set; } = "http";

    /// <summary>Prometheus 指标端口名；缺省时实例显示 metrics_not_configured，不猜 9091。</summary>
    public string? MetricsPort { get; set; }

    public string AdminKeyParameter { get; set; } = "adminKey";

    public string ViewerKeyParameter { get; set; } = "viewerKey";

    public string? RegionLabelParameter { get; set; } = "regionLabel";

    public string? LongitudeParameter { get; set; } = "longitude";

    public string? LatitudeParameter { get; set; } = "latitude";

    /// <summary>应用商店部署使用的运行时；当前只允许 container.docker。</summary>
    public AppManifestGatewayRuntime Runtime { get; set; } = new();

    /// <summary>网关代理模式：external / sidecar / none。</summary>
    public AppManifestGatewayAgent Agent { get; set; } = new();
}

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed class AppManifestGatewayRuntime
{
    public string Kind { get; set; } = "container.docker";

    /// <summary>容器名后缀；实际名称为 cardo-app-&lt;shortId&gt;-&lt;resourceName&gt;。</summary>
    public string ResourceName { get; set; } = "apisix";
}

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed class AppManifestGatewayAgent
{
    public string Mode { get; set; } = "external";
}

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed class AppManifestSpec
{
    /// <summary>运行时：container（默认）或 process（直接运行二进制/可执行程序）。</summary>
    public string Runtime { get; set; } = "container";

    public List<AppManifestContainer> Containers { get; set; } = [];

    public List<AppManifestProcess> Processes { get; set; } = [];

    public List<AppManifestParameter> Parameters { get; set; } = [];

    /// <summary>依赖的包 slug；部署时要求同节点存在运行中的对应部署。</summary>
    public List<string> DependsOn { get; set; } = [];

    public AppManifestConstraints Constraints { get; set; } = new();

    public AppManifestHooks Hooks { get; set; } = new();
}

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed class AppManifestContainer
{
    public string Name { get; set; } = string.Empty;

    public string Image { get; set; } = string.Empty;

    /// <summary>私有仓库凭据；密码通过 secret 参数注入。</summary>
    public AppManifestRegistry? Registry { get; set; }

    public List<string> Command { get; set; } = [];

    public List<string> Args { get; set; } = [];

    public List<AppManifestEnv> Env { get; set; } = [];

    public List<AppManifestPort> Ports { get; set; } = [];

    public List<AppManifestVolume> Volumes { get; set; } = [];

    /// <summary>受控宿主目录挂载；路径必须命中节点文件根白名单。</summary>
    public List<AppManifestBind> Binds { get; set; } = [];

    public List<AppManifestFile> Files { get; set; } = [];

    public AppManifestResources? Resources { get; set; }

    /// <summary>unless-stopped（默认）/ always / on-failure / no。</summary>
    public string? RestartPolicy { get; set; }

    /// <summary>bridge（默认）/ host / none / 自定义网络名。</summary>
    public string? NetworkMode { get; set; }

    /// <summary>除部署网络和 cardo-apps 外，附加到已有网络的网络名。</summary>
    public List<string> Networks { get; set; } = [];

    /// <summary>写入容器 /etc/hosts 的额外主机，格式 host:address；address 支持参数占位。</summary>
    public List<string> ExtraHosts { get; set; } = [];

    public long? ShmSizeBytes { get; set; }

    public List<AppManifestUlimit> Ulimits { get; set; } = [];

    public bool ReadOnlyRootfs { get; set; }

    /// <summary>容器启动后执行的命令（失败即回滚）。</summary>
    public List<string> PostStart { get; set; } = [];

    /// <summary>停止旧容器前执行的命令。</summary>
    public List<string> PreStop { get; set; } = [];

    public AppManifestHealthCheck? HealthCheck { get; set; }
}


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

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed class AppManifestPort
{
    public string Name { get; set; } = string.Empty;

    public int ContainerPort { get; set; }

    public string Protocol { get; set; } = "tcp";

    /// <summary>部署时可覆盖的默认 host 端口；不填则部署时必须显式指定。</summary>
    public int? DefaultHostPort { get; set; }
}

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed class AppManifestVolume
{
    public string Name { get; set; } = string.Empty;

    public string ContainerPath { get; set; } = string.Empty;

    public bool ReadOnly { get; set; }
}

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed class AppManifestFile
{
    /// <summary>容器内绝对路径；由 Agent 写入受控目录后挂载。</summary>
    public string Path { get; set; } = string.Empty;

    public string Content { get; set; } = string.Empty;

    /// <summary>八进制权限，默认 0644。</summary>
    public int Mode { get; set; } = 0x1A4;

    /// <summary>以读写方式挂载，供网关代理改写受管段落；默认只读。</summary>
    public bool Writable { get; set; }
}

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed class AppManifestResources
{
    /// <summary>CPU 核数，例如 0.5。</summary>
    public double? Cpus { get; set; }

    public long? MemoryBytes { get; set; }
}


[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed class AppManifestParameter
{
    public string Key { get; set; } = string.Empty;

    public string Label { get; set; } = string.Empty;

    public string? Description { get; set; }

    /// <summary>string / int / bool / secret。</summary>
    public string Type { get; set; } = "string";

    public bool Required { get; set; }

    public string? Default { get; set; }

    public string? Pattern { get; set; }
}

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed class AppManifestConstraints
{
    /// <summary>v1 只支持 linux。</summary>
    public string Os { get; set; } = "linux";

    public List<string> Arch { get; set; } = ["amd64", "arm64"];

    public List<string> Tags { get; set; } = [];
}

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed class AppManifestHooks
{
    public List<string> PostStart { get; set; } = [];

    public List<string> PreStop { get; set; } = [];
}
