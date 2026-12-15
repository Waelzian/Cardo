using Cardo.ArchCheck;

var root = Directory.GetCurrentDirectory();
for (var i = 0; i < args.Length; i++)
{
    switch (args[i])
    {
        case "--root" when i + 1 < args.Length:
            root = Path.GetFullPath(args[++i]);
            break;
        case "--help" or "-h":
            Console.WriteLine("用法：cardo-archcheck [--root <仓库根目录>]");
            Console.WriteLine("阈值：.cs ≤ 300 行，.tsx ≤ 250 行，.ts ≤ 300 行。");
            Console.WriteLine("忽略目录：.git/.mimosa/.zcode/bin/obj/node_modules/dist/wwwroot；.cs 额外忽略 Migrations。");
            return 0;
        default:
            if (!args[i].StartsWith("-", StringComparison.Ordinal))
            {
                root = Path.GetFullPath(args[i]);
                break;
            }

            Console.Error.WriteLine($"未知参数：{args[i]}");
            return 2;
    }
}

if (!Directory.Exists(root))
{
    Console.Error.WriteLine($"目录不存在：{root}");
    return 2;
}

var violations = new List<(string Path, int Lines, LineLimit Limit)>();
var scanned = 0;

foreach (var limit in Rules.LineLimits)
{
    foreach (var file in Rules.EnumerateFiles(root, limit))
    {
        scanned++;
        var lines = Rules.CountLines(file);
        if (lines > limit.MaxLines)
        {
            violations.Add((Path.GetRelativePath(root, file), lines, limit));
        }
    }
}

if (violations.Count == 0)
{
    Console.WriteLine($"ArchCheck 通过：扫描 {scanned} 个文件，未发现超过阈值的源文件。");
    return 0;
}

foreach (var violation in violations
             .OrderByDescending(x => x.Lines - x.Limit.MaxLines)
             .ThenBy(x => x.Path, StringComparer.Ordinal))
{
    Console.WriteLine($"{violation.Path}:{violation.Lines} (上限 {violation.Limit.MaxLines}，{violation.Limit.Label})");
}

Console.Error.WriteLine($"ArchCheck 失败：{violations.Count} 个文件超过行数阈值。");
return 1;
