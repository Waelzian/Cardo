using Cardo.Data;
using Cardo.Shared.Abstractions;

namespace Cardo.Certificates.Infrastructure;

/// <summary>证书中心的 PostgreSQL xmin 乐观并发版本。</summary>
public static class CertificateRowVersion
{
    public static string? Read(CardoDbContext db, object entity)
    {
        var entry = db.Entry(entity);
        var value = entry.Property("xmin").CurrentValue is uint current ? current : 0u;
        return Convert.ToBase64String(BitConverter.GetBytes(value));
    }

    public static void Apply(CardoDbContext db, object entity, string? version)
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

    public static BusinessErrorException Conflict()
        => BusinessErrorException.Conflict("concurrency_conflict", "该记录已被他人修改，请刷新后重试。");
}
