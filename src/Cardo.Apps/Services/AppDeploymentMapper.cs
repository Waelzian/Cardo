using System.Text.Json;
using Cardo.Apps.Contracts;
using Cardo.Apps.Infrastructure;
using Cardo.Data.Entities;

namespace Cardo.Apps.Services;

/// <summary>应用部署 DTO 映射；不返回计划模板、密文或密钥值。</summary>
public static class AppDeploymentMapper
{
    public static AppDeploymentSummary ToSummary(
        AppDeployment deployment,
        AppPackage package,
        ServerNode node,
        string? packageVersion,
        int? targetRevisionNumber,
        int? appliedRevisionNumber,
        IReadOnlyList<AppDeploymentPort> ports,
        IReadOnlyDictionary<(string ContainerName, string PortName), string?>? hostIps = null)
        => new(
            deployment.Id,
            deployment.Name,
            package.Id,
            package.Slug,
            package.Name,
            package.System,
            packageVersion ?? "-",
            node.Id,
            node.Name,
            deployment.PlacementMode,
            AppPlacementService.ReadStringArray(deployment.PlacementTags),
            deployment.Status,
            deployment.Health,
            targetRevisionNumber,
            appliedRevisionNumber,
            ports.Select(x => new AppDeploymentPortSummary(
                    x.ContainerName,
                    x.PortName,
                    x.Protocol,
                    x.HostPort,
                    x.ContainerPort,
                    hostIps?.GetValueOrDefault((x.ContainerName, x.PortName))))
                .ToList(),
            deployment.LastCheckedAt,
            deployment.CreatedAt,
            deployment.UpdatedAt);

    public static AppDeploymentRevisionSummary ToRevision(
        AppDeploymentRevision revision,
        string packageVersion)
        => new(
            revision.Id,
            revision.Number,
            packageVersion,
            revision.Reason,
            revision.SourceRevisionId,
            revision.ContentHash,
            revision.CreatedByName,
            revision.CreatedAt);

    public static AppDeploymentOperationSummary ToOperation(
        AppDeploymentOperation operation,
        IReadOnlyList<AppDeploymentStep> steps)
        => new(
            operation.Id,
            operation.RevisionId,
            operation.Action,
            operation.Status,
            operation.RequestedByName,
            operation.ApprovedByName,
            operation.ApprovedAt,
            operation.ExpiresAt,
            operation.Error,
            operation.CreatedAt,
            operation.StartedAt,
            operation.CompletedAt,
            steps.OrderBy(x => x.Sequence)
                .Select(x => new AppDeploymentStepSummary(
                    x.Sequence,
                    x.Phase,
                    x.Status,
                    x.Message,
                    x.StartedAt,
                    x.CompletedAt))
                .ToList());

    public static AppCheckResponse? ParseCheck(string? json)
    {
        if (string.IsNullOrWhiteSpace(json))
        {
            return null;
        }

        try
        {
            return JsonSerializer.Deserialize<AppCheckResponse>(
                json,
                AppPackageManifestParser.JsonOptions);
        }
        catch (JsonException)
        {
            return null;
        }
    }

    public static string SerializeCheck(AppCheckResponse response)
        => JsonSerializer.Serialize(response, AppPackageManifestParser.JsonOptions);
}
