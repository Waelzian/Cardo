using Cardo.Data.Entities;

namespace Cardo.Identity.Models;

public sealed record AuthorizeValidation(
    OidcClient? Client,
    string? RedirectUri,
    string? State,
    string? Nonce,
    string? CodeChallenge,
    string Prompt,
    int? MaxAge,
    string? LoginHint,
    IReadOnlyList<string> Scopes,
    OidcResource? Resource,
    string? Error,
    string? ErrorDescription,
    bool CanRedirect)
{
    public bool Succeeded => Error is null && Client is not null && RedirectUri is not null;

    public static AuthorizeValidation Fail(
        string error,
        string description,
        bool canRedirect = false,
        OidcClient? client = null,
        string? redirectUri = null,
        string? state = null)
        => new(client, redirectUri, state, null, null, string.Empty, null, null, [], null, error, description, canRedirect);
}
