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
}
