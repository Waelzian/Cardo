using System.Text;
using System.Text.Json.Nodes;
using Org.BouncyCastle.Crypto.Parameters;
using Org.BouncyCastle.Crypto.Signers;

namespace Cardo.GatewayControl.Services;

/// <summary>
/// 插件包签名：Ed25519 覆盖 name/version/apisixVersionRange/files 的规范化文本。
/// 签名不覆盖 manifest 自身，避免“签名在包内、包又被签名”的循环。
/// </summary>
public static class PluginPackSigning
{
    public const string PayloadPrefix = "cardo-plugin-pack-v1";

    public static string BuildPayload(JsonObject manifest)
    {
        var name = PluginPackManifest.ReadString(manifest, "name");
        var version = PluginPackManifest.ReadString(manifest, "version");
        var range = PluginPackManifest.ReadString(manifest, "apisixVersionRange");
        var files = (manifest["files"] as JsonArray ?? [])
            .Select(x => x as JsonObject)
            .Where(x => x is not null)
            .Select(x => new
            {
                Path = PluginPackManifest.ReadString(x!, "path"),
                Sha256 = PluginPackManifest.ReadString(x!, "sha256"),
            })
            .Where(x => x.Path.Length > 0 && x.Sha256.Length > 0)
            .OrderBy(x => x.Path, StringComparer.Ordinal)
            .ToList();

        var builder = new StringBuilder();
        builder.Append(PayloadPrefix).Append('\n');
        builder.Append("name=").Append(name).Append('\n');
        builder.Append("version=").Append(version).Append('\n');
        builder.Append("apisixVersionRange=").Append(range).Append('\n');
        builder.Append("files:\n");

        foreach (var file in files)
        {
            builder.Append(file.Path).Append('=').Append(file.Sha256).Append('\n');
        }

        return builder.ToString();
    }

    public static bool TryReadSignature(
        JsonObject manifest,
        out string keyId,
        out string signature)
    {
        keyId = string.Empty;
        signature = string.Empty;

        if (manifest["signature"] is not JsonObject sig)
        {
            return false;
        }

        var algorithm = PluginPackManifest.ReadString(sig, "algorithm");
        keyId = PluginPackManifest.ReadString(sig, "keyId");
        signature = PluginPackManifest.ReadString(sig, "value");

        return algorithm.Equals("ed25519", StringComparison.OrdinalIgnoreCase)
               && keyId.Length > 0
               && signature.Length > 0;
    }

    public static bool Verify(JsonObject manifest, string publicKeyBase64)
    {
        if (!TryReadSignature(manifest, out _, out var signature))
        {
            return false;
        }

        byte[] publicKey;
        byte[] signatureBytes;

        try
        {
            publicKey = Convert.FromBase64String(publicKeyBase64);
            signatureBytes = Convert.FromBase64String(signature);
        }
        catch (FormatException)
        {
            return false;
        }

        if (publicKey.Length != Ed25519PublicKeyParameters.KeySize
            || signatureBytes.Length != 64)
        {
            return false;
        }

        var verifier = new Ed25519Signer();
        verifier.Init(false, new Ed25519PublicKeyParameters(publicKey, 0));
        var payload = Encoding.UTF8.GetBytes(BuildPayload(manifest));
        verifier.BlockUpdate(payload, 0, payload.Length);
        return verifier.VerifySignature(signatureBytes);
    }

    public static bool IsValidPublicKey(string publicKeyBase64)
    {
        try
        {
            return Convert.FromBase64String(publicKeyBase64).Length == Ed25519PublicKeyParameters.KeySize;
        }
        catch (FormatException)
        {
            return false;
        }
    }
}
