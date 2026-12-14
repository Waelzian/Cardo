namespace Cardo.Apps.Infrastructure;

/// <summary>网关应用元数据校验：端口名、密钥参数与坐标参数必须与 manifest 声明一致。</summary>
public sealed partial class AppPackageValidator
{
    private static void ValidateGatewayMetadata(
        AppPackageManifest manifest,
        Dictionary<string, string[]> errors)
    {
        var gateway = manifest.Metadata.Gateway;
        if (gateway is null)
        {
            return;
        }

        var portNames = new HashSet<string>(StringComparer.Ordinal);
        foreach (var container in manifest.Spec.Containers)
        {
            foreach (var port in container.Ports)
            {
                if (!string.IsNullOrWhiteSpace(port.Name))
                {
                    portNames.Add(port.Name);
                }
            }
        }

        foreach (var process in manifest.Spec.Processes)
        {
            foreach (var port in process.Ports)
            {
                if (!string.IsNullOrWhiteSpace(port.Name))
                {
                    portNames.Add(port.Name);
                }
            }
        }

        var parameters = new Dictionary<string, AppManifestParameter>(StringComparer.Ordinal);
        foreach (var parameter in manifest.Spec.Parameters)
        {
            if (!string.IsNullOrWhiteSpace(parameter.Key))
            {
                parameters.TryAdd(parameter.Key, parameter);
            }
        }

        ValidateGatewayPort(gateway.AdminPort, "metadata.gateway.adminPort", "adminPort", portNames, errors);
        ValidateGatewayPort(gateway.DataPlanePort, "metadata.gateway.dataPlanePort", "dataPlanePort", portNames, errors);

        ValidateGatewaySecret(gateway.AdminKeyParameter, "metadata.gateway.adminKeyParameter", parameters, errors);
        ValidateGatewaySecret(gateway.ViewerKeyParameter, "metadata.gateway.viewerKeyParameter", parameters, errors);

        ValidateGatewayParameter(gateway.RegionLabelParameter, "metadata.gateway.regionLabelParameter", parameters, errors);
        ValidateGatewayParameter(gateway.LongitudeParameter, "metadata.gateway.longitudeParameter", parameters, errors);
        ValidateGatewayParameter(gateway.LatitudeParameter, "metadata.gateway.latitudeParameter", parameters, errors);
    }

    private static void ValidateGatewayPort(
        string? portName,
        string field,
        string label,
        HashSet<string> portNames,
        Dictionary<string, string[]> errors)
    {
        if (string.IsNullOrWhiteSpace(portName))
        {
            Add(errors, field, $"网关应用的 {label} 不能为空。");
            return;
        }

        if (!portNames.Contains(portName))
        {
            Add(errors, field, $"网关应用缺少端口名 {portName}。");
        }
    }

    private static void ValidateGatewaySecret(
        string? key,
        string field,
        Dictionary<string, AppManifestParameter> parameters,
        Dictionary<string, string[]> errors)
    {
        if (string.IsNullOrWhiteSpace(key))
        {
            Add(errors, field, "网关应用必须配置 secret 参数键。");
            return;
        }

        if (!parameters.TryGetValue(key, out var parameter))
        {
            Add(errors, field, $"网关应用缺少 secret 参数 {key}。");
            return;
        }

        if (parameter.Type != "secret")
        {
            Add(errors, field, $"网关应用参数 {key} 必须是 secret 类型。");
        }
    }

    private static void ValidateGatewayParameter(
        string? key,
        string field,
        Dictionary<string, AppManifestParameter> parameters,
        Dictionary<string, string[]> errors)
    {
        if (string.IsNullOrWhiteSpace(key))
        {
            return;
        }

        if (!parameters.ContainsKey(key))
        {
            Add(errors, field, $"网关应用引用的参数 {key} 不存在。");
        }
    }
}