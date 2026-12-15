using System.Text.Json.Nodes;
using Cardo.Data.Entities;
using Cardo.GatewayControl.Compilation;
using Cardo.GatewayControl.Contracts;
using Cardo.GatewayControl.Models;
using Cardo.Shared;
using Cardo.Shared.Abstractions;

namespace Cardo.GatewayControl.Infrastructure;

public static partial class RouteRules
{
    private static List<RoutePathSpec> NormalizePaths(IReadOnlyList<RoutePathRequest>? paths)
    {
        if (paths is null)
        {
            return [];
        }

        var result = new List<RoutePathSpec>();

        foreach (var item in paths)
        {
            var value = item.Value?.Trim() ?? string.Empty;
            var type = item.Type?.Trim().ToLowerInvariant() ?? RoutePathTypes.Prefix;

            if (!RoutePathTypes.IsValid(type))
            {
                throw BusinessErrorException.Invalid(
                    "invalid_path_type",
                    "路径类型只能是 exact、prefix、regex 或 parameterized。");
            }

            result.Add(new RoutePathSpec(value, type));
        }

        return result
            .DistinctBy(x => $"{x.Type}:{x.Value}", StringComparer.Ordinal)
            .ToList();
    }

    private static List<RouteConditionSpec> NormalizeConditions(
        IReadOnlyList<RouteConditionRequest>? conditions,
        string context)
    {
        var result = new List<RouteConditionSpec>();

        foreach (var item in conditions ?? [])
        {
            var subject = item.Subject?.Trim() ?? string.Empty;
            var op = item.Operator?.Trim() ?? string.Empty;

            if (op is not ("==" or "~=" or "~~" or "~*" or "in" or "has" or "ipmatch"))
            {
                throw BusinessErrorException.Invalid(
                    "invalid_var_operator",
                    $"{context} 的运算符 {op} 不受支持。");
            }

            var values = (item.Values ?? [])
                .Where(x => !string.IsNullOrWhiteSpace(x))
                .Select(x => x.Trim())
                .ToList();

            if (values.Count == 0)
            {
                throw BusinessErrorException.Invalid("invalid_var_value", $"{context} 的条件值不能为空。");
            }

            RouteExpression.MapSubject(subject);
            result.Add(new RouteConditionSpec(subject, op, values));
        }

        return result;
    }

    private static TrafficSplitSpec NormalizeTrafficSplit(TrafficSplitRequest? split)
    {
        if (split?.Rules is null || split.Rules.Count == 0)
        {
            return TrafficSplitSpec.Empty;
        }

        var rules = new List<TrafficSplitRuleSpec>();

        foreach (var rule in split.Rules)
        {
            var conditions = NormalizeConditions(rule.Conditions, "分流规则");
            var targets = (rule.Targets ?? [])
                .Select(x => new TrafficSplitTargetSpec(x.ClusterId, x.Weight))
                .ToList();

            if (conditions.Count == 0)
            {
                throw BusinessErrorException.Invalid("invalid_traffic_split", "分流规则必须至少有一个条件。");
            }

            if (targets.Count == 0 || targets.Sum(x => x.Weight) <= 0 || targets.Any(x => x.Weight < 0))
            {
                throw BusinessErrorException.Invalid("invalid_traffic_split", "分流权重之和必须大于 0，且不能为负。");
            }

            rules.Add(new TrafficSplitRuleSpec(conditions, targets));
        }

        return new TrafficSplitSpec(rules);
    }

    private static ConsumerBindingSpec? NormalizeBinding(ConsumerBindingRequest? binding)
    {
        if (binding is null || string.IsNullOrWhiteSpace(binding.Mode))
        {
            return null;
        }

        var mode = binding.Mode.Trim().ToLowerInvariant();

        if (mode == RouteBindingModes.Consumer)
        {
            var ids = (binding.ConsumerIds ?? [])
                .Where(x => x != Guid.Empty)
                .Distinct()
                .ToList();

            if (ids.Count == 0 || binding.ConsumerGroupId is not null)
            {
                throw BusinessErrorException.Invalid(
                    "invalid_consumer_binding",
                    "按消费者绑定时必须提供消费者 ID，且不能同时提供消费者组。");
            }

            return new ConsumerBindingSpec(mode, ids, null);
        }

        if (mode == RouteBindingModes.Group)
        {
            if (binding.ConsumerGroupId is null
                || binding.ConsumerIds is { Count: > 0 })
            {
                throw BusinessErrorException.Invalid(
                    "invalid_consumer_binding",
                    "按消费者组绑定时必须且只能提供消费者组 ID。");
            }

            return new ConsumerBindingSpec(mode, [], binding.ConsumerGroupId);
        }

        throw BusinessErrorException.Invalid("invalid_consumer_binding", "绑定模式只能是 consumer 或 group。");
    }

    private static HashSet<string> NormalizeHosts(IReadOnlyList<string>? hosts)
    {
        var result = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var item in hosts ?? [])
        {
            var host = item?.Trim().ToLowerInvariant() ?? string.Empty;

            if (!IsValidHost(host))
            {
                throw BusinessErrorException.Invalid("invalid_host", $"Host {item} 不合法。");
            }

            result.Add(host);
        }

        if (result.Count > 100)
        {
            throw BusinessErrorException.Invalid("too_many_hosts", "Host 最多 100 个。");
        }

        return result;
    }

    private static HashSet<string> NormalizeSnis(IReadOnlyList<string>? snis)
    {
        var result = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var item in snis ?? [])
        {
            var sni = item?.Trim().ToLowerInvariant() ?? string.Empty;

            if (!IsValidHost(sni))
            {
                throw BusinessErrorException.Invalid("invalid_sni", $"SNI {item} 不合法。");
            }

            result.Add(sni);
        }

        return result;
    }

    private static HashSet<string> NormalizeCidrs(IReadOnlyList<string>? values, string label)
    {
        var result = new HashSet<string>(StringComparer.Ordinal);

        foreach (var item in values ?? [])
        {
            var value = item?.Trim() ?? string.Empty;

            if (value.Length == 0)
            {
                continue;
            }

            RouteExpression.ValidateCidr(value, label);
            result.Add(value);
        }

        return result;
    }

    private static HashSet<string> NormalizeMethods(IReadOnlyList<string>? methods)
    {
        var result = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var item in methods ?? [])
        {
            var method = item?.Trim().ToUpperInvariant() ?? string.Empty;

            if (!AllowedMethods.Contains(method, StringComparer.Ordinal))
            {
                throw BusinessErrorException.Invalid("invalid_method", $"方法 {item} 不合法。");
            }

            result.Add(method);
        }

        return result;
    }

    private static Dictionary<string, IReadOnlyList<string>> NormalizeMethodScopes(
        IReadOnlyDictionary<string, IReadOnlyList<string>>? scopes)
    {
        var result = new Dictionary<string, IReadOnlyList<string>>(StringComparer.OrdinalIgnoreCase);

        foreach (var pair in scopes ?? new Dictionary<string, IReadOnlyList<string>>())
        {
            var method = pair.Key?.Trim().ToUpperInvariant() ?? string.Empty;

            if (!AllowedMethods.Contains(method, StringComparer.Ordinal))
            {
                throw BusinessErrorException.Invalid("invalid_method", $"Scope 方法 {pair.Key} 不合法。");
            }

            result[method] = (pair.Value ?? [])
                .Where(x => !string.IsNullOrWhiteSpace(x))
                .Select(x => x.Trim())
                .Distinct(StringComparer.Ordinal)
                .ToList();
        }

        return result;
    }
}
