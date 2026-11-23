using System.Text.Json;

namespace Cardo.GatewayControl.Models;

/// <summary>ACME 订单期间创建的 DNS TXT 记录；记录 ID 用于失败或重启后的清理。</summary>
public sealed record StoredDnsRecord(
    string Provider,
    string Domain,
    string ZoneId,
    string ZoneName,
    string RecordId,
    string Name,
    string Value);

public static class CertificateOrderJson
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    public static IReadOnlyList<StoredDnsRecord> ParseDnsRecords(string json)
    {
        if (string.IsNullOrWhiteSpace(json))
        {
            return [];
        }

        try
        {
            return JsonSerializer.Deserialize<List<StoredDnsRecord>>(json, JsonOptions) ?? [];
        }
        catch (JsonException)
        {
            return [];
        }
    }

    public static string SerializeDnsRecords(IEnumerable<StoredDnsRecord> records)
        => JsonSerializer.Serialize(records.ToList(), JsonOptions);
}
