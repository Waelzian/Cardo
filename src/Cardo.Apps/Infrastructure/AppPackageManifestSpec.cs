using System.Text.Json.Serialization;

namespace Cardo.Apps.Infrastructure;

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

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed class AppManifestPort
{
    public string Name { get; set; } = string.Empty;

    public int ContainerPort { get; set; }

    public string Protocol { get; set; } = "tcp";

    /// <summary>部署时可覆盖的默认 host 端口；不填则部署时必须显式指定。</summary>
    public int? DefaultHostPort { get; set; }

    /// <summary>默认宿主绑定地址（例如 127.0.0.1 或 0.0.0.0）；缺省由运行时按 0.0.0.0 绑定。</summary>
    public string? DefaultHostIp { get; set; }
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
