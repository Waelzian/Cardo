using System.Text.Json;

namespace Cardo.Identity.Contracts;

public sealed record LoginTotpVerifyRequest(Guid ChallengeId, string Code);

public sealed record LoginTotpEnrollRequest(Guid ChallengeId);

public sealed record LoginTotpEnrollCompleteRequest(Guid ChallengeId, string Code);

public sealed record LoginTotpEnrollBeginResponse(Guid ChallengeId, string Secret, string OtpAuthUri);

public sealed record PasskeyLoginBeginRequest(string? UserName);

public sealed record PasskeyLoginBeginResponse(string CeremonyId, JsonElement Options);

public sealed record PasskeyLoginCompleteRequest(string CeremonyId, JsonElement Assertion);
