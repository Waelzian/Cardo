using Cardo.Data;
using Cardo.Data.Entities;
using Cardo.GatewayControl.Contracts;
using Cardo.GatewayControl.Infrastructure;
using Cardo.Shared.Abstractions;
using Microsoft.EntityFrameworkCore;

namespace Cardo.GatewayControl.Services;

/// <summary>
/// 证书引用与覆盖分析：服务端证书看接入规则的 Host/SNI，客户端证书看上游引用；
/// 删除与修改 SNI 共用同一套阻断口径。
/// </summary>
public sealed class CertificateUsageService(CardoDbContext db)
{
    public const string BlockerIssuanceInProgress = "issuance_in_progress";
    public const string BlockerUpstreamReference = "upstream_reference";
    public const string BlockerRouteCoverageMissing = "route_coverage_missing";

    public async Task<CertificateUsageResponse> AnalyzeAsync(
        Guid certificateId,
        CancellationToken cancellationToken)
    {
        var certificate = await db.GatewayCertificates
            .AsNoTracking()
            .FirstOrDefaultAsync(x => x.Id == certificateId, cancellationToken)
            ?? throw BusinessErrorException.NotFound("证书");

        return await AnalyzeAsync(certificate, certificate.Snis, certificate.Usage, cancellationToken);
    }

    public async Task<CertificateUsageResponse> AnalyzeAsync(
        GatewayCertificate certificate,
        IReadOnlyList<string> proposedSnis,
        string proposedUsage,
        CancellationToken cancellationToken)
    {
        var currentSnis = certificate.Snis
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();

        var now = DateTimeOffset.UtcNow;
        var otherCertificates = await db.GatewayCertificates
            .Where(x => x.DeploymentId == certificate.DeploymentId
                        && x.Id != certificate.Id
                        && x.Usage == CertificateUsages.Server)
            .ToListAsync(cancellationToken);

        // 只有已进入数据面且未过期的证书才能作为覆盖依据。
        var otherSnis = otherCertificates
            .Where(x => CertificateLifecycle.IsCoverageEligible(x, now))
            .Select(x => x.Snis)
            .ToList();

        var coverage = proposedUsage == CertificateUsages.Server
            ? proposedSnis.Concat(otherSnis.SelectMany(x => x)).ToList()
            : otherSnis.SelectMany(x => x).ToList();

        // 删除或改 SNI 后不再被任何证书覆盖的 SNI；无 Host 规则按此判断是否失去覆盖。
        var uncoveredSnis = currentSnis
            .Where(sni => !coverage.Any(candidate => CertificateCoverage.Covers(candidate, sni)))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();

        var routeRows = await db.GatewayRoutes
            .Where(x => x.DeploymentId == certificate.DeploymentId && x.Kind == RouteKinds.Http)
            .Select(x => new
            {
                x.Id,
                x.Name,
                ApplicationName = x.Application != null ? x.Application.Name : string.Empty,
                x.Hosts,
            })
            .ToListAsync(cancellationToken);

        var affected = new List<CertificateUsageReference>();

        if (certificate.Usage == CertificateUsages.Server && currentSnis.Count > 0)
        {
            foreach (var route in routeRows)
            {
                var losing = route.Hosts.Count == 0
                    ? uncoveredSnis
                    : route.Hosts
                        .Where(host => currentSnis.Any(sni => CertificateCoverage.Intersects(sni, host))
                                       && !coverage.Any(sni => CertificateCoverage.Covers(sni, host)))
                        .Distinct(StringComparer.OrdinalIgnoreCase)
                        .ToList();

                if (losing.Count > 0)
                {
                    affected.Add(new CertificateUsageReference(
                        route.Id,
                        route.Name,
                        route.ApplicationName,
                        losing));
                }
            }
        }

        var upstreamRows = await db.GatewayUpstreamClusters
            .Where(x => x.TlsClientCertId == certificate.Id)
            .Select(x => new { x.Id, x.Name })
            .ToListAsync(cancellationToken);

        var upstreams = upstreamRows
            .Select(x => new CertificateUsageReference(x.Id, x.Name, null, []))
            .ToList();

        var orderActive = await db.CertificateOrders.AnyAsync(
            x => x.CertificateId == certificate.Id
                 && (x.Status == CertificateOrderStatuses.Pending
                     || x.Status == CertificateOrderStatuses.Ready
                     || x.Status == CertificateOrderStatuses.Processing
                     || x.Status == CertificateOrderStatuses.Valid),
            cancellationToken);

        var issuanceInProgress = CertificateLifecycle.IsIssuanceInProgress(certificate.Status) || orderActive;

        var blockers = new List<string>();

        if (issuanceInProgress)
        {
            blockers.Add(BlockerIssuanceInProgress);
        }

        if (upstreams.Count > 0)
        {
            blockers.Add(BlockerUpstreamReference);
        }

        if (affected.Count > 0)
        {
            blockers.Add(BlockerRouteCoverageMissing);
        }

        var warnings = BuildWarnings(certificate, currentSnis, uncoveredSnis, routeRows.Select(x => x.Hosts), affected);

        return new CertificateUsageResponse(
            certificate.Id,
            issuanceInProgress,
            certificate.Source == CertificateSources.Acme && certificate.AutoRenew,
            upstreams,
            affected,
            uncoveredSnis,
            blockers,
            warnings);
    }

    /// <summary>删除前检查：以删除后的覆盖集合重新计算，有阻断项则拒绝。</summary>
    public async Task EnsureDeleteAllowedAsync(
        GatewayCertificate certificate,
        CancellationToken cancellationToken)
    {
        var usage = await AnalyzeAsync(certificate, [], CertificateUsages.Client, cancellationToken);

        if (usage.Blockers.Count > 0)
        {
            throw BusinessErrorException.Conflict("certificate_in_use", Describe(usage));
        }
    }

    /// <summary>修改 SNI 或用途前检查：接入规则失去覆盖且无其他证书接手则拒绝。</summary>
    public async Task EnsureUpdateAllowedAsync(
        GatewayCertificate certificate,
        IReadOnlyList<string> proposedSnis,
        string proposedUsage,
        CancellationToken cancellationToken)
    {
        var snisChanged = !certificate.Snis
            .SequenceEqual(proposedSnis, StringComparer.OrdinalIgnoreCase);

        if (certificate.Usage == proposedUsage && !snisChanged)
        {
            return;
        }

        if (certificate.Usage != CertificateUsages.Server
            && proposedUsage != CertificateUsages.Server)
        {
            return;
        }

        var usage = await AnalyzeAsync(certificate, proposedSnis, proposedUsage, cancellationToken);

        if (usage.Blockers.Contains(BlockerRouteCoverageMissing))
        {
            throw BusinessErrorException.Conflict("certificate_coverage_missing", Describe(usage));
        }
    }

    public static string Describe(CertificateUsageResponse usage)
    {
        var parts = new List<string>();

        if (usage.Blockers.Contains(BlockerIssuanceInProgress))
        {
            parts.Add("证书正在签发");
        }

        if (usage.Blockers.Contains(BlockerUpstreamReference))
        {
            parts.Add($"仍被上游集群引用：{string.Join('、', usage.Upstreams.Select(x => x.Name))}");
        }

        if (usage.Blockers.Contains(BlockerRouteCoverageMissing))
        {
            parts.Add($"接入规则将失去证书覆盖：{string.Join('、', usage.Routes.Select(x => x.Name))}");
        }

        return parts.Count == 0 ? "证书仍被引用。" : $"{string.Join("；", parts)}。";
    }

    private static IReadOnlyList<string> BuildWarnings(
        GatewayCertificate certificate,
        IReadOnlyList<string> currentSnis,
        IReadOnlyList<string> uncoveredSnis,
        IEnumerable<List<string>> routeHosts,
        IReadOnlyList<CertificateUsageReference> affected)
    {
        var warnings = new List<string>();

        if (certificate.Usage != CertificateUsages.Server || currentSnis.Count == 0)
        {
            return warnings;
        }

        var routes = routeHosts.ToList();
        var usedByRoutes = routes.Any(hosts => hosts.Count == 0
            || hosts.Any(host => currentSnis.Any(sni => CertificateCoverage.Intersects(sni, host))));

        if (!usedByRoutes)
        {
            warnings.Add("该证书绑定的域名没有对应接入规则。");
        }
        else if (affected.Count == 0)
        {
            warnings.Add("受影响接入规则已由其他证书覆盖。");
        }

        if (uncoveredSnis.Count > 0 && !usedByRoutes)
        {
            warnings.Add($"以下 SNI 将没有证书覆盖：{string.Join('、', uncoveredSnis)}。");
        }

        return warnings;
    }
}
