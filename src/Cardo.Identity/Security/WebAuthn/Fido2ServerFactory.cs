using Fido2NetLib;
using Cardo.Identity.Settings;
using Cardo.Platform;

namespace Cardo.Identity.Security.WebAuthn;

/// <summary>
/// 按平台访问地址构造 Fido2 服务。RP ID 取主机名，Origins 取完整来源，
/// 因此浏览器地址与平台设置里的访问地址必须一致。
/// </summary>
public sealed class Fido2ServerFactory(IdpSettingsStore settingsStore)
{
    public const string FallbackBaseUrl = "http://localhost:5080";

    public async Task<Fido2Server> CreateAsync(CancellationToken cancellationToken)
    {
        var snapshot = await settingsStore.GetAsync(cancellationToken);
        var baseUrl = string.IsNullOrWhiteSpace(snapshot.Issuer)
            ? FallbackBaseUrl
            : snapshot.Issuer;

        if (!Uri.TryCreate(baseUrl, UriKind.Absolute, out var uri))
        {
            uri = new Uri(FallbackBaseUrl);
        }

        var origin = uri.GetLeftPart(UriPartial.Authority);

        var config = new Fido2Configuration
        {
            RPID = uri.Host,
            RPName = snapshot.PlatformName,
            Origins = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { origin },
            ChallengeSize = 32,
        };

        return new Fido2Server(new Fido2(config), origin, uri.Host);
    }
}

public sealed record Fido2Server(Fido2 Fido2, string Origin, string RpId);
