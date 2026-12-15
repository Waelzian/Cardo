using System.Globalization;
using Cardo.Data;
using Cardo.Data.Entities;
using Cardo.Identity.Models;
using Cardo.Identity.Security;
using Cardo.Identity.Stores;
using Cardo.Shared;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;

namespace Cardo.Identity.Services;

public sealed partial class AuthorizeRequestValidator
{
    private static (string Prompt, string? Error) ParsePrompt(string? raw)
    {
        if (raw is null)
        {
            return (string.Empty, null);
        }

        if (raw.Length > 128)
        {
            return (string.Empty, "prompt 过长。");
        }

        var parts = raw
            .Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Distinct(StringComparer.Ordinal)
            .ToList();

        if (parts.Count == 0)
        {
            return (string.Empty, "prompt 不能为空。");
        }

        if (parts.Any(part => !AllowedPrompts.Contains(part)))
        {
            return (string.Empty, "prompt 包含不支持的值。");
        }

        if (parts.Contains("none", StringComparer.Ordinal) && parts.Count > 1)
        {
            return (string.Empty, "prompt=none 不能与其他值同时使用。");
        }

        return (string.Join(' ', parts), null);
    }

    private static (int? MaxAge, string? Error) ParseMaxAge(string? raw)
    {
        if (raw is null)
        {
            return (null, null);
        }

        if (!int.TryParse(raw, NumberStyles.None, CultureInfo.InvariantCulture, out var value) || value < 0)
        {
            return (null, "max_age 必须是非负整数。");
        }

        return (value, null);
    }

    private static bool IsValidScopeName(string name)
    {
        if (name.Length is 0 or > 128 || !char.IsAsciiLetterOrDigit(name[0]))
        {
            return false;
        }

        return name.All(ch => char.IsAsciiLetterOrDigit(ch) || ch is '.' or '_' or ':' or '-');
    }

    private static bool IsValidText(string? value, int maxLength)
    {
        if (value is null)
        {
            return true;
        }

        return value.Length <= maxLength
               && !value.Any(ch => ch is '\r' or '\n' or '\0');
    }

    private static string? Get(IQueryCollection query, string name)
        => query.TryGetValue(name, out var values) ? values.ToString() : null;

    private static bool IsDuplicate(IQueryCollection query, string name)
        => query.TryGetValue(name, out var values) && values.Count > 1;

    private static AuthorizeValidation Fail(
        string error,
        string description,
        OidcClient client,
        string redirectUri,
        string? state)
        => AuthorizeValidation.Fail(error, description, canRedirect: true, client, redirectUri, state);
}
