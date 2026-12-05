using Cardo.Observability.RealtimeMap.Geo;

namespace Cardo.Observability.RealtimeMap;

public sealed record ResolveGeoRequest(IReadOnlyList<string>? Ips);

public sealed record ResolveGeoItem(string Ip, GeoResult Result);

public sealed record ResolveGeoResponse(IReadOnlyList<ResolveGeoItem> Items);
