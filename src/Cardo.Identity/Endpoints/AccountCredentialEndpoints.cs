using System.Security.Claims;
using Cardo.Identity.Contracts;
using Cardo.Identity.Security;
using Cardo.Platform.Security;
using Cardo.Identity.Services;
using Cardo.Identity.Stores;
using Cardo.Shared;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using StoreStepUpMethods = Cardo.Identity.Stores.StepUpMethods;

namespace Cardo.Identity.Endpoints;

/// <summary>账户的 step-up、TOTP 与通行密钥管理。</summary>
public static partial class AccountCredentialEndpoints
{
    public static void MapAccountCredentialEndpoints(this IEndpointRouteBuilder app)
    {
        // 门户用会话；控制面 BFF 用首方面板令牌，二者都映射到同一个 IdP 会话。
        var group = app.MapGroup("/api/account")
            .RequireAuthorization(CardoDefaults.AccountPanelPolicy);

        group.MapGet("/step-up/methods", GetStepUpMethodsAsync);
        group.MapGet("/step-up/return-origins", GetStepUpReturnOriginsAsync);
        group.MapPost("/step-up/passkey/begin", BeginStepUpPasskeyAsync);
        group.MapPost("/step-up", StepUpAsync)
            .RequireRateLimiting(AccountRateLimitPolicies.StepUp);

        group.MapPost("/mfa/totp/begin", BeginTotpAsync);
        group.MapPost("/mfa/totp/confirm", ConfirmTotpAsync)
            .RequireSensitiveOperation(SensitiveOperationLevels.Reauth, platformOnly: false);
        group.MapDelete("/mfa/totp", RemoveTotpAsync)
            .RequireSensitiveOperation(SensitiveOperationLevels.Reauth, platformOnly: false);

        group.MapGet("/mfa/recovery-codes", GetRecoveryCodesAsync);
        group.MapPost("/mfa/recovery-codes/regenerate", RegenerateRecoveryCodesAsync)
            .RequireSensitiveOperation(SensitiveOperationLevels.Reauth, platformOnly: false);

        group.MapGet("/passkeys", GetPasskeysAsync);
        group.MapPost("/passkeys/begin", BeginPasskeyAsync);
        group.MapPost("/passkeys/complete", CompletePasskeyAsync)
            .RequireSensitiveOperation(SensitiveOperationLevels.Reauth, platformOnly: false);
        group.MapPut("/passkeys/{id:guid}", RenamePasskeyAsync);
        group.MapDelete("/passkeys/{id:guid}", DeletePasskeyAsync)
            .RequireSensitiveOperation(SensitiveOperationLevels.Reauth, platformOnly: false);
    }

    private static string Scope(Guid userId) => $"user:{userId:D}";

    private static IResult Validation(string field, string message)
        => Results.ValidationProblem(new Dictionary<string, string[]> { [field] = [message] });
}
