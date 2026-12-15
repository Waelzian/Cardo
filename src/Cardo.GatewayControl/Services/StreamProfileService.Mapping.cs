using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Cardo.Data;
using Cardo.Data.Entities;
using Cardo.GatewayControl.Contracts;
using Cardo.GatewayControl.Infrastructure;
using Cardo.Shared.Abstractions;
using Microsoft.EntityFrameworkCore;

namespace Cardo.GatewayControl.Services;

public sealed partial class StreamProfileService
{
    private static bool HasStreamProxy(string capabilities)
    {
        try
        {
            using var document = JsonDocument.Parse(capabilities);
            return document.RootElement.TryGetProperty("streamProxy", out _);
        }
        catch (JsonException)
        {
            return false;
        }
    }

    private static List<StreamListenerRequest> ParseActualListeners(string capabilities)
    {
        var result = new List<StreamListenerRequest>();

        try
        {
            using var document = JsonDocument.Parse(capabilities);

            if (!document.RootElement.TryGetProperty("streamProxy", out var proxy)
                || proxy.ValueKind != JsonValueKind.Object)
            {
                return result;
            }

            Add(proxy, "tcp", "tcp", result);
            Add(proxy, "udp", "udp", result);
        }
        catch (JsonException)
        {
            return result;
        }

        return result;

        static void Add(JsonElement proxy, string key, string protocol, List<StreamListenerRequest> target)
        {
            if (!proxy.TryGetProperty(key, out var items) || items.ValueKind != JsonValueKind.Array)
            {
                return;
            }

            foreach (var item in items.EnumerateArray())
            {
                if (item.ValueKind == JsonValueKind.Number && item.TryGetInt32(out var number))
                {
                    target.Add(new StreamListenerRequest(protocol, number, false, false));
                }
                else if (item.ValueKind == JsonValueKind.Object
                         && item.TryGetProperty("addr", out var addr)
                         && addr.TryGetInt32(out var port))
                {
                    target.Add(new StreamListenerRequest(
                        protocol,
                        port,
                        item.TryGetProperty("tls", out var tls) && tls.ValueKind == JsonValueKind.True,
                        item.TryGetProperty("tlsPassthrough", out var pass) && pass.ValueKind == JsonValueKind.True));
                }
            }
        }
    }

    private static string? PayloadAction(string payload)
    {
        try
        {
            return JsonNode.Parse(payload)?["action"]?.GetValue<string>();
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private static string HashListeners(string listeners)
        => HashListeners(ParseListeners(listeners));

    private static string HashListeners(IReadOnlyList<StreamListenerRequest> listeners)
    {
        var canonical = string.Join(
            ';',
            listeners
                .OrderBy(x => x.Protocol, StringComparer.Ordinal)
                .ThenBy(x => x.Port)
                .Select(x => $"{x.Protocol}:{x.Port}:{(x.Tls ? 1 : 0)}:{(x.TlsPassthrough ? 1 : 0)}"));

        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(canonical))).ToLowerInvariant();
    }

    private StreamProfileResponse ToResponse(Guid deploymentId, GatewayStreamProfile? profile)
    {
        if (profile is null)
        {
            return new StreamProfileResponse(
                deploymentId,
                [],
                0,
                StreamProfileStatuses.Draft,
                null,
                null,
                null,
                null);
        }

        return new StreamProfileResponse(
            deploymentId,
            ParseListeners(profile.Listeners),
            profile.Revision,
            profile.Status,
            profile.AppliedRevision,
            profile.AppliedAt,
            profile.LastError,
            RowVersion.Read(db, profile));
    }
}
