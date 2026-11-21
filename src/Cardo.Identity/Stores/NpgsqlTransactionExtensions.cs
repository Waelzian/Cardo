using Microsoft.EntityFrameworkCore.Storage;
using Npgsql;

namespace Cardo.Identity.Stores;

/// <summary>EF 事务对应的 Npgsql 事务，供跨层 Dapper 写入复用同一连接。</summary>
public static class NpgsqlTransactionExtensions
{
    public static NpgsqlTransaction AsNpgsql(this IDbContextTransaction transaction)
        => (NpgsqlTransaction)transaction.GetDbTransaction();
}