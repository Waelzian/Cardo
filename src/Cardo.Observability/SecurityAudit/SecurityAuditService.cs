using System.Diagnostics;
using System.Globalization;
using System.Text;
using System.Text.Json;
using Cardo.Observability.Contracts;
using Cardo.Observability.GatewayLogs;
using Cardo.Observability.Infrastructure;
using Cardo.Platform;
using Cardo.Platform.Observability;
using Cardo.Shared.Abstractions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Cardo.Observability.SecurityAudit;

/// <summary>
/// 联邦审计聚合：鉴权、查询归一化、源适配器分发、查询审计与降级。
/// 不做 ETL、不集中写入、不跨源 JOIN。
/// </summary>
public sealed partial class SecurityAuditService(
    OperationsAuditAdapter operations,
    IIdentityAuditSource identity,
    ClickHouseLogStore gateway,
    AuditEventWriter audit,
    CardoMetrics metrics,
    IOptions<SecurityAuditOptions> options,
    ILogger<SecurityAuditService> logger)
{
    private readonly SecurityAuditOptions _options = options.Value;

    public async Task<SecurityAuditPage> QueryAsync(
        SecurityAuditQuery query,
        AuditActor actor,
        CancellationToken cancellationToken)
    {
        var normalized = SecurityAuditQuerySupport.Normalize(query, _options);
        var started = Stopwatch.GetTimestamp();

        try
        {
            var page = await QueryCoreAsync(normalized, cancellationToken);
            await TryWriteQueryAuditAsync(
                normalized,
                actor,
                page.Items.Count,
                Stopwatch.GetElapsedTime(started),
                "success",
                cancellationToken);
            metrics.Increment(
                "cardo_security_audit_queries_total",
                "Security audit queries by source and result",
                ("source", normalized.Source),
                ("result", "success"));
            return page;
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex)
        {
            // 源库与审计库可能是同一个实例；审计写入失败不能掩盖原始错误。
            await TryWriteQueryAuditAsync(
                normalized,
                actor,
                0,
                Stopwatch.GetElapsedTime(started),
                "failure",
                cancellationToken);
            metrics.Increment(
                "cardo_security_audit_queries_total",
                "Security audit queries by source and result",
                ("source", normalized.Source),
                ("result", "failure"));

            if (ex is BusinessErrorException)
            {
                throw;
            }

            throw new BusinessErrorException(
                503,
                $"{normalized.Source}_unavailable",
                "审计来源暂不可用。");
        }
    }

    public async Task<SecurityAuditSourcesResponse> GetSourcesAsync(CancellationToken cancellationToken)
    {
        var operationsStatus = ProbeAsync(
            SecurityAuditSources.Operations,
            SecurityAuditCoverage.Complete,
            () => operations.ProbeAsync(cancellationToken),
            cancellationToken);
        var identityStatus = ProbeAsync(
            SecurityAuditSources.Identity,
            SecurityAuditCoverage.Complete,
            () => ProbeIdentityAsync(cancellationToken),
            cancellationToken);
        var gatewayStatus = ProbeAsync(
            SecurityAuditSources.Gateway,
            SecurityAuditCoverage.Sampled,
            () => gateway.ProbeAsync(cancellationToken),
            cancellationToken);

        await Task.WhenAll(operationsStatus, identityStatus, gatewayStatus);

        return new SecurityAuditSourcesResponse(
            [operationsStatus.Result, identityStatus.Result, gatewayStatus.Result]);
    }

    private async Task<SecurityAuditSourceStatus> ProbeAsync(
        string source,
        string coverage,
        Func<Task<SecurityAuditSourceStatus>> probe,
        CancellationToken cancellationToken)
    {
        try
        {
            return await probe();
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "探测审计来源 {Source} 失败。", source);

            return new SecurityAuditSourceStatus(
                source,
                false,
                coverage,
                _options.OperationsRetentionDays,
                "probe_failed");
        }
    }

}
