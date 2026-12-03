using System.Text.Json;

namespace Cardo.Identity.Contracts;

public sealed record LoginTotpVerifyRequest(Guid ChallengeId, string Code);

public sealed record LoginRecoveryVerifyRequest(Guid ChallengeId, string Code);

public sealed record LoginPasskeyBeginRequest(Guid ChallengeId);

public sealed record LoginPasskeyVerifyRequest(Guid ChallengeId, string CeremonyId, JsonElement Assertion);

public sealed record LoginPasskeyEnrollBeginRequest(Guid ChallengeId, string? Name);

public sealed record LoginPasskeyEnrollCompleteRequest(
    Guid ChallengeId,
    string CeremonyId,
    JsonElement Attestation,
    string? Name);

public sealed record LoginTotpEnrollRequest(Guid ChallengeId);

public sealed record LoginTotpEnrollCompleteRequest(Guid ChallengeId, string Code);

public sealed record LoginTotpEnrollBeginResponse(Guid ChallengeId, string Secret, string OtpAuthUri);

public sealed record PasskeyLoginBeginRequest(string? UserName);

public sealed record PasskeyLoginBeginResponse(string CeremonyId, JsonElement Options);

public sealed record PasskeyLoginCompleteRequest(string CeremonyId, JsonElement Assertion);
