namespace Cardo.Data.Entities;

public static class AppPackageSources
{
    public const string Builtin = "builtin";
    public const string Uploaded = "uploaded";

    /// <summary>自由部署自动生成的包：不在商店列表展示，可「另存为应用商店包」转正。</summary>
    public const string Freeform = "freeform";

    public static bool IsValid(string value) => value is Builtin or Uploaded or Freeform;
}

/// <summary>
/// 应用商店的逻辑包。版本不可变，当前版本指针指向最高已发布 SemVer。
/// 包元数据可编辑，删除为软删除；仍被部署引用时由服务层拒绝删除。
/// </summary>
public sealed class AppPackage
{
    public Guid Id { get; set; }

    /// <summary>稳定标识，小写字母、数字与连字符；创建后不可修改。</summary>
    public string Slug { get; set; } = string.Empty;

    public string Name { get; set; } = string.Empty;

    public string? Description { get; set; }

    public string? IconUrl { get; set; }

    /// <summary>取值见 <see cref="AppPackageSources"/>。</summary>
    public string Source { get; set; } = AppPackageSources.Uploaded;

    /// <summary>系统应用：生命周期动作需要双人审批。</summary>
    public bool System { get; set; }

    public Guid? CurrentVersionId { get; set; }

    public DateTimeOffset CreatedAt { get; set; }

    public DateTimeOffset UpdatedAt { get; set; }

    public DateTimeOffset? DeletedAt { get; set; }

    public AppPackageVersion? CurrentVersion { get; set; }
}

/// <summary>
/// 不可变应用包版本。manifest 是完整规范化 JSON，签名覆盖整个 manifest；
/// 版本一旦发布不再修改，只能发布新版本或删除整包。
/// </summary>
public sealed class AppPackageVersion
{
    public Guid Id { get; set; }

    public Guid PackageId { get; set; }

    /// <summary>SemVer 字符串，同一包内唯一。</summary>
    public string Version { get; set; } = string.Empty;

    public string ManifestJson { get; set; } = "{}";

    public string ManifestSha256 { get; set; } = string.Empty;

    /// <summary>平台 ECDSA P-256 签名（base64），载荷前缀 cardo-app-package-v1。</summary>
    public string Signature { get; set; } = string.Empty;

    public string? ReleaseNotes { get; set; }

    public Guid? PublishedByUserId { get; set; }

    public string? PublishedByName { get; set; }

    public DateTimeOffset PublishedAt { get; set; }

    public AppPackage? Package { get; set; }
}
