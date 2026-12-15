namespace Cardo.ArchCheck;

internal sealed record LineLimit(string Extension, int MaxLines, string Label);

internal static class Rules
{
    public static readonly LineLimit[] LineLimits =
    [
        new(".cs", 300, "C# 源文件"),
        new(".tsx", 250, "TSX 页面/组件"),
        new(".ts", 300, "TypeScript 源文件"),
    ];

    private static readonly HashSet<string> SkippedDirectories = new(StringComparer.OrdinalIgnoreCase)
    {
        ".git",
        ".mimosa",
        ".zcode",
        "bin",
        "obj",
        "node_modules",
        "dist",
        "wwwroot",
    };

    public static IEnumerable<string> EnumerateFiles(string root, LineLimit limit)
    {
        var pending = new Stack<string>();
        pending.Push(root);

        while (pending.Count > 0)
        {
            var directory = pending.Pop();
            string[] files;
            string[] subdirectories;

            try
            {
                files = Directory.GetFiles(directory);
                subdirectories = Directory.GetDirectories(directory);
            }
            catch (IOException)
            {
                continue;
            }
            catch (UnauthorizedAccessException)
            {
                continue;
            }

            foreach (var file in files)
            {
                if (string.Equals(Path.GetExtension(file), limit.Extension, StringComparison.OrdinalIgnoreCase))
                {
                    yield return file;
                }
            }

            foreach (var subdirectory in subdirectories)
            {
                var info = new DirectoryInfo(subdirectory);
                if (info.Attributes.HasFlag(FileAttributes.ReparsePoint))
                {
                    continue;
                }

                if (SkippedDirectories.Contains(info.Name))
                {
                    continue;
                }

                if (limit.Extension == ".cs"
                    && string.Equals(info.Name, "Migrations", StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                pending.Push(subdirectory);
            }
        }
    }

    public static int CountLines(string path)
    {
        var lines = 0;
        using var reader = new StreamReader(path);
        while (reader.ReadLine() is not null)
        {
            lines++;
        }

        return lines;
    }
}
