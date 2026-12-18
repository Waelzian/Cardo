namespace Cardo.GatewayControl.Compilation;

/// <summary>APISIX 受管标签。对账与漂移只处理带 managed-by=cardo 的资源。</summary>
public static class GatewayLabels
{
    public const string ManagedBy = "managed-by";
    public const string Kind = "cardo-kind";
    public const string Deployment = "cardo-deployment";
    public const string Id = "cardo-id";
    public const string Application = "cardo-app";
    public const string Owner = "cardo-owner";
    public const string Environment = "cardo-env";

    public const string ManagedByValue = "cardo";
    public const string OwnerNativeValue = "native";

    public static Dictionary<string, string> For(
        string kind,
        Guid deploymentId,
        Guid resourceId,
        Guid? environmentId = null)
    {
        var labels = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            [ManagedBy] = ManagedByValue,
            [Kind] = kind,
            [Deployment] = deploymentId.ToString(),
            [Id] = resourceId.ToString(),
        };

        if (environmentId is { } envId)
        {
            labels[Environment] = envId.ToString();
        }

        return labels;
    }

    public static Dictionary<string, string> ForRoute(
        Guid deploymentId,
        Guid routeId,
        Guid applicationId,
        Guid? environmentId = null)
    {
        var labels = For("route", deploymentId, routeId, environmentId);
        labels[Application] = applicationId.ToString();
        return labels;
    }
}
