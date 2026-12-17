using System.Text.Json;
using Cardo.Data.Entities;
using Cardo.GatewayControl.Contracts;
using Cardo.GatewayControl.Infrastructure;

namespace Cardo.GatewayControl.Services;

/// <summary>
/// 把代理心跳中的能力清单 v2 写回其绑定实例：运行时提供者、资源引用、配置哈希、
/// 端口映射与限制。声明端口段必须被观测到的已发布端口覆盖，否则记录原因码。
/// </summary>
internal static class GatewayAgentRuntimeWriter
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    public static void Apply(
        GatewayInstance instance,
        string capabilitiesJson,
        DateTimeOffset now)
    {
        if (!GatewayRuntimeManifestReader.TryParse(capabilitiesJson, out var manifest, out var error))
        {
            instance.RuntimeValidationError = error ?? "manifest_invalid";
            return;
        }

        var runtime = manifest.AvailableRuntime();

        if (runtime is not null)
        {
            instance.RuntimeProvider = runtime.Kind;
            instance.RuntimeResourceRef = runtime.ResourceRef ?? instance.RuntimeResourceRef;
        }

        instance.RuntimeConfigHash = manifest.ConfigHash ?? instance.RuntimeConfigHash;
        instance.ObservedPortMappings = JsonSerializer.Serialize(manifest.PortMappings, JsonOptions);
        instance.RuntimeLimits = JsonSerializer.Serialize(
            new
            {
                streamListenerRange = runtime is
                {
                    StreamPortRangeStart: { } start,
                    StreamPortRangeEnd: { } end,
                }
                    ? new[] { start, end }
                    : [],
                operations = runtime?.Operations ?? [],
            },
            JsonOptions);
        instance.ApisixVersion = manifest.ApisixVersion ?? instance.ApisixVersion;
        instance.ObservedAt = now;

        if (instance.StreamPortRangeStart is null
            && runtime is
            {
                StreamPortRangeStart: { } observedStart,
                StreamPortRangeEnd: { } observedEnd,
            })
        {
            instance.StreamPortRangeStart = observedStart;
            instance.StreamPortRangeEnd = observedEnd;
            instance.StreamPortRangeSource = "observed";
        }

        instance.RuntimeValidationError = ValidateRange(instance, manifest);
    }

    private static string? ValidateRange(GatewayInstance instance, GatewayRuntimeManifest manifest)
    {
        if (instance.StreamPortRangeStart is not { } start
            || instance.StreamPortRangeEnd is not { } end
            || end < start)
        {
            return null;
        }

        if (manifest.PortMappings.Count == 0)
        {
            return "port_not_published";
        }

        for (var port = start; port <= end; port++)
        {
            if (manifest.FindMapping(port, "tcp") is null
                && manifest.FindMapping(port, "udp") is null)
            {
                return "runtime_range_mismatch";
            }
        }

        return null;
    }
}
