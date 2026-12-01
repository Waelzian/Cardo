using Cardo.Identity.Services;
using Cardo.Shared;
using Cardo.Shared.Abstractions;

namespace Cardo.ControlPanel.Contracts;

public sealed record OverviewResponse(
    string Product,
    string Version,
    DateTimeOffset ServerTime,
    IdentityOverview Identity,
    GatewayOverview Gateway,
    ServerOverviewSummary Servers);
