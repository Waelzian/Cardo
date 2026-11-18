namespace Mc609.Management.Contracts;

public sealed record SecuritySettingsResponse(
    bool SelfRegistrationEnabled,
    int PasswordMinLength,
    bool PasswordRequireLetter,
    bool PasswordRequireDigit,
    bool PasswordRevokeOtherSessions,
    string MfaPolicy,
    bool MfaPasskeySatisfies,
    bool MfaTotpEnabled,
    bool MfaPasskeyEnabled,
    int LockoutMaxAttempts,
    int LockoutDurationMinutes,
    int SessionLifetimeHours,
    int SessionAbsoluteLifetimeHours,
    int SessionAdminAbsoluteLifetimeHours,
    int SessionStepUpWindowMinutes,
    int InvitationLifetimeHours,
    int EmailVerificationLifetimeHours);

public sealed record UpdateSecuritySettingsRequest(
    bool SelfRegistrationEnabled,
    int PasswordMinLength,
    bool PasswordRequireLetter,
    bool PasswordRequireDigit,
    bool PasswordRevokeOtherSessions,
    string MfaPolicy,
    bool MfaPasskeySatisfies,
    bool MfaTotpEnabled,
    bool MfaPasskeyEnabled,
    int LockoutMaxAttempts,
    int LockoutDurationMinutes,
    int SessionLifetimeHours,
    int SessionAbsoluteLifetimeHours,
    int SessionAdminAbsoluteLifetimeHours,
    int SessionStepUpWindowMinutes,
    int InvitationLifetimeHours,
    int EmailVerificationLifetimeHours);

/// <summary>未登录页面可读取的策略摘要，仅暴露与输入校验相关的部分。</summary>
public sealed record PublicSecurityPolicyResponse(
    bool SelfRegistrationEnabled,
    bool EmailDeliveryAvailable,
    int PasswordMinLength,
    bool PasswordRequireLetter,
    bool PasswordRequireDigit,
    string MfaPolicy,
    bool TotpEnabled,
    bool PasskeyEnabled);
