namespace Cardo.Identity.Contracts;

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

public sealed record PublicSecurityPolicyResponse(
    bool SelfRegistrationEnabled,
    bool EmailDeliveryAvailable,
    int PasswordMinLength,
    bool PasswordRequireLetter,
    bool PasswordRequireDigit,
    string MfaPolicy,
    bool TotpEnabled,
    bool PasskeyEnabled);
