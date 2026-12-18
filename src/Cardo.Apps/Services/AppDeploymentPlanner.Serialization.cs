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
    public static IReadOnlyList<AppPortAssignment> PortsFromRevision(AppDeploymentRevision revision)
    {
        var plan = JsonSerializer.Deserialize<AppPlan>(
                       revision.PlanTemplateJson, AppPackageManifestParser.JsonOptions)
                   ?? throw new InvalidOperationException("部署计划模板为空。");

        return plan.Containers
            .SelectMany(container => container.Ports.Select(port => new AppPortAssignment(
                container.Alias,
                port.Name,
                port.ContainerPort,
                port.Protocol,
                port.HostPort,
                port.HostIp)))
            .Concat(plan.Processes
                .SelectMany(process => process.Ports.Select(port => new AppPortAssignment(
                    process.Alias,
                    port.Name,
                    port.ContainerPort,
                    port.Protocol,
                    port.HostPort,
                    port.HostIp))))
            .ToList();
    }

    public static IReadOnlyDictionary<string, string> DeserializeMap(string json)
    {
        if (string.IsNullOrWhiteSpace(json))
        {
            return new Dictionary<string, string>();
        }

        return JsonSerializer.Deserialize<Dictionary<string, string>>(json)
               ?? new Dictionary<string, string>();
    }

    public IReadOnlyDictionary<string, string> UnprotectSecrets(string ciphertext)
        => protector.Unprotect(ciphertext);
}
