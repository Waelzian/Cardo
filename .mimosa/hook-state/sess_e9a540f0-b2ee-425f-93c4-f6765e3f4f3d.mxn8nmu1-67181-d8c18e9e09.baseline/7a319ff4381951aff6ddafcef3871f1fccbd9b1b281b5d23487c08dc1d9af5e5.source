namespace Cardo.Identity.Models;

public sealed record AuthorizeOutcome(
    string? RedirectUrl,
    string? ErrorTitle,
    string? ErrorMessage)
{
    public bool IsRedirect => RedirectUrl is not null;

    public static AuthorizeOutcome Redirect(string url) => new(url, null, null);

    public static AuthorizeOutcome ErrorPage(string title, string message) => new(null, title, message);
}
