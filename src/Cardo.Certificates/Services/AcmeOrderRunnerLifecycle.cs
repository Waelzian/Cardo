using Cardo.Certificates.Models;
using Cardo.Certificates.Security.Dns;
using Cardo.Data;
using Cardo.Data.Entities;
using Cardo.Shared.Abstractions;
using Certes;
using Certes.Acme;
using Certes.Acme.Resource;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Cardo.Certificates.Services;

public sealed partial class AcmeOrderRunner
{
    public async Task FinalizeAsync(
        CertificateOrder order,
        IOrderContext orderContext,
        IKey certKey,
        CancellationToken cancellationToken)
    {
        var resource = await orderContext.Resource();

        if (resource.Status == OrderStatus.Invalid)
        {
            throw BusinessErrorException.Conflict(
                "acme_order_invalid",
                resource.Error?.ToString() ?? "ACME 订单失败。");
        }

        if (resource.Status == OrderStatus.Pending)
        {
            var deadline = clock.UtcNow.AddMinutes(1);

            while (resource.Status == OrderStatus.Pending && clock.UtcNow < deadline)
            {
                await Task.Delay(TimeSpan.FromSeconds(3), cancellationToken);
                resource = await orderContext.Resource();
            }

            if (resource.Status == OrderStatus.Pending)
            {
                throw BusinessErrorException.Conflict(
                    "acme_order_not_ready",
                    "ACME 订单尚未就绪。");
            }
        }

        if (resource.Status == OrderStatus.Valid)
        {
            order.Status = CertificateOrderStatuses.Valid;
            order.Stage = CertificateOrderStages.Downloading;
            await PersistAsync(order, null, order.Stage, cancellationToken);
            return;
        }

        if (resource.Status == OrderStatus.Ready)
        {
            var csr = await orderContext.CreateCsr(certKey);

            try
            {
                await orderContext.Finalize(csr.Generate());
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                var current = await orderContext.Resource();

                if (current.Status is not (OrderStatus.Processing or OrderStatus.Valid))
                {
                    throw;
                }
            }

            order.Status = CertificateOrderStatuses.Processing;
            order.Stage = CertificateOrderStages.Finalized;
            await PersistAsync(order, null, order.Stage, cancellationToken);
        }

        await WaitForOrderAsync(orderContext, cancellationToken);

        order.Status = CertificateOrderStatuses.Valid;
        order.Stage = CertificateOrderStages.Downloading;
        await PersistAsync(order, null, order.Stage, cancellationToken);
    }

    public async Task<string> DownloadAsync(
        CertificateOrder order,
        IOrderContext orderContext,
        IKey certKey,
        CancellationToken cancellationToken)
    {
        var chain = await orderContext.Download();
        var fullPem = chain.ToPem(certKey);

        order.Status = CertificateOrderStatuses.Valid;
        order.Stage = CertificateOrderStages.Downloading;
        await PersistAsync(order, null, order.Stage, cancellationToken);

        return fullPem;
    }

    private async Task WaitForAuthorizationAsync(
        IChallengeContext challenge,
        CancellationToken cancellationToken)
    {
        var deadline = clock.UtcNow.AddMinutes(2);

        while (clock.UtcNow < deadline)
        {
            var resource = await challenge.Resource();

            if (resource.Status == ChallengeStatus.Valid)
            {
                return;
            }

            if (resource.Status == ChallengeStatus.Invalid)
            {
                throw BusinessErrorException.Conflict(
                    "acme_challenge_invalid",
                    resource.Error?.ToString() ?? "ACME 挑战校验失败。");
            }

            await Task.Delay(TimeSpan.FromSeconds(3), cancellationToken);
        }

        throw BusinessErrorException.Conflict("acme_challenge_timeout", "ACME 挑战校验超时。");
    }

    private async Task WaitForOrderAsync(
        IOrderContext order,
        CancellationToken cancellationToken)
    {
        var deadline = clock.UtcNow.AddMinutes(3);

        while (clock.UtcNow < deadline)
        {
            var resource = await order.Resource();

            if (resource.Status == OrderStatus.Valid)
            {
                return;
            }

            if (resource.Status == OrderStatus.Invalid)
            {
                throw BusinessErrorException.Conflict(
                    "acme_order_invalid",
                    resource.Error?.ToString() ?? "ACME 订单失败。");
            }

            await Task.Delay(TimeSpan.FromSeconds(3), cancellationToken);
        }

        throw BusinessErrorException.Conflict("acme_order_timeout", "ACME 订单处理超时。");
    }
}
