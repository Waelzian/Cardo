using System.Text.RegularExpressions;

namespace Cardo.Apps.Infrastructure;

/// <summary>参数、依赖、钩子与占位符校验；容器与进程运行时共用。</summary>
public sealed partial class AppPackageValidator
{
    private static readonly string[] ParameterTypes = ["string", "int", "bool", "secret"];

    [GeneratedRegex("^[a-z][A-Za-z0-9_]{0,63}$", RegexOptions.CultureInvariant)]
    private static partial Regex ParameterKeyRegex();

    [GeneratedRegex(@"\$\{param:([a-z][A-Za-z0-9_]{0,63})\}", RegexOptions.CultureInvariant)]
    private static partial Regex PlaceholderRegex();

    [GeneratedRegex(@"\$\{param:[^}]*\}", RegexOptions.CultureInvariant)]
    private static partial Regex AnyPlaceholderRegex();

    private void ValidateParametersAndDependencies(
        AppPackageManifest manifest,
        Dictionary<string, string[]> errors)
    {
        var spec = manifest.Spec;
        var parameterKeys = new HashSet<string>(StringComparer.Ordinal);
        var parameterTypes = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var parameter in spec.Parameters)
        {
            var prefix = $"spec.parameters[{parameter.Key}]";
            if (!ParameterKeyRegex().IsMatch(parameter.Key) || !parameterKeys.Add(parameter.Key))
            {
                Add(errors, $"{prefix}.key", "参数 key 必须是小写字母开头的标识符且不能重复。");
            }
            else
            {
                parameterTypes[parameter.Key] = parameter.Type;
            }

            if (string.IsNullOrWhiteSpace(parameter.Label) || parameter.Label.Length > 200)
            {
                Add(errors, $"{prefix}.label", "参数标签不能为空且不能超过 200 字符。");
            }

            if (!ParameterTypes.Contains(parameter.Type, StringComparer.Ordinal))
            {
                Add(errors, $"{prefix}.type", "参数类型只能是 string / int / bool / secret。");
            }

            if (parameter.Type == "secret" && parameter.Default is not null)
            {
                Add(errors, $"{prefix}.default", "secret 参数不能有默认值。");
            }

            var patternValid = true;
            if (parameter.Pattern is { Length: > 0 } pattern)
            {
                if (pattern.Length > 200)
                {
                    Add(errors, $"{prefix}.pattern", "正则不能超过 200 字符。");
                    patternValid = false;
                }
                else
                {
                    try
                    {
                        _ = new Regex(pattern, RegexOptions.CultureInvariant, TimeSpan.FromSeconds(1));
                    }
                    catch (ArgumentException ex)
                    {
                        Add(errors, $"{prefix}.pattern", $"正则表达式不合法：{ex.Message}");
                        patternValid = false;
                    }
                }
            }

            if (parameter.Default is { } value)
            {
                if (parameter.Type == "int" && !int.TryParse(value, out _))
                {
                    Add(errors, $"{prefix}.default", "int 参数默认值必须是整数。");
                }

                if (parameter.Type == "bool" && !bool.TryParse(value, out _))
                {
                    Add(errors, $"{prefix}.default", "bool 参数默认值必须是 true/false。");
                }

                if (patternValid && parameter.Pattern is { Length: > 0 } defaultPattern)
                {
                    try
                    {
                        if (!Regex.IsMatch(value, defaultPattern, RegexOptions.CultureInvariant, TimeSpan.FromSeconds(1)))
                        {
                            Add(errors, $"{prefix}.default", "默认值不符合参数格式要求。");
                        }
                    }
                    catch (RegexMatchTimeoutException)
                    {
                        Add(errors, $"{prefix}.pattern", "正则表达式匹配超时。");
                    }
                }
            }
        }

        foreach (var container in spec.Containers)
        {
            if (container.Registry?.PasswordParameter is not { Length: > 0 } passwordKey)
            {
                continue;
            }

            if (!parameterTypes.TryGetValue(passwordKey, out var passwordType))
            {
                Add(errors, "spec.containers.registry.passwordParameter", $"镜像仓库密码引用了未定义的参数：{passwordKey}。");
            }
            else if (passwordType != "secret")
            {
                Add(errors, "spec.containers.registry.passwordParameter", $"镜像仓库密码参数 {passwordKey} 必须是 secret 类型。");
            }
        }

        foreach (var dependency in spec.DependsOn)
        {
            if (!SlugRegex().IsMatch(dependency))
            {
                Add(errors, "spec.dependsOn", $"依赖包 slug 不合法：{dependency}。");
            }
            else if (string.Equals(dependency, manifest.Metadata.Slug, StringComparison.Ordinal))
            {
                Add(errors, "spec.dependsOn", "不能依赖自身。");
            }
        }

        if (string.Equals(spec.Runtime, "process", StringComparison.Ordinal)
            && (spec.Hooks.PostStart.Count > 0 || spec.Hooks.PreStop.Count > 0))
        {
            Add(errors, "spec.hooks", "process 运行时当前不支持 postStart/preStop hooks。");
        }
        else
        {
            ValidateHooks(spec.Hooks.PostStart, "spec.hooks.postStart", errors);
            ValidateHooks(spec.Hooks.PreStop, "spec.hooks.preStop", errors);
        }

        ValidatePlaceholders(manifest, parameterKeys, errors);
    }

    private static void ValidateHooks(
        List<string> command,
        string field,
        Dictionary<string, string[]> errors)
    {
        if (command.Count == 0)
        {
            return;
        }

        if (command.Count > 32 || command.Any(x => x.Length > 4096))
        {
            Add(errors, field, "钩子命令过长。");
        }
    }

    private static void ValidatePlaceholders(
        AppPackageManifest manifest,
        HashSet<string> parameterKeys,
        Dictionary<string, string[]> errors)
    {
        foreach (var text in EnumerateStrings(manifest))
        {
            foreach (Match match in AnyPlaceholderRegex().Matches(text))
            {
                var normalized = PlaceholderRegex().Match(match.Value);
                if (!normalized.Success)
                {
                    Add(errors, "spec.parameters", $"参数占位符格式不合法：{match.Value}。");
                    continue;
                }

                var key = normalized.Groups[1].Value;
                if (!parameterKeys.Contains(key))
                {
                    Add(errors, "spec.parameters", $"引用了未定义的参数：{key}。");
                }
            }
        }
    }
}
