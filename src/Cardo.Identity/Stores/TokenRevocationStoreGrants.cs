using Dapper;
using Cardo.Shared;
using Cardo.Shared.Abstractions;
using Microsoft.Extensions.Logging;
using Npgsql;

namespace Cardo.Identity.Stores;

public sealed partial class TokenRevocationStore
{
    private Task RevokeFamiliesAsync(
        string predicate,
        object parameters,
        CancellationToken cancellationToken,
        NpgsqlTransaction? transaction)
        => ExecuteAsync(
            [RevokeFamilyAccess, RevokeFamilyRefresh],
            predicate,
            parameters,
            cancellationToken,
            transaction);

    /// <summary>用户拒绝离线访问时，撤销该客户端下的 refresh token。</summary>
    public Task RevokeRefreshByUserClientAsync(
        Guid userId,
        string clientId,
        CancellationToken cancellationToken,
        NpgsqlTransaction? transaction = null)
        => ExecuteAsync(
            [RevokeRefresh],
            "user_id = @userId AND client_id = @clientId",
            new { userId, clientId },
            cancellationToken,
            transaction);

    /// <summary>
    /// 用户撤销某个资源的离线访问时，只撤销该资源的 refresh token；
    /// resourceIdentifier 为空表示平台级离线同意（refresh_token.resource_identifier IS NULL）。
    /// </summary>
    public Task RevokeRefreshByUserClientResourceAsync(
        Guid userId,
        string clientId,
        string? resourceIdentifier,
        CancellationToken cancellationToken,
        NpgsqlTransaction? transaction = null)
        => ExecuteAsync(
            [RevokeRefresh],
            resourceIdentifier is null
                ? "user_id = @userId AND client_id = @clientId AND resource_identifier IS NULL"
                : "user_id = @userId AND client_id = @clientId AND resource_identifier = @resourceIdentifier",
            new { userId, clientId, resourceIdentifier },
            cancellationToken,
            transaction);

    /// <summary>用户撤销某个客户端的授权时，撤销该客户端下全部令牌与未完成的授权流程。</summary>
    public async Task RevokeByUserClientAsync(
        Guid userId,
        string clientId,
        CancellationToken cancellationToken,
        NpgsqlTransaction? transaction = null)
    {
        await RevokeAllAsync(
            "user_id = @userId AND client_id = @clientId",
            new { userId, clientId },
            cancellationToken,
            transaction);

        await internalTokenCache.RemoveByUserAsync(userId, cancellationToken);
        await internalTokenCache.RemoveByClientAsync(clientId, cancellationToken);
    }

    public async Task RevokeAccessTokenAsync(
        string tokenHash,
        CancellationToken cancellationToken,
        NpgsqlTransaction? transaction = null)
    {
        await ExecuteAsync(
            [RevokeAccess],
            "token_hash = @tokenHash",
            new { tokenHash },
            cancellationToken,
            transaction);

        await internalTokenCache.RemoveAsync(tokenHash, cancellationToken);
    }

    private Task RevokeAllAsync(
        string predicate,
        object parameters,
        CancellationToken cancellationToken,
        NpgsqlTransaction? transaction)
        => ExecuteAsync(
            [RevokeAccess, RevokeRefresh, ExpireCodes, ExpireRequests, ExpireDeviceCodes],
            predicate,
            parameters,
            cancellationToken,
            transaction);
}
