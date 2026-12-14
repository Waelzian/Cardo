namespace Cardo.Shared;

/// <summary>服务器面板高危写端点的限流策略名。策略本体由 Host 注册。</summary>
public static class ServerRateLimitPolicies
{
    /// <summary>单台命令下发：避免脚本化批量刷命令。</summary>
    public const string CommandCreate = "servers-command-create";

    /// <summary>批量任务创建：一次可展开大量子命令，单独收紧。</summary>
    public const string TaskCreate = "servers-task-create";

    /// <summary>文件上传/覆盖：占用代理带宽与磁盘。</summary>
    public const string FileUpload = "servers-file-upload";

    /// <summary>终端 ticket 签发：每次签发都会建立可交互会话。</summary>
    public const string TerminalTicket = "servers-terminal-ticket";
}
