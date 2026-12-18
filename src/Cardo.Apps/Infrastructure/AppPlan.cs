namespace Cardo.Apps.Infrastructure;

/// <summary>
/// 下发给 Node Agent 的运行时计划。存储在修订里的模板只含 <c>${param:key}</c> 占位；
/// 下发前渲染成具体值，明文不落库。
/// </summary>
public sealed class AppPlan
{
    public string ApiVersion { get; set; } = "cardo.dev/plan/v1";

    public Guid DeploymentId { get; set; }

    public Guid RevisionId { get; set; }

    public int RevisionNumber { get; set; }

    public string Action { get; set; } = "apply";

    /// <summary>运行时：container 或 process；决定 agent 选择哪个执行器。</summary>
    public string Runtime { get; set; } = "container";

    public string Network { get; set; } = string.Empty;

    public List<AppPlanContainer> Containers { get; set; } = [];

    public List<AppPlanProcess> Processes { get; set; } = [];

    public AppPlanHooks Hooks { get; set; } = new();
}

/// <summary>原生程序运行计划：制品、启动命令、工作目录与守护信息。</summary>
public sealed class AppPlanProcess
{
    public string Name { get; set; } = string.Empty;

    public string Alias { get; set; } = string.Empty;

    /// <summary>systemd unit 名或 Windows 服务名。</summary>
    public string Unit { get; set; } = string.Empty;

    public string? ArtifactUrl { get; set; }

    public string? Sha256 { get; set; }

    /// <summary>多架构制品（arch → 地址与校验和）；非空时优先。</summary>
    public List<AppPlanArtifact> Artifacts { get; set; } = [];

    public string Command { get; set; } = string.Empty;

    public List<string> Args { get; set; } = [];

    public string? WorkingDir { get; set; }

    public string? User { get; set; }

    public Dictionary<string, string> Env { get; set; } = new(StringComparer.Ordinal);

    public List<AppPlanPort> Ports { get; set; } = [];

    public List<AppPlanProcessFile> Files { get; set; } = [];

    public string RestartPolicy { get; set; } = "always";

    public bool EnableOnBoot { get; set; } = true;

    public string? KillSignal { get; set; }

    public int TimeoutStopSeconds { get; set; } = 20;

    public int RestartDelaySeconds { get; set; } = 5;

    public List<string> After { get; set; } = [];

    public List<string> Requires { get; set; } = [];

    public string? ExecReload { get; set; }

    public string? CpuQuota { get; set; }

    public string? MemoryMax { get; set; }

    public string? MemoryHigh { get; set; }

    public int? TasksMax { get; set; }

    public int? LimitNOFILE { get; set; }

    public bool NoNewPrivileges { get; set; }

    public string? ProtectSystem { get; set; }

    public List<string> ReadWritePaths { get; set; } = [];

    public List<string> DataDirs { get; set; } = [];

    public string LogMode { get; set; } = "journal";

    public int LogMaxSizeMB { get; set; } = 50;

    public int LogMaxFiles { get; set; } = 3;

    public AppPlanHealthCheck? HealthCheck { get; set; }

    public Dictionary<string, string> Labels { get; set; } = new(StringComparer.Ordinal);
}

public sealed class AppPlanArtifact
{
    public string Arch { get; set; } = string.Empty;

    public string Url { get; set; } = string.Empty;

    public string Sha256 { get; set; } = string.Empty;
}

public sealed class AppPlanProcessFile
{
    public string Path { get; set; } = string.Empty;

    public string Content { get; set; } = string.Empty;

    /// <summary>八进制权限。</summary>
    public int Mode { get; set; } = 0x1A4;
}

public sealed class AppPlanContainer
{
    public string Name { get; set; } = string.Empty;

    /// <summary>部署网络内的稳定别名（manifest 容器名），用于同包容器互相解析。</summary>
    public string Alias { get; set; } = string.Empty;

    /// <summary>节点共享应用网络上的稳定别名，用于跨应用连接（部署名-容器名）。</summary>
    public string SharedAlias { get; set; } = string.Empty;

    public string Image { get; set; } = string.Empty;

    public AppPlanRegistry? Registry { get; set; }

    public List<string> Command { get; set; } = [];

    public List<string> Args { get; set; } = [];

    public Dictionary<string, string> Env { get; set; } = new(StringComparer.Ordinal);

    public List<AppPlanPort> Ports { get; set; } = [];

    public List<AppPlanMount> Mounts { get; set; } = [];

    public List<AppPlanBind> Binds { get; set; } = [];

    public List<AppPlanFile> Files { get; set; } = [];

    public AppPlanResources? Resources { get; set; }

    public long? PidsLimit { get; set; }

    public string? LogMaxSize { get; set; }

    public string? LogMaxFile { get; set; }

    public string? RestartPolicy { get; set; }

    public string? NetworkMode { get; set; }

    /// <summary>除部署网络和 cardo-apps 外，附加的已有网络名。</summary>
    public List<string> Networks { get; set; } = [];

    /// <summary>写入容器 /etc/hosts 的额外主机，格式 host:address。</summary>
    public List<string> ExtraHosts { get; set; } = [];

    public long? ShmSizeBytes { get; set; }

    public List<AppPlanUlimit> Ulimits { get; set; } = [];

    public bool ReadOnlyRootfs { get; set; }

    public List<string> PostStart { get; set; } = [];

    public List<string> PreStop { get; set; } = [];

    public AppPlanHealthCheck? HealthCheck { get; set; }

    public Dictionary<string, string> Labels { get; set; } = new(StringComparer.Ordinal);
}

public sealed class AppPlanRegistry
{
    public string? Server { get; set; }

    public string? Username { get; set; }

    public string? Password { get; set; }
}

public sealed class AppPlanBind
{
    public string Source { get; set; } = string.Empty;

    public string ContainerPath { get; set; } = string.Empty;

    public bool ReadOnly { get; set; }
}

public sealed class AppPlanUlimit
{
    public string Name { get; set; } = string.Empty;

    public long Soft { get; set; }

    public long Hard { get; set; }
}

public sealed class AppPlanPort
{
    public string Name { get; set; } = string.Empty;

    public int ContainerPort { get; set; }

    public int HostPort { get; set; }

    public string? HostIp { get; set; }

    public string Protocol { get; set; } = "tcp";
}

public sealed class AppPlanMount
{
    /// <summary>命名卷名；由控制面按部署生成，跨修订稳定。</summary>
    public string Volume { get; set; } = string.Empty;

    public string ContainerPath { get; set; } = string.Empty;

    public bool ReadOnly { get; set; }
}

public sealed class AppPlanFile
{
    public string ContainerPath { get; set; } = string.Empty;

    public string Content { get; set; } = string.Empty;

    /// <summary>八进制权限。</summary>
    public int Mode { get; set; } = 0x1A4;

    /// <summary>写权限挂载；网关代理需要改写 config.yaml 时启用。</summary>
    public bool Writable { get; set; }
}

public sealed class AppPlanResources
{
    public double? Cpus { get; set; }

    public long? MemoryBytes { get; set; }
}

public sealed class AppPlanHealthCheck
{
    /// <summary>command / http / tcp。</summary>
    public string Type { get; set; } = "command";

    public List<string> Command { get; set; } = [];

    public string? Url { get; set; }

    public int? Port { get; set; }

    public int IntervalSeconds { get; set; } = 10;

    public int TimeoutSeconds { get; set; } = 3;

    public int Retries { get; set; } = 3;

    public int StartPeriodSeconds { get; set; }
}

public sealed class AppPlanHooks
{
    public List<string> PostStart { get; set; } = [];

    public List<string> PreStop { get; set; } = [];
}

public sealed record AppPortAssignment(
    string ContainerName,
    string PortName,
    int ContainerPort,
    string Protocol,
    int HostPort,
    string? HostIp = null);
