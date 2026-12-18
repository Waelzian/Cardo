using System.Text.Json;
using System.Text.RegularExpressions;
using Cardo.Apps.Contracts;
using Cardo.Apps.Infrastructure;
using Cardo.Data;
using Cardo.Data.Entities;
using Cardo.Shared.Abstractions;
using Microsoft.EntityFrameworkCore;

namespace Cardo.Apps.Services;

public sealed partial class AppDeploymentPlanner
{
    private (Dictionary<string, string> Config, Dictionary<string, string> Secrets) ResolveParameters(
        AppPackageManifest manifest,
        IReadOnlyDictionary<string, string>? configInput,
        IReadOnlyDictionary<string, string>? secretsInput,
        IReadOnlyDictionary<string, string>? previousConfig,
        IReadOnlyDictionary<string, string>? previousSecrets)
    {
        var errors = new Dictionary<string, string[]>();
        var config = new Dictionary<string, string>(StringComparer.Ordinal);
        var secrets = new Dictionary<string, string>(StringComparer.Ordinal);
        var known = manifest.Spec.Parameters.ToDictionary(x => x.Key, StringComparer.Ordinal);

        foreach (var key in configInput?.Keys ?? [])
        {
            if (!known.TryGetValue(key, out var parameter) || parameter.Type == "secret")
            {
                errors[$"config.{key}"] = ["未定义的参数，或该参数应放在 secrets 中。"];
            }
        }

        foreach (var key in secretsInput?.Keys ?? [])
        {
            if (!known.TryGetValue(key, out var parameter) || parameter.Type != "secret")
            {
                errors[$"secrets.{key}"] = ["未定义的 secret 参数。"];
            }
        }

        foreach (var parameter in manifest.Spec.Parameters)
        {
            var isSecret = parameter.Type == "secret";
            var source = isSecret ? secretsInput : configInput;
            var previous = isSecret ? previousSecrets : previousConfig;
            string? value = null;

            if (source is not null && source.TryGetValue(parameter.Key, out var provided))
            {
                value = provided;
            }
            else if (previous is not null && previous.TryGetValue(parameter.Key, out var carried))
            {
                value = carried;
            }
            else
            {
                value = parameter.Default;
            }

            if (string.IsNullOrEmpty(value))
            {
                if (parameter.Required)
                {
                    errors[$"{(isSecret ? "secrets" : "config")}.{parameter.Key}"] =
                        [$"参数 {parameter.Label} 必填。"];
                }

                continue;
            }

            if (parameter.Type == "int" && !int.TryParse(value, out _))
            {
                errors[$"config.{parameter.Key}"] = [$"参数 {parameter.Label} 必须是整数。"];
                continue;
            }

            if (parameter.Type == "bool" && !bool.TryParse(value, out _))
            {
                errors[$"config.{parameter.Key}"] = [$"参数 {parameter.Label} 必须是 true/false。"];
                continue;
            }

            if (parameter.Pattern is { Length: > 0 } pattern)
            {
                bool matches;
                try
                {
                    matches = Regex.IsMatch(value, pattern, RegexOptions.CultureInvariant, TimeSpan.FromSeconds(1));
                }
                catch (Exception ex) when (ex is ArgumentException or RegexMatchTimeoutException)
                {
                    errors[$"{(isSecret ? "secrets" : "config")}.{parameter.Key}"] =
                        [$"参数 {parameter.Label} 的格式校验无法执行，请联系应用包维护者。"];
                    continue;
                }

                if (!matches)
                {
                    errors[$"{(isSecret ? "secrets" : "config")}.{parameter.Key}"] =
                        [$"参数 {parameter.Label} 不符合格式要求。"];
                    continue;
                }
            }

            (isSecret ? secrets : config)[parameter.Key] = value;
        }

        if (errors.Count > 0)
        {
            throw new BusinessErrorException(
                400,
                "parameter_invalid",
                "应用参数校验失败。",
                errors);
        }

        return (config, secrets);
    }

    private IReadOnlyList<AppPortAssignment> ResolvePorts(
        AppPackageManifest manifest,
        IReadOnlyList<AppPortRequest>? requests,
        IReadOnlyList<AppPortAssignment>? previous)
    {
        var errors = new Dictionary<string, string[]>();
        var assignments = new List<AppPortAssignment>();
        var requested = (requests ?? [])
            .GroupBy(x => (x.ContainerName, x.PortName))
            .ToDictionary(x => x.Key, x => x.First());
        var previousMap = (previous ?? [])
            .GroupBy(x => (x.ContainerName, x.PortName))
            .ToDictionary(x => x.Key, x => x.First());

        foreach (var (componentName, port) in EnumeratePorts(manifest))
        {
            var key = (componentName, port.Name);
            int hostPort;
            string hostIp;
            if (requests is not null || previous is null)
            {
                if (requested.TryGetValue(key, out var request))
                {
                    hostPort = request.HostPort;
                    hostIp = ResolveHostIpValue(
                        request.HostIp,
                        previousMap.GetValueOrDefault(key)?.HostIp,
                        port.DefaultHostIp);
                }
                else if (port.DefaultHostPort is { } fallback)
                {
                    hostPort = fallback;
                    hostIp = ResolveHostIpValue(
                        null,
                        previousMap.GetValueOrDefault(key)?.HostIp,
                        port.DefaultHostIp);
                }
                else
                {
                    errors[$"ports.{componentName}.{port.Name}"] = ["必须指定 host 端口。"];
                    continue;
                }
            }
            else if (previousMap.TryGetValue(key, out var carried))
            {
                hostPort = carried.HostPort;
                hostIp = ResolveHostIpValue(null, carried.HostIp, port.DefaultHostIp);
            }
            else
            {
                errors[$"ports.{componentName}.{port.Name}"] = ["上一个修订没有该端口，必须重新指定。"];
                continue;
            }

            if (hostPort is < 1 or > 65535)
            {
                errors[$"ports.{componentName}.{port.Name}"] = ["host 端口必须在 1-65535。"];
                continue;
            }

            if (!System.Net.IPAddress.TryParse(hostIp, out _))
            {
                errors[$"ports.{componentName}.{port.Name}.hostIp"] = ["host 绑定地址必须是合法的 IPv4/IPv6 地址。"];
                continue;
            }

            assignments.Add(new AppPortAssignment(
                componentName,
                port.Name,
                port.ContainerPort,
                port.Protocol,
                hostPort,
                hostIp));
        }

        foreach (var request in requested.Keys)
        {
            var exists = EnumeratePorts(manifest).Any(x =>
                string.Equals(x.Name, request.ContainerName, StringComparison.Ordinal)
                && string.Equals(x.Port.Name, request.PortName, StringComparison.Ordinal));
            if (!exists)
            {
                errors[$"ports.{request.ContainerName}.{request.PortName}"] = ["manifest 中没有该端口。"];
            }
        }

        var duplicates = assignments
            .GroupBy(x => (x.Protocol, x.HostPort))
            .Where(x => x.Count() > 1)
            .Select(x => $"{x.Key.Protocol}/{x.Key.HostPort}")
            .ToList();
        foreach (var duplicate in duplicates)
        {
            errors[$"ports.{duplicate}"] = ["同一部署内 host 端口重复。"];
        }

        if (errors.Count > 0)
        {
            throw new BusinessErrorException(
                400,
                "port_invalid",
                "应用端口分配校验失败。",
                errors);
        }

        return assignments;
    }

    private static IEnumerable<(string Name, AppManifestPort Port)> EnumeratePorts(
        AppPackageManifest manifest)
    {
        foreach (var container in manifest.Spec.Containers)
        {
            foreach (var port in container.Ports)
            {
                yield return (container.Name, port);
            }
        }

        foreach (var process in manifest.Spec.Processes)
        {
            foreach (var port in process.Ports)
            {
                yield return (process.Name, port);
            }
        }
    }

    private static string ResolveHostIpValue(string? requested, string? previous, string? manifestDefault)
    {
        if (!string.IsNullOrWhiteSpace(requested))
        {
            return requested.Trim();
        }

        if (!string.IsNullOrWhiteSpace(previous))
        {
            return previous.Trim();
        }

        if (!string.IsNullOrWhiteSpace(manifestDefault))
        {
            return manifestDefault.Trim();
        }

        return "0.0.0.0";
    }
}
