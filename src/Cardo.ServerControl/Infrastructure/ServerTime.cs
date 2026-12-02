namespace Cardo.ServerControl.Infrastructure;

/// <summary>
/// Dapper 读取 <c>timestamptz</c> 时 Npgsql 返回 <see cref="DateTime"/>（UTC），
/// 对外契约统一用 <see cref="DateTimeOffset"/>；这里集中做一次显式转换。
/// </summary>
public static class ServerTime
{
    public static DateTimeOffset ToOffset(DateTime value)
        => new(DateTime.SpecifyKind(value, DateTimeKind.Utc));

    public static DateTimeOffset? ToOffset(DateTime? value)
        => value is { } actual ? ToOffset(actual) : null;
}
