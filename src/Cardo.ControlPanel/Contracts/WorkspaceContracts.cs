namespace Cardo.ControlPanel.Contracts;

public sealed record ProjectSummary(
    Guid Id,
    string Slug,
    string Name,
    string? Description,
    bool IsDefault,
    DateTimeOffset CreatedAtUtc,
    DateTimeOffset UpdatedAtUtc,
    int EnvironmentCount);

public sealed record EnvironmentSummary(
    Guid Id,
    Guid ProjectId,
    string ProjectSlug,
    string ProjectName,
    string Slug,
    string Name,
    string Tier,
    string? Description,
    bool IsDefault,
    string EffectiveRole,
    bool RequireApprovalForDeploy,
    bool RequireMfaForRelease,
    DateTimeOffset CreatedAtUtc,
    DateTimeOffset UpdatedAtUtc);

public sealed record AccessibleEnvironmentsResponse(
    bool IsPlatformAdmin,
    IReadOnlyList<EnvironmentSummary> Environments);

public sealed record CreateProjectRequest(
    string Slug,
    string Name,
    string? Description);

public sealed record UpdateProjectRequest(
    string Name,
    string? Description);

public sealed record CreateEnvironmentRequest(
    string Slug,
    string Name,
    string Tier,
    string? Description,
    bool? RequireApprovalForDeploy = null,
    bool? RequireMfaForRelease = null);

public sealed record UpdateEnvironmentRequest(
    string Name,
    string Tier,
    string? Description,
    bool? RequireApprovalForDeploy = null,
    bool? RequireMfaForRelease = null);

public sealed record EnvironmentMemberSummary(
    Guid Id,
    Guid EnvironmentId,
    Guid UserId,
    string Role,
    DateTimeOffset CreatedAtUtc,
    DateTimeOffset UpdatedAtUtc);

public sealed record UpsertEnvironmentMemberRequest(
    Guid UserId,
    string Role);
