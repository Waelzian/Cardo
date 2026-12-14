using Fido2NetLib;
using Cardo.Identity.Settings;
using Cardo.Platform;
using Cardo.Shared.Endpoints;

namespace Cardo.Identity.Security.WebAuthn;

/// <summary>
/// 按 IdP 对外地址构造 Fido2 服务。RP ID 取主机名，Origins 取完整来源，
/// 因此浏览器地址必须与 IdP:Issuer 一致。
/// </summary>
public sealed class Fido2ServerFactory(IdpSettingsStore settingsStore)
{
    public async Task<Fido2Server> CreateAsync(CancellationToken cancellationToken)
    {
        var snapshot = await settingsStore.GetAsync(cancellationToken);
        var origin = CardoUrl.RequireOrigin(snapshot.Issuer, "Idp:Issuer");
        var uri = new Uri(origin, UriKind.Absolute);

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
