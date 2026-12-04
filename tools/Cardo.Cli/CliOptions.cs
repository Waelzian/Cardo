namespace Cardo.Cli;

/// <summary>只解析本项目需要的少量参数；未知参数直接报错，避免拼写错误被静默忽略。</summary>
public sealed record CliOptions(
    string Group,
    string Command,
    IReadOnlyDictionary<string, string> Values,
    IReadOnlySet<string> Flags)
{
    public string? Get(string name)
        => Values.TryGetValue(name, out var value) ? value : null;

    public bool Has(string name) => Flags.Contains(name) || Values.ContainsKey(name);

    public static CliOptions Parse(string[] args)
    {
        if (args.Length < 2)
        {
            throw new CliUsageException(Usage);
        }

        var values = new Dictionary<string, string>(StringComparer.Ordinal);
        var flags = new HashSet<string>(StringComparer.Ordinal);

        for (var index = 2; index < args.Length; index++)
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

        return new CliOptions(args[0].ToLowerInvariant(), args[1].ToLowerInvariant(), values, flags);
    }

    public const string Usage = """
        用法：
          cardo admin reset-mfa --user <登录名> [--connection <连接串>]
          cardo admin create-user --user <登录名> --password <口令> [--display <显示名>] [--role <角色名,...>] [--connection <连接串>]
          cardo admin unlock --user <登录名> [--connection <连接串>]
          cardo security mfa --disable totp|passkey --force --reason <原因> [--connection <连接串>]
          cardo security mfa --enable totp|passkey --reason <原因> [--connection <连接串>]

        连接串也可通过环境变量 ConnectionStrings__Default 提供。
        仅在控制面主机执行；不接受远程调用。
        """;
}

public sealed class CliUsageException(string message) : Exception(message);
