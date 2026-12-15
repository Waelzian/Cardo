using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace Cardo.Data;

/// <summary>把数据库约束冲突翻译成可判断的信号，避免各服务各写一套解析。</summary>
public static class DbErrors
{
    public static bool IsUniqueViolation(Exception exception, out string? constraintName)
    {
        constraintName = null;

        if (exception is DbUpdateException { InnerException: PostgresException inner })
        {
            exception = inner;
        }

        if (exception is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation } postgres)
        {
            constraintName = postgres.ConstraintName;
            return true;
        }

        return false;
    }

    public static bool IsForeignKeyViolation(Exception exception)
    {
        if (exception is DbUpdateException { InnerException: PostgresException inner })
        {
            exception = inner;
        }

        return exception is PostgresException { SqlState: PostgresErrorCodes.ForeignKeyViolation };
    }
}
