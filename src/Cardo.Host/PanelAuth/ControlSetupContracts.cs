using Cardo.Identity.Contracts;

namespace Cardo.Host.PanelAuth;

public sealed record ControlSetupStatusResponse(
    bool ControlInitialized,
    bool IdpInitialized,
    bool IdpReachable,
    string? IdpIssuer,
    string PlatformName,
    string? Error);

public sealed record ControlSetupCompleteRequest(
    string PlatformName,
    string PublicBaseUrl,
    string UserName,
    string? Email,
    string? DisplayName,
    string Password,
    SmtpSettingsInput? Smtp,
    string? BreakGlassPassword);

public sealed record ControlSetupCompleteResponse(
    Guid UserId,
    string UserName,
    string DisplayName,
    string Issuer,
    string? BreakGlassPassword);

public sealed class SetupValidationException(Dictionary<string, string[]> errors) : Exception("初始化校验失败。")
{
    public Dictionary<string, string[]> Errors { get; } = errors;
}
