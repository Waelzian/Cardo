using Cardo.Certificates.Abstractions;
using Cardo.Data;
using Cardo.Data.Entities;
using Cardo.GatewayControl.Contracts;
using Cardo.GatewayControl.Infrastructure;
using Cardo.Platform;
using Cardo.Shared.Abstractions;
using Microsoft.EntityFrameworkCore;

namespace Cardo.GatewayControl.Services;

public sealed partial class GatewayCertificateBindingService
{
    public async Task<CertificateBindingUsageResponse> GetUsageAsync(
        Guid id,
        CancellationToken cancellationToken)
    {
        await FindAsync(id, cancellationToken);
        return await usage.AnalyzeAsync(id, cancellationToken);
    }

    internal async Task<GatewayCertificateBinding> FindAsync(
        Guid id,
        CancellationToken cancellationToken)
        => await db.GatewayCertificateBindings
               .FirstOrDefaultAsync(
                   x => x.Id == id && x.EnvironmentId == envContext.EnvironmentId,
                   cancellationToken)
           ?? throw BusinessErrorException.NotFound("证书绑定");

    private async Task TryPushAsync(
        GatewayCertificateBinding binding,
        CancellationToken cancellationToken)
    {
        try
        {
            await push.PushAsync(binding.Id, cancellationToken);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            binding.Status = CertificateBindingStatuses.Failed;
            binding.LastError = ex.Message.Length <= 1000 ? ex.Message : ex.Message[..1000];
            binding.UpdatedAt = clock.UtcNow;
            await db.SaveChangesAsync(cancellationToken);
        }
    }

    private async Task EnsureSnisAvailableAsync(
        Guid deploymentId,
        Guid? excludeId,
        IReadOnlyList<string> snis,
        CancellationToken cancellationToken)
    {
        if (snis.Count == 0)
        {
            return;
        }

        var others = await db.GatewayCertificateBindings
            .AsNoTracking()
            .Where(x => x.DeploymentId == deploymentId
                        && x.Usage == CertificateUsages.Server
                        && (excludeId == null || x.Id != excludeId))
            .Select(x => new { x.Id, x.EnvironmentId, x.Name, x.Snis })
            .ToListAsync(cancellationToken);

        foreach (var sni in snis)
        {
            var conflict = others.FirstOrDefault(x =>
                x.Snis.Any(existing => CertificateCoverage.Intersects(existing, sni)));

            if (conflict is not null)
            {
                var sameEnv = conflict.EnvironmentId == envContext.EnvironmentId;
                throw BusinessErrorException.Conflict(
                    "sni_conflict",
                    sameEnv
                        ? $"SNI {sni} 已被证书绑定 {conflict.Name} 使用；请编辑该绑定更换证书或域名，或先删除旧绑定。"
                        : $"SNI {sni} 已被当前物理网关上的其他环境占用，请更换域名或联系平台管理员。");
            }
        }
    }

    private async Task EnsureNameAvailableAsync(
        Guid deploymentId,
        Guid? excludeId,
        string name,
        CancellationToken cancellationToken)
    {
        var exists = await db.GatewayCertificateBindings.AnyAsync(
            x => x.DeploymentId == deploymentId
                 && x.EnvironmentId == envContext.EnvironmentId
                 && x.Name == name
                 && (excludeId == null || x.Id != excludeId),
            cancellationToken);

        if (exists)
        {
            throw BusinessErrorException.Conflict("duplicate_certificate_binding", "该部署下已存在同名证书绑定。");
        }
    }

    private CertificateBindingResponse ToResponse(
        GatewayCertificateBinding binding,
        CertificateDescriptor? certificate)
        => new(
            binding.Id,
            binding.DeploymentId,
            binding.CertificateId,
            certificate?.Name ?? binding.CertificateId.ToString(),
            certificate?.Source ?? CertificateSources.Manual,
            certificate?.Status ?? CertificateStatuses.Failed,
            certificate?.ExpiresAt,
            binding.Name,
            binding.Usage,
            binding.Snis,
            binding.SslProtocols,
            !string.IsNullOrWhiteSpace(binding.ClientCa),
            binding.ClientDepth,
            binding.MaterialVersion,
            binding.AppliedMaterialVersion,
            binding.Status,
            binding.SyncReleaseId,
            binding.LastError,
            binding.CreatedAt,
            binding.UpdatedAt,
            Cardo.Certificates.Infrastructure.CertificateRowVersion.Read(db, binding));

    private Task WriteAuditAsync(
        string action,
        Guid targetId,
        Actor actor,
        CancellationToken cancellationToken)
        => audit.WriteAsync(
            action,
            actor.Id,
            actor.Name,
            "gateway_certificate_binding",
            targetId.ToString(),
            null,
            actor.IpAddress,
            cancellationToken);
}
