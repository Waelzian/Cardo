using System.Text.Json;
using Cardo.Data;
using Cardo.Data.Entities;
using Cardo.Identity.Security.WebAuthn;
using Cardo.Shared.Abstractions;
using Fido2NetLib;
using Fido2NetLib.Objects;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Cardo.Identity.Services;

/// <summary>登录、step-up 与 MFA 验证共用的 WebAuthn 断言校验。</summary>
public sealed class PasskeyAssertionVerifier(
    CardoDbContext db,
    Fido2ServerFactory serverFactory,
    ILogger<PasskeyAssertionVerifier> logger,
    IClock clock)
{
    /// <summary>按存储的公钥校验断言并推进签名计数器。</summary>
    public async Task VerifyAsync(
        User user,
        Passkey passkey,
        AssertionOptions options,
        AuthenticatorAssertionRawResponse response,
        CancellationToken cancellationToken)
    {
        var server = await serverFactory.CreateAsync(cancellationToken);

        VerifyAssertionResult result;
        try
        {
            result = await server.Fido2.MakeAssertionAsync(
                new MakeAssertionParams
                {
                    AssertionResponse = response,
                    OriginalOptions = options,
                    StoredPublicKey = passkey.PublicKey,
                    StoredSignatureCounter = (uint)passkey.SignCount,
                    IsUserHandleOwnerOfCredentialIdCallback = (args, _) =>
                        Task.FromResult(
                            args.UserHandle is null
                            || args.UserHandle.AsSpan().SequenceEqual(user.Id.ToByteArray())),
                },
                cancellationToken);
        }
        catch (Fido2VerificationException ex)
        {
            logger.LogWarning(
                ex,
                "Passkey 断言校验失败：user={UserId} credential={CredentialId}。",
                user.Id,
                Convert.ToHexString(passkey.CredentialId));
            throw BusinessErrorException.Invalid("passkey_rejected", "通行密钥校验失败。");
        }

        passkey.SignCount = result.SignCount;
        passkey.LastUsedAt = clock.UtcNow;
        await db.SaveChangesAsync(cancellationToken);
    }

    public static AuthenticatorAssertionRawResponse Deserialize(JsonElement element)
    {
        try
        {
            return element.Deserialize<AuthenticatorAssertionRawResponse>(
                       new JsonSerializerOptions(JsonSerializerDefaults.Web))
                   ?? throw new JsonException("空响应");
        }
        catch (JsonException)
        {
            throw BusinessErrorException.Invalid("invalid_response", "请求格式不正确。");
        }
    }
}
