using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text.Json;
using Cardo.Certificates.Abstractions;
using Cardo.Certificates.Background;
using Cardo.Certificates.Infrastructure;
using Cardo.Certificates.Models;
using Cardo.Certificates.Security;
using Cardo.Data;
using Cardo.Data.Entities;
using Cardo.Platform;
using Cardo.Shared.Abstractions;
using Certes;
using Certes.Acme;
using Certes.Acme.Resource;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Npgsql;

namespace Cardo.Certificates.Services;

public sealed partial class AcmeCertificateService
{
    private async Task FailOrderAsync(
        Certificate certificate,
        CertificateOrder order,
        CertificateIssuer issuer,
        string error,
        bool recreate,
        CancellationToken cancellationToken)
    {
        await runner.CleanupAsync(order, issuer, cancellationToken);

        var now = clock.UtcNow;
        order.Status = CertificateOrderStatuses.Failed;
        order.Stage = CertificateOrderStages.Failed;
        order.LastError = Truncate(error);
        order.CompletedAt = now;
        order.CertificateKeyCiphertext = null;
        order.UpdatedAt = now;

        certificate.Status = certificate.Pairs == "[]"
            ? CertificateStatuses.Failed
            : CertificateStatuses.Issued;
        certificate.RenewalFailures++;
        certificate.LastError = Truncate(error);
        certificate.LastAttemptAt = now;
        certificate.UpdatedAt = now;

        await db.SaveChangesAsync(cancellationToken);
        await WriteAuditAsync("certificate.issue_failed", certificate, error, cancellationToken);

        if (!recreate || certificate.RenewalFailures > 5)
        {
            return;
        }

        issuanceQueue.EnqueueAfterCurrent(certificate.Id, renewal: order.Renewal);
    }

    private async Task FailCertificateAsync(
        Certificate certificate,
        string error,
        CancellationToken cancellationToken)
    {
        certificate.Status = certificate.Pairs == "[]"
            ? CertificateStatuses.Failed
            : CertificateStatuses.Issued;
        certificate.RenewalFailures++;
        certificate.LastError = Truncate(error);
        certificate.LastAttemptAt = clock.UtcNow;
        certificate.UpdatedAt = clock.UtcNow;
        await db.SaveChangesAsync(cancellationToken);
        await WriteAuditAsync("certificate.issue_failed", certificate, error, cancellationToken);
    }

    private async Task RecordTransientFailureAsync(
        Certificate certificate,
        CertificateOrder order,
        string error,
        CancellationToken cancellationToken)
    {
        if (!CertificateOrderStatuses.IsActive(order.Status))
        {
            logger.LogWarning(
                "ACME 订单 {OrderId} 已结束（{Status}），忽略后续异常：{Error}",
                order.Id,
                order.Status,
                error);
            return;
        }

        var now = clock.UtcNow;
        order.LastError = Truncate(error);
        order.LastPolledAt = now;
        order.UpdatedAt = now;

        certificate.Status = CertificateStatuses.Issuing;
        certificate.RenewalFailures++;
        certificate.LastError = Truncate(error);
        certificate.LastAttemptAt = now;
        certificate.UpdatedAt = now;

        await db.SaveChangesAsync(cancellationToken);
        await WriteAuditAsync("certificate.issue_failed", certificate, error, cancellationToken);
    }

    private static bool IsTerminal(Exception ex)
        => ex is BusinessErrorException business
           && business.Code is "acme_order_invalid"
               or "acme_order_url_missing"
               or "acme_account_missing"
               or "acme_authorization_invalid"
               or "acme_challenge_invalid"
               or "acme_order_key_missing"
               or "acme_domains_missing";

    private static bool ShouldRecreate(Exception ex)
        => ex is BusinessErrorException business
           && business.Code is "acme_order_invalid"
               or "acme_order_url_missing"
               or "acme_account_missing"
               or "acme_order_key_missing";

    private Task WriteAuditAsync(
        string action,
        Certificate certificate,
        string? error,
        CancellationToken cancellationToken)
        => audit.WriteAsync(
            action,
            null,
            "acme",
            "certificate",
            certificate.Id.ToString(),
            JsonSerializer.Serialize(new
            {
                domains = certificate.AcmeDomains,
                material_version = certificate.MaterialVersion,
                error,
            }),
            null,
            cancellationToken);

    private static string Truncate(string value)
        => value.Length <= 1000 ? value : value[..1000];

    /// <summary>
    /// 证书级数据库 advisory lock：连接保持到签发结束，跨进程互斥。
    /// 拿不到锁说明其他实例正在处理同一证书，本轮直接跳过。
    /// </summary>
    private sealed class IssuanceLease(NpgsqlConnection connection, long key) : IAsyncDisposable
    {
        public static async Task<IssuanceLease?> TryAcquireAsync(
            NpgsqlDataSource dataSource,
            Guid certificateId,
            CancellationToken cancellationToken)
        {
            var connection = await dataSource.OpenConnectionAsync(cancellationToken);

            try
            {
                var hash = SHA256.HashData(certificateId.ToByteArray());
                var key = BitConverter.ToInt64(hash, 0);

                await using var command = new NpgsqlCommand("SELECT pg_try_advisory_lock(@key)", connection);
                command.Parameters.AddWithValue("key", key);
                var acquired = await command.ExecuteScalarAsync(cancellationToken) is true;

                if (!acquired)
                {
                    await connection.DisposeAsync();
                    return null;
                }

                return new IssuanceLease(connection, key);
            }
            catch
            {
                await connection.DisposeAsync();
                throw;
            }
        }

        public async ValueTask DisposeAsync()
        {
            try
            {
                await using var command = new NpgsqlCommand("SELECT pg_advisory_unlock(@key)", connection);
                command.Parameters.AddWithValue("key", key);
                await command.ExecuteNonQueryAsync();
            }
            finally
            {
                await connection.DisposeAsync();
            }
        }
    }
}
