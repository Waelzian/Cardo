using System.Text.Json;
using Cardo.GatewayControl.Compilation;

namespace Cardo.GatewayControl.Models;

/// <summary>证书材料行：cert 为公共证书链，私钥以 Data Protection 密文保存。</summary>
public sealed record CertificateMaterial(
    string Cert,
    string KeyCiphertext,
    string? KeyFingerprint = null);

public static class CertificateMaterialJson
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    public static IReadOnlyList<CertificateMaterial> Parse(string json)
    {
        if (string.IsNullOrWhiteSpace(json))
        {
            return [];
        }

        try
        {
            return JsonSerializer.Deserialize<List<CertificateMaterial>>(json, JsonOptions) ?? [];
        }
        catch (JsonException)
        {
            return [];
        }
    }

    public static string Serialize(IEnumerable<CertificateMaterial> materials)
        => JsonSerializer.Serialize(materials.ToList(), JsonOptions);
}
