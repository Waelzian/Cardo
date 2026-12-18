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
    private static List<AppManifestContainer> OrderByDependencies(
        List<AppManifestContainer> containers,
        Dictionary<string, List<string>> dependsOn,
        List<string> errors)
    {
        var byName = new Dictionary<string, AppManifestContainer>(StringComparer.Ordinal);
        foreach (var container in containers)
        {
            if (!byName.TryAdd(container.Name, container))
            {
                errors.Add($"服务名规范化后重复：{container.Name}。");
            }
        }

        if (errors.Count > 0)
        {
            return containers;
        }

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
                "ms" => Math.Max(1, (value + 999) / 1000),
                _ => 0,
            };
        }

        return total > 0 ? total : fallback;
    }
}
