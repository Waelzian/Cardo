using Cardo.Shared;

namespace Cardo.Identity.Services;

/// <summary>OIDC Discovery 与 RFC 8414 元数据。只发布已实现的能力。</summary>
public sealed class OidcMetadataService(OidcIssuerAccessor issuerAccessor)
{
    public async Task<Dictionary<string, object?>> BuildAsync(CancellationToken cancellationToken)
    {
        var issuer = await issuerAccessor.GetIssuerAsync(cancellationToken);

        return new Dictionary<string, object?>
        {
            ["issuer"] = issuer,
            ["authorization_endpoint"] = issuer + "/connect/authorize",
            ["token_endpoint"] = issuer + "/connect/token",
            ["userinfo_endpoint"] = issuer + "/connect/userinfo",
            ["jwks_uri"] = issuer + "/connect/jwks",
            ["end_session_endpoint"] = issuer + "/connect/endsession",
            ["device_authorization_endpoint"] = issuer + "/connect/device_authorization",
            ["revocation_endpoint"] = issuer + "/connect/revocation",
            ["scopes_supported"] = CardoScopes.PlatformScopes,
            ["response_types_supported"] = new[] { "code" },
            ["response_modes_supported"] = new[] { "query" },
            ["grant_types_supported"] = new[]
            {
                "authorization_code",
                "refresh_token",
                "client_credentials",
                "urn:ietf:params:oauth:grant-type:device_code",
            },
            ["token_endpoint_auth_methods_supported"] = new[]
            {
                "client_secret_basic",
                "client_secret_post",
                "none",
            },
            ["revocation_endpoint_auth_methods_supported"] = new[]
            {
                "client_secret_basic",
                "client_secret_post",
                "none",
            },
            ["code_challenge_methods_supported"] = new[] { "S256" },
            ["subject_types_supported"] = new[] { "public" },
            ["id_token_signing_alg_values_supported"] = new[] { SigningKeyService.Algorithm },
            ["claims_supported"] = new[]
            {
                "sub",
                "iss",
                "aud",
                "exp",
                "iat",
                "auth_time",
                "nonce",
                "azp",
                "amr",
                "sid",
                "name",
                "preferred_username",
                "email",
                "email_verified",
                "groups",
                "updated_at",
            },
            ["claims_parameter_supported"] = false,
            ["request_parameter_supported"] = false,
            ["request_uri_parameter_supported"] = false,
            ["authorization_response_iss_parameter_supported"] = true,
        };
    }
}
