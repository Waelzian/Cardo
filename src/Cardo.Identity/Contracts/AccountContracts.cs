using System.Text.Json;

namespace Cardo.Identity.Contracts;

public sealed record AccountProfileResponse(
    string UserName,
    string DisplayName,
    string? Email,
    bool EmailVerified,
    DateTimeOffset CreatedAt,
    DateTimeOffset? LastLoginAt,
    bool CanChangeEmail);

public sealed record UpdateProfileRequest(string DisplayName);

public sealed record ChangePasswordRequest(string CurrentPassword, string NewPassword);

public sealed record ChangePasswordResponse(int RevokedSessions);

public sealed record ChangeEmailRequest(string Email);

public sealed record ChangeEmailResponse(string Email);

public sealed record VerifyEmailChangeRequest(string Token);

public sealed record SessionResponse(
    Guid Id,
    string? Ip,
    string? Device,
    string? Browser,
    string? Os,
    string AuthMethod,
    IReadOnlyList<string> Amr,
    DateTimeOffset CreatedAt,
    DateTimeOffset LastSeenAt,
    DateTimeOffset ExpiresAt,
    DateTimeOffset AbsoluteExpiresAt,
    bool IsCurrent,
    bool Active,
    bool Refreshable);

public sealed record PasskeyResponse(
    Guid Id,
    string Name,
    bool IsDiscoverable,
    bool MfaEligible,
    DateTimeOffset CreatedAt,
    DateTimeOffset? LastUsedAt);

public sealed record AccountSecurityResponse(
    IReadOnlyList<string> MfaMethods,
    bool MfaRequired,
    string MfaPolicy,
    bool TotpEnabled,
    bool PasskeyEnabled,
    bool PasskeySatisfiesMfa,
    bool TotpBound,
    int RecoveryCodesRemaining,
    IReadOnlyList<PasskeyResponse> Passkeys,
    IReadOnlyList<SessionResponse> Sessions);

public sealed record AuthorizationClientResponse(
    Guid Id,
    string ClientId,
    string DisplayName,
    Guid? ResourceId,
    string? ResourceIdentifier,
    string? ResourceDisplayName,
    bool Preauthorized,
    DateTimeOffset GrantedAt,
    IReadOnlyList<AuthorizedScopeResponse> Scopes);

public sealed record AuthorizedScopeResponse(
    string Name,
    string DisplayName,
    string Source,
    bool IsOfflineAccess,
    bool Revocable,
    DateTimeOffset GrantedAt);

public sealed record StepUpMethodsResponse(bool Password, bool Totp, bool Passkey, bool Recovery);

public sealed record StepUpRequest(
    string Method,
    string? Password,
    string? Code,
    string? CeremonyId,
    JsonElement? Assertion);

public sealed record StepUpPasskeyBeginResponse(string CeremonyId, JsonElement Options);

public sealed record StepUpResponse(DateTimeOffset ElevatedAt, string Method, int WindowSeconds);

public sealed record TotpBeginResponse(string Secret, string OtpAuthUri);

public sealed record TotpCodeRequest(string Code);

public sealed record TotpConfirmResponse(IReadOnlyList<string> RecoveryCodes);

public sealed record PasskeyRegisterBeginRequest(string? Name);

public sealed record PasskeyRegisterBeginResponse(string CeremonyId, JsonElement Options);

public sealed record PasskeyRegisterCompleteRequest(string CeremonyId, JsonElement Attestation, string? Name);

public sealed record PasskeyRegisterCompleteResponse(PasskeyResponse Passkey, IReadOnlyList<string> RecoveryCodes);

public sealed record PasskeyUpdateRequest(string Name);

public sealed record RecoveryCodesStatusResponse(int Remaining);

public sealed record RecoveryCodesResponse(IReadOnlyList<string> Codes);
