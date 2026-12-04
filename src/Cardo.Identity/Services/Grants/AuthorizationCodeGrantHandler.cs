using Cardo.Data.Entities;
using Cardo.Identity.Settings;
using Cardo.Identity.Models;
using Cardo.Identity.Security;
using Cardo.Identity.Stores;
using Cardo.Platform;
using Cardo.Shared;
using Cardo.Shared.Abstractions;
using Microsoft.AspNetCore.Http;

namespace Cardo.Identity.Services.Grants;

/// <summary>
/// authorization_code 兑换。码一次性、绑定 redirect_uri 与 PKCE；
/// 消费、授权重查、令牌签发与失败回滚在同一个事务内完成。
/// </summary>
public sealed class AuthorizationCodeGrantHandler(
    AuthorizationCodeStore codes,
    SessionStore sessions,
    TokenRevocationStore revocations,
    OidcGrantPolicy policy,
    TokenIssuer issuer,
    InternalTokenService internalTokens,
    TokenGrantTransaction grantTransaction,
    IdpSettingsStore settingsStore,
    UserService users,
    MfaSessionGuard mfaGuard,
    IdpAuditEventWriter audit,
    IClock clock)
{
    public async Task<TokenResponse> HandleAsync(
        OidcClient client,
        IFormCollection form,
        CancellationToken cancellationToken)
    {
        if (!OidcClientTypes.AllowsAuthorizationCode(client.Type))
        {
            throw new OidcTokenException("unauthorized_client", "该客户端不能使用授权码流程。");
        }

        var code = form["code"].ToString();
        var redirectUri = form["redirect_uri"].ToString();
        var verifier = form["code_verifier"].ToString();

        if (string.IsNullOrWhiteSpace(code)
            || string.IsNullOrWhiteSpace(redirectUri)
            || string.IsNullOrWhiteSpace(verifier))
        {
            throw new OidcTokenException("invalid_request", "缺少 code、redirect_uri 或 code_verifier。");
        }

        var codeHash = SecureTokens.Hash(code);
        var existing = await codes.FindAsync(codeHash, cancellationToken)
                       ?? throw new OidcTokenException("invalid_grant", "授权码无效。");

        if (!string.Equals(existing.ClientId, client.ClientId, StringComparison.Ordinal))
        {
            throw new OidcTokenException("invalid_grant", "授权码不属于该客户端。");
        }

        if (existing.UsedAt is not null)
        {
            await revocations.RevokeByFamilyAsync(existing.FamilyId, cancellationToken);
            throw new OidcTokenException("invalid_grant", "授权码已被使用。");
        }

        if (existing.ExpiresAt <= clock.UtcNow)
        {
            throw new OidcTokenException("invalid_grant", "授权码已过期。");
        }

        if (!string.Equals(existing.RedirectUri, redirectUri, StringComparison.Ordinal))
        {
            throw new OidcTokenException("invalid_grant", "redirect_uri 与授权请求不一致。");
        }

        if (!PkceValidator.ValidateS256(verifier, existing.CodeChallenge))
        {
            throw new OidcTokenException("invalid_grant", "PKCE 校验失败。");
        }

        var resource = form["resource"].ToString();
        if (!string.IsNullOrEmpty(resource)
            && !string.Equals(resource, existing.ResourceIdentifier, StringComparison.Ordinal))
        {
            throw new OidcTokenException("invalid_target", "resource 与授权请求不一致。");
        }

        var sessionSettings = (await settingsStore.GetAsync(cancellationToken)).Security.Session;

        await using var grant = grantTransaction;
        await grant.BeginAsync(cancellationToken);

        // 锁定会话行，使并发注销与本次签发串行化。
        if (!await sessions.LockForGrantAsync(
                existing.Sid,
                requireActive: true,
                sessionSettings.AdminAbsoluteLifetime,
                CardoPermissions.PlatformAdmin,
                grant.ActiveTransaction,
                cancellationToken))
        {
            await grant.RollbackAsync(cancellationToken);
            throw new OidcTokenException("invalid_grant", "关联会话已失效。");
        }

        var redemption = await codes.RedeemAsync(
            codeHash,
            client.ClientId,
            redirectUri,
            grant.ActiveTransaction,
            cancellationToken);

        if (redemption.Record is null)
        {
            if (redemption.Replay)
            {
                // 码重放：先提交族撤销，再返回错误，避免异常回滚把撤销丢掉。
                await revocations.RevokeByFamilyAsync(
                    existing.FamilyId,
                    cancellationToken,
                    grant.ActiveTransaction);
                await grant.CommitAsync(cancellationToken);
            }
            else
            {
                await grant.RollbackAsync(cancellationToken);
            }

            throw new OidcTokenException("invalid_grant", "授权码无效或已被使用。");
        }

        OidcClient currentClient;
        try
        {
            currentClient = await policy.RequireCurrentAuthorizationAsync(
                redemption.Record.ClientId,
                redemption.Record.UserId,
                redemption.Record.ResourceIdentifier,
                TokenIssuer.SplitScopes(redemption.Record.Scope),
                redemption.Record.OfflineAccessGranted,
                cancellationToken);
        }
        catch (OidcTokenException)
        {
            // 授权已被管理端收紧：消费该码并撤销其族，然后拒绝。
            await revocations.RevokeByFamilyAsync(
                redemption.Record.FamilyId,
                cancellationToken,
                grant.ActiveTransaction);
            await grant.CommitAsync(cancellationToken);
            throw;
        }

        // 签发前按当前策略复核会话 AMR；不满足则同时撤销会话与令牌族。
        var session = await sessions.FindActiveAsync(
            redemption.Record.Sid,
            grant.ActiveTransaction,
            cancellationToken);
        var user = await users.FindByIdAsync(redemption.Record.UserId, cancellationToken);

        if (session is null
            || user is null
            || user.Status != UserStatuses.Active
            || !await mfaGuard.IsSatisfiedAsync(user, session.Amr, cancellationToken))
        {
            await revocations.RevokeByFamilyAsync(
                redemption.Record.FamilyId,
                cancellationToken,
                grant.ActiveTransaction);
            await revocations.RevokeBySessionAsync(
                redemption.Record.Sid,
                cancellationToken,
                grant.ActiveTransaction);
            await grant.CommitAsync(cancellationToken);

            await audit.WriteAsync(
                "auth.mfa.token_rejected",
                redemption.Record.UserId,
                user?.UserName,
                "session",
                redemption.Record.Sid.ToString(),
                $$"""{"grant":"authorization_code","clientId":"{{redemption.Record.ClientId}}"}""",
                null,
                cancellationToken);

            throw new OidcTokenException("invalid_grant", "会话不再满足当前的多因素认证要求。");
        }

        var issued = await issuer.IssueForAuthorizationCodeAsync(
            redemption.Record,
            currentClient,
            grant.ActiveTransaction,
            cancellationToken);

        await grant.CommitAsync(cancellationToken);

        // 预烘焙在提交后执行：回滚不会留下孤儿缓存，读取的也是已提交状态。
        await internalTokens.PrebakeAsync(issued.AccessRecord, cancellationToken);
        return issued.Response;
    }
}