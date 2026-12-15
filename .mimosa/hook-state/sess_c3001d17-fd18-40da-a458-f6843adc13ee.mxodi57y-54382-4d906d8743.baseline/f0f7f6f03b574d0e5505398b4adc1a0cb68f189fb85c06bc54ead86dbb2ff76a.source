using Cardo.Data.Entities;
using Cardo.GatewayControl.Contracts;
using Cardo.GatewayControl.Infrastructure;

namespace Cardo.GatewayControl.Services;

/// <summary>实例端点的校验、URL 解析与增量同步；部署/实例/应用商店登记共用。</summary>
public static class GatewayEndpointSync
{
    public static void Add(
        GatewayInstance instance,
        IReadOnlyList<GatewayEndpointInput> endpoints,
        DateTimeOffset now)
    {
        foreach (var endpoint in endpoints)
        {
            instance.Endpoints.Add(Create(instance, endpoint, now));
        }
    }

    public static void Sync(
        GatewayInstance instance,
        IReadOnlyList<GatewayEndpointInput> desired,
        DateTimeOffset now)
    {
        var existing = instance.Endpoints
            .Where(x => x.DeletedAt == null)
            .ToList();

        foreach (var row in existing)
        {
            var match = desired.FirstOrDefault(x => SameEndpoint(x, row));
            if (match is null)
            {
                row.DeletedAt = now;
                row.UpdatedAt = now;
                continue;
            }

            row.Scope = match.Scope ?? row.Scope;
            row.TlsVerify = match.TlsVerify ?? row.TlsVerify;
            row.Enabled = match.Enabled ?? row.Enabled;
            row.UpdatedAt = now;
        }

        foreach (var endpoint in desired)
        {
            if (!existing.Any(x => SameEndpoint(endpoint, x)))
            {
                instance.Endpoints.Add(Create(instance, endpoint, now));
            }
        }
    }

    /// <summary>按 URL 同步 admin 或数据面端点；应用商店与部署级 AdminUrl 投影共用。</summary>
    public static bool SyncUrl(
        GatewayInstance instance,
        string role,
        string? url,
        string scope,
        DateTimeOffset now)
    {
        if (!TryParseHttpEndpoint(url, out var endpoint))
        {
            return false;
        }

        var isDataEndpoint = role is GatewayEndpointRoles.Http or GatewayEndpointRoles.Https;
        var existing = instance.Endpoints.FirstOrDefault(x =>
            x.DeletedAt == null
            && (isDataEndpoint
                ? x.Role is GatewayEndpointRoles.Http or GatewayEndpointRoles.Https
                : x.Role == role));

        if (existing is null)
        {
            instance.Endpoints.Add(new GatewayEndpoint
            {
                Id = Guid.CreateVersion7(),
                DeploymentId = instance.DeploymentId,
                InstanceId = instance.Id,
                Role = role,
                Scheme = endpoint.Scheme,
                Host = endpoint.Host,
                Port = endpoint.Port,
                Path = endpoint.Path,
                Scope = scope,
                Source = GatewayEndpointSources.Declared,
                TlsVerify = true,
                Enabled = true,
                CreatedAt = now,
                UpdatedAt = now,
            });

            return true;
        }

        if (existing.Role == role
            && existing.Scheme == endpoint.Scheme
            && existing.Host == endpoint.Host
            && existing.Port == endpoint.Port
            && existing.Path == endpoint.Path)
        {
            return false;
        }

        existing.Role = role;
        existing.Scheme = endpoint.Scheme;
        existing.Host = endpoint.Host;
        existing.Port = endpoint.Port;
        existing.Path = endpoint.Path;
        existing.Scope = scope;
        existing.UpdatedAt = now;
        return true;
    }

    public static List<GatewayEndpointInput> Normalize(
        IReadOnlyList<GatewayEndpointInput>? endpoints)
    {
        var result = new List<GatewayEndpointInput>();

        foreach (var endpoint in endpoints ?? [])
        {
            var role = (endpoint.Role ?? string.Empty).Trim().ToLowerInvariant();
            if (!GatewayEndpointRoles.IsValid(role))
            {
                throw Cardo.Shared.Abstractions.BusinessErrorException.Invalid(
                    "invalid_endpoint_role",
                    $"未知端点角色：{endpoint.Role}。");
            }

            var scheme = (endpoint.Scheme ?? string.Empty).Trim().ToLowerInvariant();
            if (scheme is not ("http" or "https" or "tcp" or "udp"))
            {
                throw Cardo.Shared.Abstractions.BusinessErrorException.Invalid(
                    "invalid_endpoint_scheme",
                    $"未知端点协议：{endpoint.Scheme}。");
            }

            var host = (endpoint.Host ?? string.Empty).Trim();
            if (host.Length is 0 or > 300)
            {
                throw Cardo.Shared.Abstractions.BusinessErrorException.Invalid(
                    "invalid_endpoint_host",
                    "端点主机不能为空且不能超过 300 个字符。");
            }

            if (endpoint.Port is < 1 or > 65535)
            {
                throw Cardo.Shared.Abstractions.BusinessErrorException.Invalid(
                    "invalid_endpoint_port",
                    "端点端口必须在 1 到 65535 之间。");
            }

            var scope = string.IsNullOrWhiteSpace(endpoint.Scope)
                ? (GatewayEndpointUrl.IsLoopbackHost(host)
                    ? GatewayEndpointScopes.Loopback
                    : GatewayEndpointScopes.Internal)
                : endpoint.Scope.Trim().ToLowerInvariant();

            if (!GatewayEndpointScopes.IsValid(scope))
            {
                throw Cardo.Shared.Abstractions.BusinessErrorException.Invalid(
                    "invalid_endpoint_scope",
                    $"未知端点作用域：{endpoint.Scope}。");
            }

            result.Add(new GatewayEndpointInput(
                role,
                scheme,
                host,
                endpoint.Port,
                GatewayEndpointUrl.NormalizePath(endpoint.Path),
                scope,
                endpoint.TlsVerify,
                endpoint.Enabled));
        }

        return result;
    }

    public static GatewayEndpointInput ToInput(GatewayEndpoint row)
        => new(
            row.Role,
            row.Scheme,
            row.Host,
            row.Port,
            row.Path,
            row.Scope,
            row.TlsVerify,
            row.Enabled);

    public static bool TryParseHttpEndpoint(string? url, out GatewayEndpointTarget endpoint)
    {
        endpoint = default;

        if (string.IsNullOrWhiteSpace(url)
            || !Uri.TryCreate(url, UriKind.Absolute, out var uri)
            || uri.Scheme is not ("http" or "https"))
        {
            return false;
        }

        endpoint = new GatewayEndpointTarget(
            uri.Scheme.ToLowerInvariant(),
            uri.Host,
            uri.Port,
            uri.AbsolutePath is "" or "/" ? string.Empty : uri.AbsolutePath);

        return true;
    }

    private static GatewayEndpoint Create(
        GatewayInstance instance,
        GatewayEndpointInput endpoint,
        DateTimeOffset now)
        => new()
        {
            Id = Guid.CreateVersion7(),
            DeploymentId = instance.DeploymentId,
            InstanceId = instance.Id,
            Role = endpoint.Role,
            Scheme = endpoint.Scheme,
            Host = endpoint.Host,
            Port = endpoint.Port,
            Path = endpoint.Path ?? string.Empty,
            Scope = endpoint.Scope ?? GatewayEndpointScopes.Internal,
            Source = GatewayEndpointSources.Declared,
            TlsVerify = endpoint.TlsVerify ?? true,
            Enabled = endpoint.Enabled ?? true,
            CreatedAt = now,
            UpdatedAt = now,
        };

    private static bool SameEndpoint(GatewayEndpointInput input, GatewayEndpoint row)
        => input.Role == row.Role
           && input.Scheme == row.Scheme
           && input.Host == row.Host
           && input.Port == row.Port
           && (input.Path ?? string.Empty) == row.Path;
}

public readonly record struct GatewayEndpointTarget(
    string Scheme,
    string Host,
    int Port,
    string Path);
