using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Cardo.Apps.Contracts;
using Cardo.Apps.Infrastructure;
using Cardo.Shared.Abstractions;
using YamlDotNet.Serialization;

namespace Cardo.Apps.Services;

public sealed partial class ComposeImportService
{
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
}
