namespace Cardo.Cli;

/// <summary>只解析本项目需要的少量参数；未知参数直接报错，避免拼写错误被静默忽略。</summary>
public sealed record CliOptions(
    string Group,
    string Command,
    IReadOnlyDictionary<string, string> Values,
    IReadOnlySet<string> Flags,
    string? Action = null)
{
    public string? Get(string name)
        => Values.TryGetValue(name, out var value) ? value : null;

    public bool Has(string name) => Flags.Contains(name) || Values.ContainsKey(name);

    public static CliOptions Parse(string[] args)
    {
        if (args.Length < 1)
        {
            throw new CliUsageException(Usage);
        }

        var values = new Dictionary<string, string>(StringComparer.Ordinal);
        var flags = new HashSet<string>(StringComparer.Ordinal);

        // 单段命令（bootstrap/doctor）没有子命令；admin/security 使用 <组> <命令>；
        // admin breakglass rotate|disable|enable 额外携带动作段。
        var hasCommand = args.Length >= 2
                         && !args[1].StartsWith("--", StringComparison.Ordinal);
        var group = args[0].ToLowerInvariant();
        var command = hasCommand ? args[1].ToLowerInvariant() : group;
        var startIndex = hasCommand ? 2 : 1;
        string? action = null;

        if (group == "admin" && command == "breakglass"
            && args.Length >= 3 && !args[2].StartsWith("--", StringComparison.Ordinal))
        {
            action = args[2].ToLowerInvariant();
            startIndex = 3;
        }

        for (var index = startIndex; index < args.Length; index++)
        {
            var token = args[index];
            if (!token.StartsWith("--", StringComparison.Ordinal) || token.Length == 2)
            {
                throw new CliUsageException($"无法识别的参数：{token}\n\n{Usage}");
            }

            var name = token[2..];
            if (index + 1 < args.Length && !args[index + 1].StartsWith("--", StringComparison.Ordinal))
            {
                values[name] = args[++index];
            }
            else
            {
                flags.Add(name);
            }
        }

        return new CliOptions(group, command, values, flags, action);
    }

    public const string Usage = """
        用法：
          cardo bootstrap [--out <目录>] [--control-url <origin>] [--idp-url <origin>]
                          [--idp-internal-url <origin>] [--gateway-resolve-url <url>] [--force]
          cardo doctor [--file <env 文件>] [--online] [--production] [--allow-loopback-resolve]
          cardo backup create --out <目录> [--include-keys] [--keys-path <目录>] [--connection <控制库连接串>]
                              [--idp-connection <身份库连接串>] [--pg-dump <路径>] [--pg-container <容器名>] [--container-cli docker|podman] [--force]
          cardo backup verify --dir <备份目录>
          cardo backup restore --dir <备份目录> --confirm [--restore-keys] [--keys-path <目录>] [--connection <控制库连接串>]
                               [--idp-connection <身份库连接串>] [--pg-restore <路径>] [--pg-container <容器名>] [--container-cli docker|podman]
          cardo admin reset-mfa --user <登录名> [--connection <连接串>]
          cardo admin create-user --user <登录名> --password <口令> [--display <显示名>] [--role <角色名,...>] [--connection <连接串>]
          cardo admin unlock --user <登录名> [--connection <连接串>]
          cardo admin repair-panel-client [--connection <连接串>]
          cardo admin recover-setup [--platform-name <名称>] [--stdin] [--connection <连接串>]
          cardo admin breakglass rotate [--stdin] [--connection <连接串>]
          cardo admin breakglass disable [--connection <连接串>]
          cardo admin breakglass enable [--connection <连接串>]
          cardo security mfa --disable totp|passkey --force --reason <原因> [--connection <连接串>]
          cardo security mfa --enable totp|passkey --reason <原因> [--connection <连接串>]

        连接串由 --connection 或环境变量 ConnectionStrings__Idp / ConnectionStrings__Default 提供。
        仅在控制面主机执行；不接受远程调用。
        """;
}

public sealed class CliUsageException(string message) : Exception(message);
