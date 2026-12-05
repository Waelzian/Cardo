using System.Text.Json;
using System.Text.Json.Nodes;

namespace Cardo.Observability.Alerts;

internal static class AlertCandidateDetail
{
    public static JsonObject From(object value)
        => JsonSerializer.SerializeToNode(value) as JsonObject ?? new JsonObject();
}
