using Cardo.Data;
using Cardo.Data.Entities;
using Cardo.Observability.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Options;

namespace Cardo.Observability.Alerts;

/// <summary>告警候选：由评估器统一 upsert 到 platform.observability_alerts。</summary>
public sealed record PlatformAlertCandidate(
    string Kind,
    string SubjectType,
    string SubjectId,
    string? SubjectName,
    string Severity,
    string Summary,
    System.Text.Json.Nodes.JsonObject Detail);

/// <summary>从低基数 rollup 与状态表生成候选；只读，不写告警事件。</summary>
public sealed class PlatformAlertCandidateCollector(
    AgentOfflineReader agentOffline,
    GatewayAuthAlertCandidates gatewayAuth,
    IConfiguration configuration,
    IOptions<PlatformAlertOptions> options)
{
    private readonly PlatformAlertOptions _options = options.Value;

    public async Task<(
        List<PlatformAlertCandidate> Candidates,
        HashSet<string> EvaluatedKinds,
        HashSet<string> UnavailableKeys)>
        CollectAsync(CardoDbContext db, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var (gatewayCandidates, gatewayKinds, gatewayUnavailable) =
            await gatewayAuth.CollectAsync(db, now, cancellationToken);
        var candidates = new List<PlatformAlertCandidate>(gatewayCandidates);
        var evaluatedKinds = new HashSet<string>(gatewayKinds, StringComparer.Ordinal);
        var unavailableKeys = new HashSet<string>(gatewayUnavailable, StringComparer.Ordinal);

        await AddDriftAsync(db, now, candidates, evaluatedKinds, cancellationToken);
        await AddOfflineAsync(db, now, candidates, evaluatedKinds, cancellationToken);
        await AddCertificatesAsync(db, now, candidates, evaluatedKinds, cancellationToken);
        await AddAgentsAsync(candidates, evaluatedKinds, cancellationToken);

        return (candidates, evaluatedKinds, unavailableKeys);
    }

    private async Task AddDriftAsync(
        CardoDbContext db,
        DateTimeOffset now,
        List<PlatformAlertCandidate> candidates,
        HashSet<string> evaluatedKinds,
        CancellationToken cancellationToken)
    {
        evaluatedKinds.Add(PlatformAlertKinds.GatewayDriftOpen);

        var cutoff = now.AddMinutes(-_options.DriftOpenMinutes);
        var drifts = await db.DriftReports
            .AsNoTracking()
            .Where(x => x.Status == DriftReportStatuses.Open && x.DetectedAt <= cutoff)
            .ToListAsync(cancellationToken);

        if (drifts.Count == 0)
        {
            return;
        }

        var deploymentIds = drifts.Select(x => x.DeploymentId).Distinct().ToList();
        var deployments = await db.GatewayDeployments
            .AsNoTracking()
            .Where(x => deploymentIds.Contains(x.Id) && x.DeletedAt == null)
            .Select(x => new { x.Id, x.Name })
            .ToListAsync(cancellationToken);
        var names = deployments.ToDictionary(x => x.Id, x => x.Name);

        foreach (var drift in drifts)
        {
            if (!names.TryGetValue(drift.DeploymentId, out var name))
            {
                continue;
            }

            candidates.Add(new PlatformAlertCandidate(
                PlatformAlertKinds.GatewayDriftOpen,
                "gateway",
                drift.DeploymentId.ToString(),
                name,
                PlatformAlertSeverities.Warning,
                $"网关 {name} 漂移未收敛（{drift.DetectedAt:u}）",
                AlertCandidateDetail.From(new
                {
                    deployment_id = drift.DeploymentId,
                    drift_report_id = drift.Id,
                    detected_at = drift.DetectedAt,
                    summary = drift.Summary,
                    query = "source=operations&action=gateway.drift",
                })));
        }
    }

    private async Task AddOfflineAsync(
        CardoDbContext db,
        DateTimeOffset now,
        List<PlatformAlertCandidate> candidates,
        HashSet<string> evaluatedKinds,
        CancellationToken cancellationToken)
    {
        evaluatedKinds.Add(PlatformAlertKinds.GatewayOffline);

        var cutoff = now.AddMinutes(-_options.GatewayOfflineMinutes);
        var offline = await db.GatewayDeployments
            .AsNoTracking()
            .Where(x => x.DeletedAt == null
                        && x.LastHealthStatus != DeploymentHealthStatuses.Healthy
                        && x.LastHealthChangedAt != null
                        && x.LastHealthChangedAt <= cutoff)
            .Select(x => new { x.Id, x.Name, x.LastHealthStatus, x.LastHealthAt, x.LastHealthError })
            .ToListAsync(cancellationToken);

        foreach (var gateway in offline)
        {
            candidates.Add(new PlatformAlertCandidate(
                PlatformAlertKinds.GatewayOffline,
                "gateway",
                gateway.Id.ToString(),
                gateway.Name,
                PlatformAlertSeverities.Critical,
                $"网关 {gateway.Name} 健康状态为 {gateway.LastHealthStatus}",
                AlertCandidateDetail.From(new
                {
                    deployment_id = gateway.Id,
                    health = gateway.LastHealthStatus,
                    checked_at = gateway.LastHealthAt,
                    error = gateway.LastHealthError,
                    query = "source=operations&action=gateway.deployment",
                })));
        }
    }

    private async Task AddCertificatesAsync(
        CardoDbContext db,
        DateTimeOffset now,
        List<PlatformAlertCandidate> candidates,
        HashSet<string> evaluatedKinds,
        CancellationToken cancellationToken)
    {
        evaluatedKinds.Add(PlatformAlertKinds.CertificateExpiring);

        var certificates = await db.Certificates
            .AsNoTracking()
            .Include(x => x.AcmeIssuer)
            .ToListAsync(cancellationToken);

        foreach (var certificate in certificates)
        {
            if (CertificateAlertRules.Evaluate(certificate, now) is not { } evaluation)
            {
                continue;
            }

            candidates.Add(new PlatformAlertCandidate(
                PlatformAlertKinds.CertificateExpiring,
                "certificate",
                certificate.Id.ToString(),
                certificate.Name,
                evaluation.Severity,
                $"证书 {certificate.Name} 状态 {evaluation.Status}（到期 {certificate.ExpiresAt:u}）",
                AlertCandidateDetail.From(new
                {
                    certificate_id = certificate.Id,
                    status = evaluation.Status,
                    expires_at = certificate.ExpiresAt,
                    last_error = certificate.LastError,
                    query = "source=operations&action=certificate",
                })));
        }

        await AddCertificateBindingFailuresAsync(db, candidates, evaluatedKinds, cancellationToken);
    }

    private static async Task AddCertificateBindingFailuresAsync(
        CardoDbContext db,
        List<PlatformAlertCandidate> candidates,
        HashSet<string> evaluatedKinds,
        CancellationToken cancellationToken)
    {
        evaluatedKinds.Add(PlatformAlertKinds.CertificateBindingFailed);

        var bindings = await db.GatewayCertificateBindings
            .AsNoTracking()
            .Include(x => x.Deployment)
            .Where(x => (x.Status == CertificateBindingStatuses.Failed
                         || x.Status == CertificateBindingStatuses.Blocked)
                        && x.Deployment != null
                        && x.Deployment.DeletedAt == null)
            .ToListAsync(cancellationToken);

        foreach (var binding in bindings)
        {
            candidates.Add(new PlatformAlertCandidate(
                PlatformAlertKinds.CertificateBindingFailed,
                "certificate_binding",
                binding.Id.ToString(),
                binding.Name,
                PlatformAlertSeverities.Warning,
                $"证书绑定 {binding.Deployment!.Name} / {binding.Name} 推送状态 {binding.Status}。",
                AlertCandidateDetail.From(new
                {
                    binding_id = binding.Id,
                    certificate_id = binding.CertificateId,
                    deployment_id = binding.DeploymentId,
                    status = binding.Status,
                    last_error = binding.LastError,
                    query = "source=operations&action=gateway.certificate_binding",
                })));
        }
    }

    private async Task AddAgentsAsync(
        List<PlatformAlertCandidate> candidates,
        HashSet<string> evaluatedKinds,
        CancellationToken cancellationToken)
    {
        evaluatedKinds.Add(PlatformAlertKinds.AgentOffline);

        var offlineSeconds = configuration.GetValue<int?>("Server:Agents:OfflineAfterSeconds") ?? 45;
        var agents = await agentOffline.ListAsync(offlineSeconds, cancellationToken);

        foreach (var agent in agents)
        {
            candidates.Add(new PlatformAlertCandidate(
                PlatformAlertKinds.AgentOffline,
                "server",
                agent.ServerId.ToString(),
                agent.Name,
                PlatformAlertSeverities.Warning,
                $"节点 {agent.Name} Agent 已离线（最后心跳 {agent.LastHeartbeatAt:u}）",
                AlertCandidateDetail.From(new
                {
                    server_id = agent.ServerId,
                    last_heartbeat_at = agent.LastHeartbeatAt,
                    query = "source=operations&action=server",
                })));
        }
    }
}
