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

    private static AppManifestContainer? ConvertService(
        string name,
        JsonObject service,
        List<string> warnings,
        List<string> errors)
    {
        var image = service["image"]?.GetValue<string>();
        if (string.IsNullOrWhiteSpace(image))
        {
            errors.Add($"服务 {name} 缺少 image；v1 只支持镜像部署。");
            return null;
        }

        if (service["build"] is not null)
        {
            errors.Add($"服务 {name} 使用 build；请先构建并推送镜像，再填写 image。");
        }

        var container = new AppManifestContainer
        {
            Name = NormalizeContainerName(name),
            Image = image.Trim(),
        };

        var entrypoint = ReadCommand(service["entrypoint"]);
        if (entrypoint.Count > 0)
        {
            container.Command = entrypoint;
        }

        var command = ReadCommand(service["command"]);
        if (command.Count > 0)
        {
            container.Args = command;
        }

        foreach (var env in ReadEnvironment(service["environment"]))
        {
            container.Env.Add(new AppManifestEnv { Name = env.Key, Value = env.Value });
        }

        foreach (var port in ReadPorts(service["ports"], name, errors))
        {
            container.Ports.Add(port);
        }

        foreach (var volume in ReadVolumes(service["volumes"], name, errors))
        {
            container.Volumes.Add(volume);
        }

        if (service["healthcheck"] is JsonObject healthcheck)
        {
            var health = ReadHealthCheck(healthcheck, name, warnings, errors);
            if (health is not null)
            {
                container.HealthCheck = health;
            }
        }

        if (service["deploy"]?["resources"]?["limits"] is JsonObject limits)
        {
            container.Resources = new AppManifestResources
            {
                Cpus = ParseDouble(limits["cpus"]),
                MemoryBytes = ParseMemory(limits["memory"]),
            };
        }

        if (service["privileged"]?.GetValue<bool>() == true)
        {
            errors.Add($"服务 {name} 使用 privileged；v1 不支持特权容器。");
        }

        if (service["network_mode"]?.GetValue<string>() is { } mode
            && !string.Equals(mode, "bridge", StringComparison.OrdinalIgnoreCase))
        {
            errors.Add($"服务 {name} 使用 network_mode={mode}；v1 只支持部署专属 bridge 网络。");
        }

        return container;
    }

    private static List<string> ReadCommand(JsonNode? node)
    {
        if (node is null)
        {
            return [];
        }

        if (node is JsonArray array)
        {
            return array
                .Select(x => x?.GetValue<string>() ?? string.Empty)
                .Where(x => x.Length > 0)
                .ToList();
        }

        var text = node.GetValue<string>();
        return string.IsNullOrWhiteSpace(text) ? [] : ["/bin/sh", "-c", text];
    }

    private static Dictionary<string, string> ReadEnvironment(JsonNode? node)
    {
        var result = new Dictionary<string, string>(StringComparer.Ordinal);
        switch (node)
        {
            case JsonObject map:
                foreach (var (key, value) in map)
                {
                    if (value is not null)
                    {
                        result[key] = value.ToJsonString().Trim('"');
                    }
                }

                break;
            case JsonArray array:
                foreach (var item in array)
                {
                    var text = item?.GetValue<string>() ?? string.Empty;
                    var index = text.IndexOf('=');
                    if (index > 0)
                    {
                        result[text[..index]] = text[(index + 1)..];
                    }
                }

                break;
        }

        return result;
    }

    private static IEnumerable<AppManifestPort> ReadPorts(
        JsonNode? node,
        string service,
        List<string> errors)
    {
        if (node is not JsonArray array)
        {
            yield break;
        }

        var index = 0;
        foreach (var item in array)
        {
            if (item is JsonObject obj)
            {
                var target = ParseInt(obj["target"]);
                var published = ParseInt(obj["published"]);
                if (target is null)
                {
                    errors.Add($"服务 {service} 的端口缺少 target。");
                    continue;
                }

                yield return new AppManifestPort
                {
                    Name = $"p{target}",
                    ContainerPort = target.Value,
                    Protocol = (obj["protocol"]?.GetValue<string>() ?? "tcp").ToLowerInvariant(),
                    DefaultHostPort = published,
                };
                index++;
                continue;
            }

            var text = item?.GetValue<string>() ?? string.Empty;
            var protocol = "tcp";
            var slash = text.IndexOf('/');
            if (slash > 0)
            {
                protocol = text[(slash + 1)..].ToLowerInvariant();
                text = text[..slash];
            }

            var parts = text.Split(':');
            if (parts.Length > 2)
            {
                errors.Add($"服务 {service} 的端口 {text} 指定了绑定 IP；v1 只支持 hostPort:containerPort。");
                continue;
            }

            if (!int.TryParse(parts[^1], out var containerPort))
            {
                errors.Add($"服务 {service} 的端口 {text} 不合法。");
                continue;
            }

            int? hostPort = parts.Length == 2 && int.TryParse(parts[0], out var parsed) ? parsed : null;
            yield return new AppManifestPort
            {
                Name = hostPort is null ? $"p{containerPort}" : $"p{containerPort}-{index}",
                ContainerPort = containerPort,
                Protocol = protocol,
                DefaultHostPort = hostPort,
            };
            index++;
        }
    }

    private static IEnumerable<AppManifestVolume> ReadVolumes(
        JsonNode? node,
        string service,
        List<string> errors)
    {
        if (node is not JsonArray array)
        {
            yield break;
        }

        foreach (var item in array)
        {
            if (item is JsonObject obj)
            {
                var type = obj["type"]?.GetValue<string>() ?? "volume";
                if (!string.Equals(type, "volume", StringComparison.OrdinalIgnoreCase))
                {
                    errors.Add($"服务 {service} 使用 {type} 挂载；v1 只支持命名卷。");
                    continue;
                }

                var source = obj["source"]?.GetValue<string>();
                var target = obj["target"]?.GetValue<string>();
                if (string.IsNullOrWhiteSpace(source) || string.IsNullOrWhiteSpace(target))
                {
                    errors.Add($"服务 {service} 的卷定义缺少 source/target。");
                    continue;
                }

                yield return new AppManifestVolume
                {
                    Name = source,
                    ContainerPath = target,
                    ReadOnly = obj["read_only"]?.GetValue<bool>() ?? false,
                };
                continue;
            }

            var text = item?.GetValue<string>() ?? string.Empty;
            var parts = text.Split(':');
            if (parts.Length < 2)
            {
                errors.Add($"服务 {service} 的卷 {text} 不合法。");
                continue;
            }

            if (parts[0].StartsWith('.') || parts[0].StartsWith('/'))
            {
                errors.Add($"服务 {service} 的卷 {text} 是宿主机绑定挂载；v1 只支持命名卷。");
                continue;
            }

            var readOnly = parts.Length >= 3
                           && parts[^1].Split(',').Contains("ro", StringComparer.OrdinalIgnoreCase);
            yield return new AppManifestVolume
            {
                Name = parts[0],
                ContainerPath = parts.Length == 2 ? parts[1] : string.Join(':', parts[1..^1]),
                ReadOnly = readOnly,
            };
        }
    }

    private static AppManifestHealthCheck? ReadHealthCheck(
        JsonObject healthcheck,
        string service,
        List<string> warnings,
        List<string> errors)
    {
        if (healthcheck["disable"]?.GetValue<bool>() == true)
        {
            return null;
        }

        var test = healthcheck["test"];
        var command = new List<string>();
        if (test is JsonArray array)
        {
            var values = array.Select(x => x?.GetValue<string>() ?? string.Empty).ToList();
            if (values.Count == 0 || string.Equals(values[0], "NONE", StringComparison.OrdinalIgnoreCase))
            {
                return null;
            }

            if (string.Equals(values[0], "CMD-SHELL", StringComparison.OrdinalIgnoreCase))
            {
                command = ["/bin/sh", "-c", string.Join(' ', values.Skip(1))];
            }
            else
            {
                command = values.Skip(1).ToList();
            }
        }
        else if (test is not null)
        {
            command = ["/bin/sh", "-c", test.GetValue<string>()];
        }

        if (command.Count == 0)
        {
            warnings.Add($"服务 {service} 的健康检查没有可执行命令，已忽略。");
            return null;
        }

        return new AppManifestHealthCheck
        {
            Command = command,
            IntervalSeconds = ParseDuration(healthcheck["interval"], 10),
            TimeoutSeconds = ParseDuration(healthcheck["timeout"], 3),
            Retries = ParseInt(healthcheck["retries"]) ?? 3,
            StartPeriodSeconds = ParseDuration(healthcheck["start_period"], 0),
        };
    }

    private static List<string> ReadDependsOn(JsonNode? node)
        => node switch
        {
            JsonArray array => array.Select(x => x?.GetValue<string>() ?? string.Empty)
                .Where(x => x.Length > 0)
                .ToList(),
            JsonObject map => map.Select(x => x.Key).ToList(),
            _ => [],
        };

    private static List<AppManifestContainer> OrderByDependencies(
        List<AppManifestContainer> containers,
        Dictionary<string, List<string>> dependsOn,
        List<string> errors)
    {
        var byName = containers.ToDictionary(x => x.Name, StringComparer.Ordinal);
        var ordered = new List<AppManifestContainer>();
        var visiting = new HashSet<string>(StringComparer.Ordinal);
        var visited = new HashSet<string>(StringComparer.Ordinal);

        void Visit(string name)
        {
            if (visited.Contains(name))
            {
                return;
            }

            if (!visiting.Add(name))
            {
                errors.Add($"服务依赖存在环：{name}。");
                return;
            }

            if (dependsOn.TryGetValue(name, out var dependencies))
            {
                foreach (var dependency in dependencies)
                {
                    if (!byName.ContainsKey(dependency))
                    {
                        errors.Add($"服务 {name} 依赖不存在的服务 {dependency}。");
                        continue;
                    }

                    Visit(dependency);
                }
            }

            visiting.Remove(name);
            visited.Add(name);
            ordered.Add(byName[name]);
        }

        foreach (var container in containers)
        {
            Visit(container.Name);
        }

        return ordered;
    }

    private static JsonObject AsObject(JsonNode? node) => node as JsonObject ?? new JsonObject();

    private static string NormalizeSlug(string value)
    {
        var slug = value.Trim().ToLowerInvariant();
        slug = Regex.Replace(slug, "[^a-z0-9-]+", "-");
        slug = slug.Trim('-');
        return slug.Length > 81 ? slug[..81] : slug;
    }

    private static string NormalizeContainerName(string value)
    {
        var name = value.Trim().ToLowerInvariant();
        name = Regex.Replace(name, "[^a-z0-9-]+", "-");
        name = name.Trim('-');
        return name.Length > 63 ? name[..63] : name;
    }

    private static int? ParseInt(JsonNode? node)
    {
        if (node is null)
        {
            return null;
        }

        if (int.TryParse(node.ToJsonString().Trim('"'), out var value))
        {
            return value;
        }

        return null;
    }

    private static double? ParseDouble(JsonNode? node)
    {
        if (node is null)
        {
            return null;
        }

        return double.TryParse(node.ToJsonString().Trim('"'), out var value) ? value : null;
    }

    private static long? ParseMemory(JsonNode? node)
    {
        if (node is null)
        {
            return null;
        }

        var text = node.ToJsonString().Trim('"').Trim().ToLowerInvariant();
        var multiplier = 1L;
        if (text.EndsWith("g", StringComparison.Ordinal))
        {
            multiplier = 1024L * 1024 * 1024;
            text = text[..^1];
        }
        else if (text.EndsWith("m", StringComparison.Ordinal))
        {
            multiplier = 1024L * 1024;
            text = text[..^1];
        }
        else if (text.EndsWith("k", StringComparison.Ordinal))
        {
            multiplier = 1024L;
            text = text[..^1];
        }

        return long.TryParse(text, out var value) ? value * multiplier : null;
    }

    private static int ParseDuration(JsonNode? node, int fallback)
    {
        if (node is null)
        {
            return fallback;
        }

        var text = node.ToJsonString().Trim('"').Trim().ToLowerInvariant();
        var total = 0;
        foreach (Match match in Regex.Matches(text, @"(\d+)(ms|s|m|h)"))
        {
            var value = int.Parse(match.Groups[1].Value);
            total += match.Groups[2].Value switch
            {
                "h" => value * 3600,
                "m" => value * 60,
                "s" => value,
                _ => 1,
            };
        }

        return total > 0 ? total : fallback;
    }
}
