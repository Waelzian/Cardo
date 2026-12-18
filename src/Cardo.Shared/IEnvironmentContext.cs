namespace Cardo.Shared;

/// <summary>当前请求周期内解析出的项目与环境空间上下文。</summary>
public interface IEnvironmentContext
{
    Guid EnvironmentId { get; }
    Guid ProjectId { get; }
    string ProjectSlug { get; }
    string EnvironmentSlug { get; }
    string EnvironmentTier { get; }
    string? EffectiveRole { get; }
    bool IsPlatformAdmin { get; }
    bool IsResolved { get; }
    bool CanWrite { get; }
    bool CanAdmin { get; }
    bool RequireApprovalForDeploy { get; }
    bool RequireMfaForRelease { get; }
}
