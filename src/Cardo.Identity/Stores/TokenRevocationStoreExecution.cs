using Dapper;
using Cardo.Shared;
using Cardo.Shared.Abstractions;
using Microsoft.Extensions.Logging;
using Npgsql;

namespace Cardo.Identity.Stores;

public sealed partial class TokenRevocationStore
{
    private async Task<T?> QueryScalarAsync<T>(
        string sql,
        object parameters,
        CancellationToken cancellationToken,
        NpgsqlTransaction? transaction)
    {
        if (transaction is not null)
        {
            return await transaction.Connection!.QuerySingleOrDefaultAsync<T>(new CommandDefinition(
                sql,
                parameters,
                transaction,
                cancellationToken: cancellationToken));
        }

        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        return await connection.QuerySingleOrDefaultAsync<T>(new CommandDefinition(
            sql,
            parameters,
            cancellationToken: cancellationToken));
    }

    private async Task<List<T>> QueryListAsync<T>(
        string sql,
        object parameters,
        CancellationToken cancellationToken,
        NpgsqlTransaction? transaction)
    {
        if (transaction is not null)
        {
            return (await transaction.Connection!.QueryAsync<T>(new CommandDefinition(
                sql,
                parameters,
                transaction,
                cancellationToken: cancellationToken))).ToList();
        }

        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        return (await connection.QueryAsync<T>(new CommandDefinition(
            sql,
            parameters,
            cancellationToken: cancellationToken))).ToList();
    }

    private async Task ExecuteAsync(
        IReadOnlyList<string> templates,
        string predicate,
        object parameters,
        CancellationToken cancellationToken,
        NpgsqlTransaction? transaction)
    {
        var revoked = new List<RevokedAccessToken>();

        if (transaction is not null)
        {
            foreach (var template in templates)
            {
                if (IsAccessTokenTemplate(template))
                {
                    revoked.AddRange(await QueryRevokedAsync(
                        template,
                        predicate,
                        parameters,
                        cancellationToken,
                        transaction));
                    continue;
                }

                await transaction.Connection!.ExecuteAsync(new CommandDefinition(
                    string.Format(template, predicate),
                    parameters,
                    transaction,
                    cancellationToken: cancellationToken));
            }

            // 事务调用方可能稍后回滚；墓碑按 fail-closed 处理，宁可拒绝也不让撤销令牌复活。
            await TombstoneAsync(revoked, cancellationToken);
            return;
        }

        await using var connection = await dataSource.OpenConnectionAsync(cancellationToken);
        await using var dbTransaction = await connection.BeginTransactionAsync(cancellationToken);

        foreach (var template in templates)
        {
            if (IsAccessTokenTemplate(template))
            {
                revoked.AddRange(await QueryRevokedAsync(
                    template,
                    predicate,
                    parameters,
                    cancellationToken,
                    dbTransaction));
                continue;
            }

            await connection.ExecuteAsync(new CommandDefinition(
                string.Format(template, predicate),
                parameters,
                dbTransaction,
                cancellationToken: cancellationToken));
        }

        await dbTransaction.CommitAsync(cancellationToken);
        await TombstoneAsync(revoked, cancellationToken);
    }

    private static bool IsAccessTokenTemplate(string template)
        => template.Contains("identity.access_tokens", StringComparison.Ordinal);

    private static async Task<List<RevokedAccessToken>> QueryRevokedAsync(
        string template,
        string predicate,
        object parameters,
        CancellationToken cancellationToken,
        NpgsqlTransaction transaction)
    {
        var sql = string.Format(template, predicate) + """

            RETURNING token_hash AS "TokenHash",
                      expires_at AS "ExpiresAt",
                      resource_identifier AS "ResourceIdentifier"
            """;

        var rows = await transaction.Connection!.QueryAsync<RevokedAccessToken>(new CommandDefinition(
            sql,
            parameters,
            transaction,
            cancellationToken: cancellationToken));

        return rows
            .Where(x => x.ResourceIdentifier.StartsWith(
                CardoResourceIdentifiers.Prefix,
                StringComparison.Ordinal))
            .ToList();
    }

    private async Task TombstoneAsync(
        IReadOnlyList<RevokedAccessToken> revoked,
        CancellationToken cancellationToken)
    {
        var now = DateTimeOffset.UtcNow;

        foreach (var row in revoked)
        {
            if (row.ExpiresAt <= now)
            {
                continue;
            }

            try
            {
                await mappings.TombstoneAsync(row.TokenHash, row.ExpiresAt, cancellationToken);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                logger.LogWarning(
                    ex,
                    "撤销墓碑写入失败；resolve 仍会按数据库撤销状态拒绝令牌。token={TokenHint}。",
                    row.TokenHash.Length <= 8 ? row.TokenHash : row.TokenHash[..8]);
            }
        }
    }

    private sealed class RevokedAccessToken
    {
        public string TokenHash { get; set; } = string.Empty;

        public DateTimeOffset ExpiresAt { get; set; }

        public string ResourceIdentifier { get; set; } = string.Empty;
    }
}
