namespace Cardo.ServerControl.Infrastructure;

/// <summary>列表分页参数：默认 50，服务器/台账最大 100，传输台账最大 200。</summary>
public static class ServerPaging
{
    public const int DefaultLimit = 50;
    public const int MaxLimit = 100;
    public const int MaxTransferLimit = 200;

    public static int Normalize(int? limit, int max = MaxLimit)
        => Math.Clamp(limit ?? DefaultLimit, 1, max);

    /// <summary>按 limit+1 取行后计算下一页游标；传入的列表需按降序排列。</summary>
    public static string? NextCursor<T>(
        IReadOnlyList<T> rows,
        int limit,
        Func<T, DateTimeOffset> timestamp,
        Func<T, Guid> id)
    {
        if (rows.Count <= limit)
        {
            return null;
        }

        var last = rows[limit - 1];
        return ServerCursor.Encode(timestamp(last), id(last));
    }
}
