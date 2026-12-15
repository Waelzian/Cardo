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

    private void ValidateParametersAndDependencies(
        AppPackageManifest manifest,
        Dictionary<string, string[]> errors)
    {
        var spec = manifest.Spec;
        var parameterKeys = new HashSet<string>(StringComparer.Ordinal);
        foreach (var parameter in spec.Parameters)
        {
            var prefix = $"spec.parameters[{parameter.Key}]";
            if (!ParameterKeyRegex().IsMatch(parameter.Key) || !parameterKeys.Add(parameter.Key))
            {
                Add(errors, $"{prefix}.key", "参数 key 必须是小写字母开头的标识符且不能重复。");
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
            }

            if (parameter.Pattern is { Length: > 200 })
            {
                Add(errors, $"{prefix}.pattern", "正则不能超过 200 字符。");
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

        ValidateHooks(spec.Hooks.PostStart, "spec.hooks.postStart", errors);
        ValidateHooks(spec.Hooks.PreStop, "spec.hooks.preStop", errors);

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
            foreach (Match match in PlaceholderRegex().Matches(text))
            {
                if (!parameterKeys.Contains(match.Groups[1].Value))
                {
                    Add(errors, "spec.parameters", $"引用了未定义的参数：{match.Groups[1].Value}。");
                }
            }
        }
    }

    private static IEnumerable<string> EnumerateStrings(AppPackageManifest manifest)
    {
        foreach (var container in manifest.Spec.Containers)
        {
            foreach (var value in container.Command.Concat(container.Args))
            {
                yield return value;
            }

            foreach (var env in container.Env)
            {
                if (env.Value is not null)
                {
                    yield return env.Value;
                }
            }

            foreach (var file in container.Files)
            {
                yield return file.Content;
            }

            foreach (var extraHost in container.ExtraHosts)
            {
                if (extraHost is not null)
                {
                    yield return extraHost;
                }
            }

            if (container.HealthCheck is { } health)
            {
                foreach (var value in health.Command)
                {
                    yield return value;
                }
            }
        }

        foreach (var process in manifest.Spec.Processes)
        {
            yield return process.Command;
            foreach (var value in process.Args)
            {
                yield return value;
            }

            if (process.WorkingDir is not null)
            {
                yield return process.WorkingDir;
            }

            if (process.ArtifactUrl is not null)
            {
                yield return process.ArtifactUrl;
            }

            foreach (var env in process.Env)
            {
                if (env.Value is not null)
                {
                    yield return env.Value;
                }
            }

            foreach (var file in process.Files)
            {
                yield return file.Content;
            }

            if (process.HealthCheck is { } health)
            {
                foreach (var value in health.Command)
                {
                    yield return value;
                }
            }
        }

        foreach (var value in manifest.Spec.Hooks.PostStart.Concat(manifest.Spec.Hooks.PreStop))
        {
            yield return value;
        }
    }
}

