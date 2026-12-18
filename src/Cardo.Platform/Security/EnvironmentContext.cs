using Cardo.Shared;

namespace Cardo.Platform.Security;

/// <summary>当前请求的环境空间上下文；未经过中间件解析时默认指向 default 环境，避免后台任务中断。</summary>
public sealed class EnvironmentContext : IEnvironmentContext
{
    public Guid EnvironmentId { get; private set; } = WorkspaceDefaults.DefaultEnvironmentId;
    public Guid ProjectId { get; private set; } = WorkspaceDefaults.DefaultProjectId;
    public string ProjectSlug { get; private set; } = WorkspaceDefaults.DefaultProjectSlug;
    public string EnvironmentSlug { get; private set; } = WorkspaceDefaults.DefaultEnvironmentSlug;
    public string EnvironmentTier { get; private set; } = EnvironmentTiers.Production;
    public string? EffectiveRole { get; private set; }
    public bool IsPlatformAdmin { get; private set; }
    public bool IsResolved { get; private set; }
    public bool RequireApprovalForDeploy { get; private set; }
    public bool RequireMfaForRelease { get; private set; }

    public bool CanAdmin
        => IsPlatformAdmin
           || string.Equals(EffectiveRole, EnvironmentRoles.Admin, StringComparison.OrdinalIgnoreCase);

    public bool CanWrite
        => CanAdmin
           || string.Equals(EffectiveRole, EnvironmentRoles.Operator, StringComparison.OrdinalIgnoreCase);

    internal void SetResolved(
        Guid environmentId,
        Guid projectId,
        string projectSlug,
        string environmentSlug,
        string environmentTier,
        string? effectiveRole,
        bool isPlatformAdmin,
        bool requireApprovalForDeploy = false,
        bool requireMfaForRelease = false)
    {
        EnvironmentId = environmentId;
        ProjectId = projectId;
        ProjectSlug = projectSlug;
        EnvironmentSlug = environmentSlug;
        EnvironmentTier = environmentTier;
        EffectiveRole = effectiveRole;
        IsPlatformAdmin = isPlatformAdmin;
        RequireApprovalForDeploy = requireApprovalForDeploy;
        RequireMfaForRelease = requireMfaForRelease;
        IsResolved = true;
    }
}
