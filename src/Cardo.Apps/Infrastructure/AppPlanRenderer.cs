using System.Text.RegularExpressions;

namespace Cardo.Apps.Infrastructure;

/// <summary>把非敏感配置与解密后的密钥替换进计划模板。</summary>
public static class AppPlanRenderer
{
    public static string Render(
        string planTemplateJson,
        IReadOnlyDictionary<string, string> config,
        IReadOnlyDictionary<string, string> secrets,
        Func<string, string>? artifactUrlSigner = null)
    {
        var plan = System.Text.Json.JsonSerializer.Deserialize<AppPlan>(
                       planTemplateJson, AppPackageManifestParser.JsonOptions)
                   ?? throw new InvalidOperationException("部署计划模板为空。");

        foreach (var container in plan.Containers)
        {
            container.Command = container.Command.Select(x => Replace(x, config, secrets)).ToList();
            container.Args = container.Args.Select(x => Replace(x, config, secrets)).ToList();
            container.Env = container.Env.ToDictionary(
                x => x.Key,
                x => Replace(x.Value, config, secrets),
                StringComparer.Ordinal);
            container.Files = container.Files
                .Select(x => new AppPlanFile
                {
                    ContainerPath = x.ContainerPath,
                    Content = Replace(x.Content, config, secrets),
                    Mode = x.Mode,
                    Writable = x.Writable,
                })
                .ToList();
            container.PostStart = container.PostStart.Select(x => Replace(x, config, secrets)).ToList();
            container.PreStop = container.PreStop.Select(x => Replace(x, config, secrets)).ToList();
            container.ExtraHosts = container.ExtraHosts.Select(x => Replace(x, config, secrets)).ToList();

            if (container.Registry is { } registry)
            {
                registry.Server = ReplaceOptional(registry.Server, config, secrets);
                registry.Username = ReplaceOptional(registry.Username, config, secrets);
                registry.Password = ReplaceOptional(registry.Password, config, secrets);
            }

            RenderHealth(container.HealthCheck, config, secrets);
        }

        foreach (var process in plan.Processes)
        {
            process.Command = Replace(process.Command, config, secrets);
            process.Args = process.Args.Select(x => Replace(x, config, secrets)).ToList();
            process.Env = process.Env.ToDictionary(
                x => x.Key,
                x => Replace(x.Value, config, secrets),
                StringComparer.Ordinal);
            process.WorkingDir = ReplaceOptional(process.WorkingDir, config, secrets);
            process.User = ReplaceOptional(process.User, config, secrets);
            process.Files = process.Files
                .Select(x => new AppPlanProcessFile
                {
                    Path = x.Path,
                    Content = Replace(x.Content, config, secrets),
                    Mode = x.Mode,
                })
                .ToList();
            process.ExecReload = ReplaceOptional(process.ExecReload, config, secrets);
            process.ReadWritePaths = process.ReadWritePaths.Select(x => Replace(x, config, secrets)).ToList();

            if (process.ArtifactUrl is { } artifactUrl)
            {
                var rendered = Replace(artifactUrl, config, secrets);
                process.ArtifactUrl = artifactUrlSigner?.Invoke(rendered) ?? rendered;
            }

            process.Artifacts = process.Artifacts
                .Select(x => new AppPlanArtifact
                {
                    Arch = x.Arch,
                    Url = artifactUrlSigner?.Invoke(Replace(x.Url, config, secrets))
                          ?? Replace(x.Url, config, secrets),
                    Sha256 = x.Sha256,
                })
                .ToList();

            RenderHealth(process.HealthCheck, config, secrets);
        }

        plan.Hooks.PostStart = plan.Hooks.PostStart.Select(x => Replace(x, config, secrets)).ToList();
        plan.Hooks.PreStop = plan.Hooks.PreStop.Select(x => Replace(x, config, secrets)).ToList();

        return System.Text.Json.JsonSerializer.Serialize(plan, AppPackageManifestParser.JsonOptions);
    }

    private static void RenderHealth(
        AppPlanHealthCheck? health,
        IReadOnlyDictionary<string, string> config,
        IReadOnlyDictionary<string, string> secrets)
    {
        if (health is null)
        {
            return;
        }

        health.Command = health.Command.Select(x => Replace(x, config, secrets)).ToList();
        health.Url = ReplaceOptional(health.Url, config, secrets);
    }

    private static string? ReplaceOptional(
        string? value,
        IReadOnlyDictionary<string, string> config,
        IReadOnlyDictionary<string, string> secrets)
        => value is null ? null : Replace(value, config, secrets);

    private static string Replace(
        string value,
        IReadOnlyDictionary<string, string> config,
        IReadOnlyDictionary<string, string> secrets)
        => Regex.Replace(
            value,
            @"\$\{param:([a-z][A-Za-z0-9_]{0,63})\}",
            match =>
            {
                var key = match.Groups[1].Value;
                if (secrets.TryGetValue(key, out var secret))
                {
                    return secret;
                }

                if (config.TryGetValue(key, out var plain))
                {
                    return plain;
                }

                throw new InvalidOperationException($"参数 {key} 没有取值。");
            });
}
