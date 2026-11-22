using System.Text.Json.Nodes;

namespace Cardo.GatewayControl.Security.Dns;

public sealed record DnsZone(string Name, string Id);

public sealed record DnsTxtRecord(string Id, string Name, string Value);

/// <summary>DNS 提供商的 TXT 记录操作；新增提供商只增加实现，不改证书模型。</summary>
public interface IDnsProvider
{
    string Name { get; }

    Task TestAsync(JsonObject credentials, CancellationToken cancellationToken);

    Task<DnsZone> ResolveZoneAsync(
        JsonObject credentials,
        string domain,
        CancellationToken cancellationToken);

    Task<IReadOnlyList<DnsTxtRecord>> ListTxtAsync(
        JsonObject credentials,
        DnsZone zone,
        string relativeName,
        CancellationToken cancellationToken);

    Task<DnsTxtRecord> CreateTxtAsync(
        JsonObject credentials,
        DnsZone zone,
        string relativeName,
        string value,
        CancellationToken cancellationToken);

    Task DeleteAsync(
        JsonObject credentials,
        DnsZone zone,
        string recordId,
        CancellationToken cancellationToken);

    static IReadOnlyList<string> DomainSuffixes(string domain)
    {
        var candidate = domain.Trim().TrimEnd('.').ToLowerInvariant();

        if (candidate.StartsWith("*.", StringComparison.Ordinal))
        {
            candidate = candidate[2..];
        }

        var labels = candidate.Split('.', StringSplitOptions.RemoveEmptyEntries);
        var result = new List<string>();

        for (var i = 0; i < labels.Length - 1; i++)
        {
            result.Add(string.Join('.', labels[i..]));
        }

        return result;
    }

    static string RelativeName(string domain, DnsZone zone)
    {
        var candidate = domain.Trim().TrimEnd('.').ToLowerInvariant();

        if (candidate.StartsWith("*.", StringComparison.Ordinal))
        {
            candidate = candidate[2..];
        }

        return candidate == zone.Name
            ? string.Empty
            : candidate.EndsWith("." + zone.Name, StringComparison.Ordinal)
                ? candidate[..^(zone.Name.Length + 1)]
                : candidate;
    }
}
