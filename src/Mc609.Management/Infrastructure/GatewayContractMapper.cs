using Mc609.Gateway.Configuration;
using Mc609.Gateway.Models;
using Mc609.Management.Contracts;

namespace Mc609.Management.Infrastructure;

public static class GatewayContractMapper
{
    public static GatewayApplicationSummaryResponse ToResponse(GatewayApplicationSummary summary)
        => new(
            summary.Id,
            summary.Name,
            summary.DisplayName,
            summary.Enabled,
            summary.RouteCount,
            summary.BearerRouteCount,
            summary.SessionRouteCount,
            summary.PublicRouteCount,
            summary.UpdatedAt);

    public static GatewayApplicationDetailResponse ToResponse(GatewayApplicationDetail detail)
        => new(
            ToResponse(detail.Summary),
            detail.Description,
            detail.Routes.Select(ToResponse).ToList());

    public static GatewayRouteResponse ToResponse(GatewayRouteSummary route)
        => new(
            route.Id,
            route.ApplicationId,
            route.ApplicationName,
            route.ClusterId,
            route.ClusterName,
            route.ClusterDisplayName,
            route.Name,
            route.DisplayName,
            route.Protection,
            route.ResourceIdentifier,
            route.RequiredScopes,
            route.StripAuthorization,
            route.Hosts,
            route.PathPrefix,
            route.PathPattern,
            route.StripPrefix,
            route.Methods,
            route.Order,
            route.Enabled,
            route.UpdatedAt,
            route.Metadata);

    public static GatewayClusterSummaryResponse ToResponse(GatewayClusterSummary summary)
        => new(
            summary.Id,
            summary.Name,
            summary.DisplayName,
            summary.Enabled,
            summary.DestinationCount,
            summary.EnabledDestinationCount,
            summary.ReferencedRouteCount,
            summary.UpdatedAt);

    public static GatewayDestinationResponse ToResponse(GatewayDestinationSummary destination)
        => new(
            destination.Id,
            destination.ClusterId,
            destination.Name,
            destination.Address,
            destination.Host,
            destination.Enabled,
            destination.UpdatedAt,
            destination.Metadata);

    public static GatewayClusterDetailResponse ToResponse(GatewayClusterDetail detail)
        => new(
            ToResponse(detail.Summary),
            detail.Description,
            detail.Metadata,
            detail.Destinations.Select(ToResponse).ToList(),
            detail.References.Select(ToResponse).ToList());

    public static GatewayClusterReferenceResponse ToResponse(GatewayRouteReference reference)
        => new(
            reference.ApplicationId,
            reference.ApplicationName,
            reference.ApplicationDisplayName,
            reference.RouteId,
            reference.RouteName,
            reference.RouteDisplayName,
            reference.Protection,
            reference.ResourceIdentifier);

    public static GatewayApplyResponse ToResponse(GatewayApplyOutcome outcome)
        => new(outcome.Version, outcome.Status, outcome.AppliedAt, outcome.Error);

    public static GatewayConfigStatusResponse ToStatusResponse(
        GatewayConfigurationStatus status)
        => new(
            status.DesiredVersion,
            status.AppliedVersion,
            status.Status,
            status.AppliedAt,
            status.LastError);
}
