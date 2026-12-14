using System.Security.Cryptography;
using System.Text;
using Microsoft.AspNetCore.WebUtilities;

namespace Cardo.Identity.Security;

/// <summary>PKCE S256 校验。只接受 S256；plain 一律拒绝。</summary>
public static class PkceValidator
{
    public const string MethodS256 = "S256";

    public static bool IsValidChallenge(string value)
        => value.Length is >= 43 and <= 128 && IsBase64Url(value);

    public static bool IsValidVerifier(string value)
        => value.Length is >= 43 and <= 128 && value.All(IsUnreserved);

    public static bool ValidateS256(string verifier, string challenge)
    {
        if (!IsValidVerifier(verifier) || !IsValidChallenge(challenge))
        {
            return false;
        }

        var hash = SHA256.HashData(Encoding.ASCII.GetBytes(verifier));
        var computed = WebEncoders.Base64UrlEncode(hash);
        return CryptographicOperations.FixedTimeEquals(
            Encoding.ASCII.GetBytes(computed),
            Encoding.ASCII.GetBytes(challenge));
    }

    private static bool IsBase64Url(string value)
        => value.All(ch => char.IsAsciiLetterOrDigit(ch) || ch is '-' or '_');

    private static bool IsUnreserved(char ch)
        => char.IsAsciiLetterOrDigit(ch) || ch is '-' or '.' or '_' or '~';
}
