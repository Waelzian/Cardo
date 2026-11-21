using Cardo.Identity.Services;

namespace Cardo.ControlPanel.Contracts;

public sealed record OverviewResponse(
    string Product,
    string Version,
    DateTimeOffset ServerTime,
    IdentityOverview Identity);
