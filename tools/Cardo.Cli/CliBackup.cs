using System.Text.Json;

namespace Cardo.Cli;

/// <summary>平台底座（控制库、身份库与可选密钥环）的备份、校验与恢复命令。</summary>
public static class CliBackup
{
    private const string ControlDumpName = "cardo.dump";
    private const string IdpDumpName = "cardo_idp.dump";
    private const string ManifestName = "manifest.json";

    public static async Task<int> RunAsync(CliOptions options) => options.Command switch
    {
        "create" => await CreateAsync(options),
        "verify" => await VerifyAsync(options),
        "restore" => await RestoreAsync(options),
        _ => throw new CliUsageException(CliOptions.Usage),
    };

    private static async Task<int> CreateAsync(CliOptions options)
    {
        var outDir = Require(options, "out");
        var outFull = Path.GetFullPath(outDir);
        var force = options.Has("force");

        if (Directory.Exists(outFull) && Directory.EnumerateFileSystemEntries(outFull).Any() && !force)
        {
            throw new CliUsageException($"输出目录非空：{outFull}；若确认覆盖请加 --force。");
        }

        var controlConn = CliBackupSupport.ParseConnection(
            options.Get("connection"),
            "ConnectionStrings__Default",
            "Host=localhost;Port=5432;Database=cardo;Username=cardo");
        var idpConn = CliBackupSupport.ParseConnection(
            options.Get("idp-connection"),
            "ConnectionStrings__Idp",
            "Host=localhost;Port=5432;Database=cardo_idp;Username=cardo");

        var pgDump = options.Get("pg-dump");
        var pgContainer = options.Get("pg-container");
        var containerCli = ResolveContainerCli(options);
        var includeKeys = options.Has("include-keys");

        Directory.CreateDirectory(outFull);

        var controlDumpPath = Path.Combine(outFull, ControlDumpName);
        var idpDumpPath = Path.Combine(outFull, IdpDumpName);

        await CliBackupSupport.RunPgDumpAsync(controlConn, controlDumpPath, pgDump, pgContainer, containerCli);
        await CliBackupSupport.RunPgDumpAsync(idpConn, idpDumpPath, pgDump, pgContainer, containerCli);

        var keysIncluded = false;
        if (includeKeys)
        {
            var keysSource = CliBackupSupport.ResolveKeysPath(options);
            if (!Directory.Exists(keysSource))
            {
                throw new InvalidOperationException($"找不到 Data Protection 密钥环目录：{keysSource}");
            }

            CliBackupSupport.CopyDirectory(keysSource, Path.Combine(outFull, "keys"));
            keysIncluded = true;
        }

        var entries = new List<BackupFileEntry>();
        foreach (var file in Directory.EnumerateFiles(outFull, "*", SearchOption.AllDirectories)
                     .OrderBy(x => x, StringComparer.Ordinal))
        {
            var rel = Path.GetRelativePath(outFull, file).Replace(Path.DirectorySeparatorChar, '/');
            if (string.Equals(rel, ManifestName, StringComparison.Ordinal))
            {
                continue;
            }

            var info = new FileInfo(file);
            var sha = await CliBackupSupport.ComputeSha256Async(file);
            entries.Add(new BackupFileEntry(rel, info.Length, sha));
        }

        var manifest = new BackupManifest(
            SchemaVersion: 1,
            CreatedAtUtc: DateTimeOffset.UtcNow,
            ControlDatabase: controlConn.Database!,
            IdpDatabase: idpConn.Database!,
            IncludesKeys: keysIncluded,
            Files: entries);

        var manifestPath = Path.Combine(outFull, ManifestName);
        await File.WriteAllTextAsync(
            manifestPath,
            JsonSerializer.Serialize(manifest, CliBackupSupport.JsonOptions));

        Console.WriteLine($"备份完成：{outFull}（共 {entries.Count} 个文件，含密钥环：{(keysIncluded ? "是" : "否")}）");
        return 0;
    }

    private static async Task<int> VerifyAsync(CliOptions options)
    {
        var dir = Path.GetFullPath(Require(options, "dir"));
        var manifest = await VerifyDirectoryAsync(dir);
        Console.WriteLine(
            $"校验通过：{dir}（时间 {manifest.CreatedAtUtc:O}，文件 {manifest.Files.Count} 个）");
        return 0;
    }

    private static async Task<int> RestoreAsync(CliOptions options)
    {
        var dir = Path.GetFullPath(Require(options, "dir"));
        if (!options.Has("confirm"))
        {
            throw new CliUsageException("恢复操作会覆盖目标数据库，请显式传入 --confirm 确认。");
        }

        var manifest = await VerifyDirectoryAsync(dir);

        var controlConn = CliBackupSupport.ParseConnection(
            options.Get("connection"),
            "ConnectionStrings__Default",
            "Host=localhost;Port=5432;Database=cardo;Username=cardo");
        var idpConn = CliBackupSupport.ParseConnection(
            options.Get("idp-connection"),
            "ConnectionStrings__Idp",
            "Host=localhost;Port=5432;Database=cardo_idp;Username=cardo");

        var pgRestore = options.Get("pg-restore");
        var pgContainer = options.Get("pg-container");
        var containerCli = ResolveContainerCli(options);

        var controlDump = Path.Combine(dir, ControlDumpName);
        var idpDump = Path.Combine(dir, IdpDumpName);

        await CliBackupSupport.RunPgRestoreAsync(controlConn, controlDump, pgRestore, pgContainer, containerCli);
        await CliBackupSupport.RunPgRestoreAsync(idpConn, idpDump, pgRestore, pgContainer, containerCli);

        var restoredKeys = false;
        if (options.Has("restore-keys"))
        {
            if (!manifest.IncludesKeys)
            {
                throw new InvalidOperationException("该备份未包含密钥环（includesKeys=false）。");
            }

            var keysBackupDir = Path.Combine(dir, "keys");
            var keysTarget = CliBackupSupport.ResolveKeysPath(options);
            CliBackupSupport.CopyDirectory(keysBackupDir, keysTarget);
            restoredKeys = true;
        }

        Console.WriteLine($"恢复完成：控制库 {controlConn.Database}、身份库 {idpConn.Database}（密钥环：{(restoredKeys ? "已恢复" : "未恢复")}）。");
        return 0;
    }

    private static async Task<BackupManifest> VerifyDirectoryAsync(string dirFull)
    {
        if (!Directory.Exists(dirFull))
        {
            throw new InvalidOperationException($"备份目录不存在：{dirFull}");
        }

        var manifestPath = Path.Combine(dirFull, ManifestName);
        if (!File.Exists(manifestPath))
        {
            throw new InvalidOperationException($"缺少备份清单：{manifestPath}");
        }

        var json = await File.ReadAllTextAsync(manifestPath);
        var manifest = JsonSerializer.Deserialize<BackupManifest>(json, CliBackupSupport.JsonOptions)
            ?? throw new InvalidOperationException("无法解析 manifest.json。");

        if (manifest.SchemaVersion != 1 || manifest.Files.Count == 0)
        {
            throw new InvalidOperationException("manifest.json 版本不受支持或文件列表为空。");
        }

        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var entry in manifest.Files)
        {
            var fullPath = CliBackupSupport.ResolveSafeChild(dirFull, entry.RelativePath);
            if (!File.Exists(fullPath))
            {
                throw new InvalidOperationException($"备份文件缺失：{entry.RelativePath}");
            }

            var info = new FileInfo(fullPath);
            if (info.Length != entry.Bytes)
            {
                throw new InvalidOperationException(
                    $"文件大小不匹配：{entry.RelativePath}（期望 {entry.Bytes}，实际 {info.Length}）");
            }

            var actualSha = await CliBackupSupport.ComputeSha256Async(fullPath);
            if (!string.Equals(actualSha, entry.Sha256, StringComparison.OrdinalIgnoreCase))
            {
                throw new InvalidOperationException($"SHA-256 校验失败：{entry.RelativePath}");
            }

            seen.Add(entry.RelativePath);
        }

        if (!seen.Contains(ControlDumpName) || !seen.Contains(IdpDumpName))
        {
            throw new InvalidOperationException($"清单缺少核心库备份（{ControlDumpName} / {IdpDumpName}）。");
        }

        return manifest;
    }

    private static string ResolveContainerCli(CliOptions options)
    {
        var cli = (options.Get("container-cli") ?? "docker").Trim().ToLowerInvariant();
        if (cli is not ("docker" or "podman"))
        {
            throw new CliUsageException("--container-cli 只能是 docker 或 podman。");
        }

        return cli;
    }

    private static string Require(CliOptions options, string name)
    {
        var value = options.Get(name);
        if (string.IsNullOrWhiteSpace(value))
        {
            throw new CliUsageException($"缺少 --{name}。\n\n{CliOptions.Usage}");
        }

        return value;
    }
}
