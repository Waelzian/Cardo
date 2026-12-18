using System.Text.Json;
using Cardo.Apps.Contracts;
using Cardo.Apps.Infrastructure;
using Cardo.Data.Entities;
using Cardo.Shared.Abstractions;

namespace Cardo.Apps.Services;

public sealed partial class AppDeploymentPlanner
{
    private const long MinOverrideMemoryBytes = 32L * 1024 * 1024;
    private const long MaxOverrideMemoryBytes = 64L * 1024 * 1024 * 1024;

    public static IReadOnlyList<AppContainerResourceOverride> ResourcesFromRevision(AppDeploymentRevision revision)
    {
        var plan = JsonSerializer.Deserialize<AppPlan>(
                       revision.PlanTemplateJson, AppPackageManifestParser.JsonOptions)
                   ?? throw new InvalidOperationException("部署计划模板为空。");

        return plan.Containers
            .Select(container => new AppContainerResourceOverride(
                container.Alias,
                container.Resources?.Cpus,
                container.Resources?.MemoryBytes))
            .ToList();
    }

    private static IReadOnlyDictionary<string, AppPlanResources> ResolveResourceOverrides(
        AppPackageManifest manifest,
        IReadOnlyList<AppContainerResourceOverride>? requested,
        IReadOnlyList<AppContainerResourceOverride>? previous)
    {
        var errors = new Dictionary<string, string[]>();
        var known = manifest.Spec.Containers.ToDictionary(x => x.Name, StringComparer.Ordinal);
        var result = new Dictionary<string, AppPlanResources>(StringComparer.Ordinal);

        if (requested is null)
        {
            foreach (var item in previous ?? [])
            {
                if (!known.TryGetValue(item.ContainerName, out var container))
                {
                    continue;
                }

                result[item.ContainerName] = new AppPlanResources
                {
                    Cpus = item.Cpus ?? container.Resources?.Cpus,
                    MemoryBytes = item.MemoryBytes ?? container.Resources?.MemoryBytes,
                };
            }

            return result;
        }

        foreach (var item in requested)
        {
            if (string.IsNullOrWhiteSpace(item.ContainerName) || !known.TryGetValue(item.ContainerName, out var container))
            {
                errors[$"resources.{item.ContainerName}"] = ["manifest 中没有该容器。"];
                continue;
            }

            if (item.Cpus is { } cpus && (double.IsNaN(cpus) || double.IsInfinity(cpus) || cpus <= 0 || cpus > 128))
            {
                errors[$"resources.{item.ContainerName}.cpus"] = ["CPU 核数必须在 (0, 128] 之间。"];
            }

            if (item.MemoryBytes is { } memory && (memory < MinOverrideMemoryBytes || memory > MaxOverrideMemoryBytes))
            {
                errors[$"resources.{item.ContainerName}.memoryBytes"] = ["内存必须在 32MiB-64GiB 之间。"];
            }

            var resolvedCpus = item.Cpus ?? container.Resources?.Cpus;
            var resolvedMemory = item.MemoryBytes ?? container.Resources?.MemoryBytes;
            if (resolvedCpus is not null || resolvedMemory is not null)
            {
                result[item.ContainerName] = new AppPlanResources
                {
                    Cpus = resolvedCpus,
                    MemoryBytes = resolvedMemory,
                };
            }
        }

        if (errors.Count > 0)
        {
            throw new BusinessErrorException(
                400,
                "resources_invalid",
                "容器资源配额校验失败。",
                errors);
        }

        return result;
    }

    private static void ApplyResourceOverrides(
        AppPlan plan,
        IReadOnlyDictionary<string, AppPlanResources> overrides)
    {
        if (overrides.Count == 0)
        {
            return;
        }

        foreach (var container in plan.Containers)
        {
            if (overrides.TryGetValue(container.Alias, out var custom))
            {
                container.Resources = custom;
            }
        }
    }
}
