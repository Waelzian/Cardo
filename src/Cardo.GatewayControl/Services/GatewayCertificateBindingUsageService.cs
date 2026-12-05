using Cardo.Certificates.Abstractions;
using Cardo.Data;
using Cardo.Data.Entities;
using Cardo.GatewayControl.Contracts;
using Cardo.GatewayControl.Infrastructure;
using Cardo.Shared.Abstractions;
using Microsoft.EntityFrameworkCore;

namespace Cardo.GatewayControl.Services;

/// <summary>
/// 证书绑定引用与覆盖分析：server 绑定看接入规则的 Host/SNI，client 绑定看上游引用；
/// 删除与修改 SNI 共用同一套阻断口径。
/// </summary>
public sealed class GatewayCertificateBindingUsageService(
    CardoDbContext db,
    ICertificateQuery certificates,
    IClock clock)
{
    public const string BlockerIssuanceInProgress = "issuance_in_progress";
    public const string BlockerUpstreamReference = "upstream_reference";
    public const string BlockerRouteCoverageMissing = "route_coverage_missing";

    public async Task<CertificateBindingUsageResponse> AnalyzeAsync(
        Guid bindingId,
        CancellationToken cancellationToken)
    {
        var binding = await db.GatewayCertificateBindings
            .AsNoTracking()
            .FirstOrDefaultAsync(x => x.Id == bindingId, cancellationToken)
            ?? throw BusinessErrorException.NotFound("证书绑定");

        return await AnalyzeAsync(binding, binding.Snis, binding.Usage, cancellationToken);
    }

    public async Task<CertificateBindingUsageResponse> AnalyzeAsync(
        GatewayCertificateBinding binding,
        IReadOnlyList<string> proposedSnis,
        string proposedUsage,
        CancellationToken cancellationToken)
    {
        var certificate = await certificates.FindAsync(binding.CertificateId, cancellationToken);
        var now = clock.UtcNow;

        var currentSnis = binding.Snis
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();

        var otherBindings = await db.GatewayCertificateBindings
            .AsNoTracking()
            .Where(x => x.DeploymentId == binding.DeploymentId
                        && x.Id != binding.Id
                        && x.Usage == CertificateUsages.Server)
            .ToListAsync(cancellationToken);

        var otherDescriptors = await certificates.FindManyAsync(
            otherBindings.Select(x => x.CertificateId).Distinct().ToList(),
            cancellationToken);

        var otherSnis = otherBindings
            .Where(x => otherDescriptors.TryGetValue(x.CertificateId, out var descriptor)
                        && IsCoverageEligible(descriptor, now))
            .Select(x => x.Snis)
            .ToList();

        var coverage = proposedUsage == CertificateUsages.Server
            ? proposedSnis.Concat(otherSnis.SelectMany(x => x)).ToList()
            : otherSnis.SelectMany(x => x).ToList();

        var uncoveredSnis = currentSnis
            .Where(sni => !coverage.Any(candidate => CertificateCoverage.Covers(candidate, sni)))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();

        var routeRows = await db.GatewayRoutes
            .Where(x => x.DeploymentId == binding.DeploymentId && x.Kind == RouteKinds.Http)
            .Select(x => new
            {
                x.Id,
                x.Name,
                ApplicationName = x.Application != null ? x.Application.Name : string.Empty,
                x.Hosts,
            })
            .ToListAsync(cancellationToken);

        var affected = new List<CertificateBindingUsageReference>();

        if (binding.Usage == CertificateUsages.Server && currentSnis.Count > 0)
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
                    affected.Add(new CertificateBindingUsageReference(
                        route.Id,
                        route.Name,
                        route.ApplicationName,
                        losing));
                }
            }
        }

        var upstreamRows = await db.GatewayUpstreamClusters
            .Where(x => x.TlsClientCertBindingId == binding.Id)
            .Select(x => new { x.Id, x.Name })
            .ToListAsync(cancellationToken);

        var upstreams = upstreamRows
            .Select(x => new CertificateBindingUsageReference(x.Id, x.Name, null, []))
            .ToList();

        var blockers = new List<string>();

        if (certificate?.IssuanceInProgress == true)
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

        var warnings = BuildWarnings(binding, currentSnis, uncoveredSnis, routeRows.Select(x => x.Hosts), affected);

        return new CertificateBindingUsageResponse(
            binding.Id,
            certificate?.IssuanceInProgress == true,
            certificate is { Source: CertificateSources.Acme, AutoRenew: true },
            upstreams,
            affected,
            uncoveredSnis,
            blockers,
            warnings);
    }

    public async Task EnsureDeleteAllowedAsync(
        GatewayCertificateBinding binding,
        CancellationToken cancellationToken)
    {
        var usage = await AnalyzeAsync(binding, [], CertificateUsages.Client, cancellationToken);

        if (usage.Blockers.Count > 0)
        {
            throw BusinessErrorException.Conflict("certificate_in_use", Describe(usage));
        }
    }

    public async Task EnsureUpdateAllowedAsync(
        GatewayCertificateBinding binding,
        IReadOnlyList<string> proposedSnis,
        string proposedUsage,
        CancellationToken cancellationToken)
    {
        var snisChanged = !binding.Snis
            .SequenceEqual(proposedSnis, StringComparer.OrdinalIgnoreCase);

        if (binding.Usage == proposedUsage && !snisChanged)
        {
            return;
        }

        if (binding.Usage != CertificateUsages.Server
            && proposedUsage != CertificateUsages.Server)
        {
            return;
        }

        var usage = await AnalyzeAsync(binding, proposedSnis, proposedUsage, cancellationToken);

        if (usage.Blockers.Contains(BlockerRouteCoverageMissing))
        {
            throw BusinessErrorException.Conflict("certificate_coverage_missing", Describe(usage));
        }
    }

    public static string Describe(CertificateBindingUsageResponse usage)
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

        return parts.Count == 0 ? "证书绑定仍被引用。" : $"{string.Join("；", parts)}。";
    }

    private static bool IsCoverageEligible(CertificateDescriptor descriptor, DateTimeOffset now)
        => descriptor.ExpiresAt is null || descriptor.ExpiresAt > now
            ? descriptor.Status is CertificateStatuses.Issued or CertificateStatuses.Expiring
            : false;

    private static IReadOnlyList<string> BuildWarnings(
        GatewayCertificateBinding binding,
        IReadOnlyList<string> currentSnis,
        IReadOnlyList<string> uncoveredSnis,
        IEnumerable<List<string>> routeHosts,
        IReadOnlyList<CertificateBindingUsageReference> affected)
    {
        var warnings = new List<string>();

        if (binding.Usage != CertificateUsages.Server || currentSnis.Count == 0)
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
