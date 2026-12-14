using Cardo.Shared.Abstractions;
using Microsoft.EntityFrameworkCore;

namespace Cardo.GatewayControl.Infrastructure;

/// <summary>
/// 把 PostgreSQL 的 xmin 系统列作为乐观并发令牌。响应输出 base64(4 字节)，
/// 更新时写回 OriginalValue，SaveChanges 冲突由 Npgsql 抛出。
/// </summary>
public static class RowVersion
{
    public static string? Read(Cardo.Data.CardoDbContext db, object entity)
    {
        var entry = db.Entry(entity);
        var value = entry.Property("xmin").CurrentValue is uint current ? current : 0u;
        return Convert.ToBase64String(BitConverter.GetBytes(value));
    }

    public static void Apply(Cardo.Data.CardoDbContext db, object entity, string? version)
    {
        if (string.IsNullOrWhiteSpace(version))
        {
            throw BusinessErrorException.Invalid("missing_version", "更新请求必须携带 version。");
        }

        byte[] bytes;
        try
        {
            bytes = Convert.FromBase64String(version);
        }
        catch (FormatException)
        {
            throw BusinessErrorException.Invalid("invalid_version", "version 格式不正确。");
        }

        if (bytes.Length != 4)
        {
            throw BusinessErrorException.Invalid("invalid_version", "version 格式不正确。");
        }

        db.Entry(entity).Property("xmin").OriginalValue = BitConverter.ToUInt32(bytes);
    }

    /// <summary>统一把并发冲突翻译成 409，避免各服务各写一套。</summary>
    public static BusinessErrorException Conflict()
        => BusinessErrorException.Conflict("concurrency_conflict", "该记录已被他人修改，请刷新后重试。");
}
