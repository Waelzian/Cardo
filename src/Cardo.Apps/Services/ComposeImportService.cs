using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Cardo.Apps.Contracts;
using Cardo.Apps.Infrastructure;
using Cardo.Shared.Abstractions;
using YamlDotNet.Serialization;

namespace Cardo.Apps.Services;

/// <summary>
/// Docker Compose 导入：只转换成 Cardo manifest 预览，不落库、不作为运行时编排器。
/// 只接受单机可表达的子集；bind mount、swarm/secret/config、外部网络直接报错。
/// </summary>
public sealed partial class ComposeImportService(AppPackageValidator validator)
{
    [GeneratedRegex("^[a-z0-9][a-z0-9-]{1,80}$", RegexOptions.CultureInvariant)]
    private static partial Regex SlugRegex();

    public ComposeImportResponse Import(ComposeImportRequest request)
    {
        var warnings = new List<string>();
        var errors = new List<string>();

        JsonNode? root;
        try
        {
            var yaml = new DeserializerBuilder().Build().Deserialize<object>(request.Content);
            root = JsonNode.Parse(JsonSerializer.Serialize(yaml));
        }
        catch (Exception ex)
        {
            throw BusinessErrorException.Invalid("invalid_compose", $"Compose YAML 解析失败：{ex.Message}");
        }

        if (root is not JsonObject rootObject
            || rootObject["services"] is not JsonObject services
            || services.Count == 0)
        {
            throw BusinessErrorException.Invalid("invalid_compose", "Compose 文件缺少 services。");
        }

        var slug = NormalizeSlug(
            request.Slug
            ?? rootObject["name"]?.GetValue<string>()
            ?? services.First().Key);

        if (!SlugRegex().IsMatch(slug))
        {
            errors.Add($"slug 不合法：{slug}；请在导入时指定。");
        }

        var manifest = new AppPackageManifest
        {
            Metadata = new AppManifestMetadata
            {
                Slug = slug,
                Name = string.IsNullOrWhiteSpace(request.Name) ? slug : request.Name.Trim(),
                Version = string.IsNullOrWhiteSpace(request.Version) ? "0.1.0" : request.Version.Trim(),
                System = request.System ?? false,
                Description = "由 Docker Compose 导入。",
            },
        };

        foreach (var network in AsObject(rootObject["networks"]))
        {
            warnings.Add($"已忽略网络 {network.Key}：应用部署只创建每个部署专属的 bridge 网络。");
        }

        foreach (var secret in AsObject(rootObject["secrets"]))
        {
            errors.Add($"不支持 Compose secret：{secret.Key}；请改用应用参数中的 secret 类型。");
        }

        foreach (var config in AsObject(rootObject["configs"]))
        {
            errors.Add($"不支持 Compose config：{config.Key}；请改用 manifest files。");
        }

        var dependsOn = new Dictionary<string, List<string>>(StringComparer.Ordinal);
        foreach (var (serviceName, node) in services)
        {
            if (node is not JsonObject service)
            {
                errors.Add($"服务 {serviceName} 定义不合法。");
                continue;
            }

            var container = ConvertService(serviceName, service, warnings, errors);
            if (container is not null)
            {
                manifest.Spec.Containers.Add(container);
            }

            dependsOn[serviceName] = ReadDependsOn(service["depends_on"]);
        }

        if (errors.Count == 0)
        {
            manifest.Spec.Containers = OrderByDependencies(manifest.Spec.Containers, dependsOn, errors);
        }

        if (errors.Count > 0)
        {
            return new ComposeImportResponse(null, warnings, errors);
        }

        try
        {
            manifest = validator.Validate(manifest);
        }
        catch (BusinessErrorException ex)
        {
            errors.AddRange(ex.Errors?.SelectMany(x => x.Value) ?? [ex.Message]);
            return new ComposeImportResponse(null, warnings, errors);
        }

        return new ComposeImportResponse(
            AppPackageManifestParser.ToIndentedJson(manifest),
            warnings,
            errors);
    }
}
