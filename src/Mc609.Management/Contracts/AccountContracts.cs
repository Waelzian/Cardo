using System.Text.Json;

namespace Mc609.Management.Contracts;

public sealed record InvitationPreviewResponse(
    string UserName,
    string DisplayName,
    string? Email,
    DateTimeOffset ExpiresAt);

public sealed record AcceptInvitationRequest(string Password);

public sealed record InvitationAcceptedResponse(string UserName);

public sealed record RegistrationStatusResponse(bool Enabled, bool EmailDeliveryAvailable);

public sealed record RegisterRequest(string UserName, string Email, string DisplayName, string Password);

public sealed record RegisterResponse(string UserName, string Status);

public sealed record VerifyEmailRequest(string Token);

public sealed record ResendVerificationRequest(string UserName);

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
    bool IsCurrent);

public sealed record PasskeyResponse(
    Guid Id,
    string Name,
    bool IsDiscoverable,
    DateTimeOffset CreatedAt,
    DateTimeOffset? LastUsedAt);

public sealed record AccountSecurityResponse(
    IReadOnlyList<string> MfaMethods,
    bool MfaRequired,
    string MfaPolicy,
    bool TotpEnabled,
    bool PasskeyEnabled,
    bool PasskeySatisfiesMfa,
    IReadOnlyList<PasskeyResponse> Passkeys,
    IReadOnlyList<SessionResponse> Sessions);

public sealed record TotpBeginResponse(string Secret, string OtpAuthUri);

public sealed record TotpCodeRequest(string Code);

public sealed record LoginTotpVerifyRequest(Guid ChallengeId, string Code);

public sealed record LoginTotpEnrollRequest(Guid ChallengeId);

public sealed record LoginTotpEnrollCompleteRequest(Guid ChallengeId, string Code);

public sealed record LoginTotpEnrollBeginResponse(Guid ChallengeId, string Secret, string OtpAuthUri);

public sealed record PasskeyRegisterBeginRequest(string? Name);

public sealed record PasskeyRegisterBeginResponse(string CeremonyId, JsonElement Options);

public sealed record PasskeyRegisterCompleteRequest(string CeremonyId, JsonElement Attestation, string? Name);

public sealed record PasskeyLoginBeginRequest(string? UserName);

public sealed record PasskeyLoginBeginResponse(string CeremonyId, JsonElement Options);

public sealed record PasskeyLoginCompleteRequest(string CeremonyId, JsonElement Assertion);

public sealed record PasskeyUpdateRequest(string Name);
