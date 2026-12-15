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

public static partial class AccountCredentialEndpoints
{
    private static async Task<IResult> GetPasskeysAsync(
        ClaimsPrincipal principal,
        PasskeyService passkeys,
        CancellationToken cancellationToken)
    {
        var userId = principal.GetUserId();
        if (userId is null)
        {
            return Results.Unauthorized();
        }

        var rows = await passkeys.ListAsync(userId.Value, cancellationToken);
        return Results.Ok(rows.Select(AccountContractMapper.ToResponse).ToList());
    }

    private static async Task<IResult> BeginPasskeyAsync(
        PasskeyRegisterBeginRequest request,
        ClaimsPrincipal principal,
        UserService users,
        PasskeyRegistrationService registrations,
        CancellationToken cancellationToken)
    {
        var user = await AccountUser.LoadActiveAsync(principal, users, cancellationToken);
        if (user is null)
        {
            return Results.Unauthorized();
        }

        var options = await registrations.BeginAsync(
            user,
            PasskeyCeremonyPurpose.Register,
            null,
            request.Name,
            cancellationToken);

        return Results.Ok(new PasskeyRegisterBeginResponse(
            options.CeremonyId,
            PasskeyEndpoints.ParseOptions(options.OptionsJson)));
    }

    private static async Task<IResult> CompletePasskeyAsync(
        PasskeyRegisterCompleteRequest request,
        ClaimsPrincipal principal,
        UserService users,
        PasskeyRegistrationService registrations,
        CancellationToken cancellationToken)
    {
        var user = await AccountUser.LoadActiveAsync(principal, users, cancellationToken);
        if (user is null)
        {
            return Results.Unauthorized();
        }

        var result = await registrations.CompleteAsync(
            user,
            PasskeyCeremonyPurpose.Register,
            null,
            request.CeremonyId,
            request.Attestation,
            request.Name,
            cancellationToken);

        return Results.Ok(new PasskeyRegisterCompleteResponse(
            AccountContractMapper.ToResponse(result.Passkey),
            result.RecoveryCodes));
    }

    private static async Task<IResult> RenamePasskeyAsync(
        Guid id,
        PasskeyUpdateRequest request,
        ClaimsPrincipal principal,
        UserService users,
        PasskeyService passkeys,
        CancellationToken cancellationToken)
    {
        var user = await AccountUser.LoadActiveAsync(principal, users, cancellationToken);
        if (user is null)
        {
            return Results.Unauthorized();
        }

        var passkey = await passkeys.RenameAsync(user, id, request.Name, cancellationToken);
        return Results.Ok(AccountContractMapper.ToResponse(passkey));
    }

    private static async Task<IResult> DeletePasskeyAsync(
        Guid id,
        ClaimsPrincipal principal,
        UserService users,
        PasskeyService passkeys,
        CancellationToken cancellationToken)
    {
        var user = await AccountUser.LoadActiveAsync(principal, users, cancellationToken);
        if (user is null)
        {
            return Results.Unauthorized();
        }

        await passkeys.RemoveAsync(user, id, cancellationToken);
        return Results.NoContent();
    }
}
