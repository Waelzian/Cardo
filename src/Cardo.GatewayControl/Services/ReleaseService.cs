using System.Text.Json;
using System.Text.Json.Nodes;
using Cardo.Data;
using Cardo.Data.Entities;
using Cardo.GatewayControl.Apisix;
using Cardo.GatewayControl.Compilation;
using Cardo.GatewayControl.Contracts;
using Cardo.GatewayControl.Infrastructure;
using Cardo.Platform;
using Cardo.Shared;
using Cardo.Shared.Abstractions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Cardo.GatewayControl.Services;

/// <summary>
/// 发布编排：创建 queued 发布并冻结快照，由后台执行器异步 apply。
/// 本地校验失败不创建发布；远程预检失败保留快照并置 blocked。
/// </summary>
public sealed partial class ReleaseService(
    CardoDbContext db,
    DeploymentService deployments,
    GatewayCompilationService compilation,
    ChangesetService changesets,
    ApisixPrecheckService precheck,
    Security.GatewaySecretProtector protector,
    IEnvironmentContext envContext,
    IServiceScopeFactory scopeFactory,
    AuditEventWriter audit,
    IClock clock)
{
    private static readonly JsonSerializerOptions JsonWeb = new(JsonSerializerDefaults.Web);

    public async Task<PagedResponse<ReleaseSummary>> ListAsync(
        Guid deploymentId,
        PageQuery query,
        CancellationToken cancellationToken)
    {
        await deployments.FindAsync(deploymentId, cancellationToken);

        var source = db.GatewayReleases.Where(x => x.DeploymentId == deploymentId);
        if (envContext.IsResolved && !envContext.IsPlatformAdmin)
        {
            source = source.Where(x => x.ScopeEnvironmentId == envContext.EnvironmentId);
        }
        var total = await source.CountAsync(cancellationToken);
        var releases = await source
            .OrderByDescending(x => x.CreatedAt)
            .Skip((query.NormalizedPage - 1) * query.NormalizedPageSize)
            .Take(query.NormalizedPageSize)
            .ToListAsync(cancellationToken);

        return new PagedResponse<ReleaseSummary>(
            releases.Select(ToSummary).ToList(),
            total);
    }

    public async Task<ReleaseDetail> GetAsync(Guid id, CancellationToken cancellationToken)
    {
        var release = await db.GatewayReleases
                          .Include(x => x.Steps)
                          .FirstOrDefaultAsync(x => x.Id == id, cancellationToken)
                      ?? throw BusinessErrorException.NotFound("发布");

        await deployments.FindAsync(release.DeploymentId, cancellationToken);
        if (envContext.IsResolved
            && !envContext.IsPlatformAdmin
            && release.ScopeEnvironmentId != envContext.EnvironmentId)
        {
            throw BusinessErrorException.Forbidden("release_environment_forbidden", "无权查看其他环境的发布详情。");
        }

        return new ReleaseDetail(
            ToSummary(release),
            ParseObject(release.Diff),
            ParseObject(release.Validation),
            release.Steps
                .OrderBy(x => x.Sequence)
                .Select(ToStep)
                .ToList());
    }

    public async Task<PrecheckResponse> PrecheckAsync(Guid deploymentId, CancellationToken cancellationToken)
    {
        var deployment = await deployments.FindAsync(deploymentId, cancellationToken);
        var compiled = await compilation.CompileAsync(deploymentId, cancellationToken);
        var issues = compiled.Blocking
            .Select(x => new CompileIssueResponse(x.Code, x.Message, x.Kind, x.ResourceId, x.ResourceName))
            .ToList();

        if (issues.Count > 0)
        {
            return new PrecheckResponse(
                false,
                issues,
                compiled.Warnings,
                deployment.ApisixVersion,
                0,
                false,
                false,
                clock.UtcNow);
        }

        var remote = await precheck.CheckAsync(deployment, compiled.AllResources, cancellationToken);
        issues.AddRange(remote.Issues
            .Select(x => new CompileIssueResponse(x.Code, x.Message, x.Kind, x.ResourceId, x.ResourceName)));

        return new PrecheckResponse(
            issues.Count == 0,
            issues,
            [.. compiled.Warnings, .. remote.Warnings],
            remote.Version,
            remote.PluginCount,
            remote.AdminKeyValid,
            remote.ViewerKeyValid,
            clock.UtcNow);
    }
}
