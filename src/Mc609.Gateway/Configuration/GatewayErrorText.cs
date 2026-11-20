using System.Data.Common;

namespace Mc609.Gateway.Configuration;

/// <summary>
/// 把加载/应用异常转成可进控制台与审计的摘要：只保留可操作信息，
/// 不把连接串、SQL 片段或堆栈带出（完整异常只在日志里）。
/// </summary>
internal static class GatewayErrorText
{
    public static string Describe(Exception ex) => ex switch
    {
        DbException => "快照加载失败：数据库不可用。",
        InvalidOperationException when ex.Message.Contains("schema 版本", StringComparison.Ordinal) => ex.Message,
        _ => ex.Message,
    };
}
