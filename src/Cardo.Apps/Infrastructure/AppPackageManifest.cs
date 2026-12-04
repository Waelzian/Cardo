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
}

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed class AppManifestSpec
{
    public List<AppManifestContainer> Containers { get; set; } = [];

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

    public List<string> Command { get; set; } = [];

    public List<string> Args { get; set; } = [];

    public List<AppManifestEnv> Env { get; set; } = [];

    public List<AppManifestPort> Ports { get; set; } = [];

    public List<AppManifestVolume> Volumes { get; set; } = [];

    public List<AppManifestFile> Files { get; set; } = [];

    public AppManifestResources? Resources { get; set; }

    public AppManifestHealthCheck? HealthCheck { get; set; }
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
    /// <summary>容器内绝对路径；由 Agent 写入受控目录后只读挂载。</summary>
    public string Path { get; set; } = string.Empty;

    public string Content { get; set; } = string.Empty;

    /// <summary>八进制权限，默认 0644。</summary>
    public int Mode { get; set; } = 0x1A4;
}

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed class AppManifestResources
{
    /// <summary>CPU 核数，例如 0.5。</summary>
    public double? Cpus { get; set; }

    public long? MemoryBytes { get; set; }
}

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed class AppManifestHealthCheck
{
    /// <summary>容器内执行的命令；等价于 Docker CMD。</summary>
    public List<string> Command { get; set; } = [];

    public int IntervalSeconds { get; set; } = 10;

    public int TimeoutSeconds { get; set; } = 3;

    public int Retries { get; set; } = 3;

    public int StartPeriodSeconds { get; set; }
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
