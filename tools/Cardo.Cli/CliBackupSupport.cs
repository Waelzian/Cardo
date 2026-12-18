using System.Diagnostics;
using System.Security.Cryptography;
using System.Text.Json;
using Npgsql;

namespace Cardo.Cli;

internal sealed record BackupManifest(
    int SchemaVersion,
    DateTimeOffset CreatedAtUtc,
    string ControlDatabase,
    string IdpDatabase,
    bool IncludesKeys,
    IReadOnlyList<BackupFileEntry> Files);

internal sealed record BackupFileEntry(
    string RelativePath,
    long Bytes,
    string Sha256);

internal static class CliBackupSupport
{
    public static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        WriteIndented = true,
    };

    public static NpgsqlConnectionStringBuilder ParseConnection(string? explicitValue, string envName, string fallback)
    {
        var raw = !string.IsNullOrWhiteSpace(explicitValue)
            ? explicitValue
            : Environment.GetEnvironmentVariable(envName);
        if (string.IsNullOrWhiteSpace(raw))
        {
            raw = fallback;
        }

        var builder = new NpgsqlConnectionStringBuilder(raw);
        if (string.IsNullOrWhiteSpace(builder.Database))
        {
            throw new InvalidOperationException($"连接串缺少 Database：{envName}");
        }

        return builder;
    }

    public static string ResolveKeysPath(CliOptions options)
    {
        var explicitPath = options.Get("keys-path");
        if (!string.IsNullOrWhiteSpace(explicitPath))
        {
            return Path.GetFullPath(explicitPath);
        }

        var envPath = Environment.GetEnvironmentVariable("DataProtection__KeysPath");
        if (!string.IsNullOrWhiteSpace(envPath))
        {
            return Path.GetFullPath(envPath);
        }

        return Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "Cardo",
            "keys");
    }

    public static async Task RunPgDumpAsync(
        NpgsqlConnectionStringBuilder conn,
        string outputFile,
        string? toolPath,
        string? pgContainer,
        string containerCli)
    {
        var executable = string.IsNullOrWhiteSpace(pgContainer)
            ? (string.IsNullOrWhiteSpace(toolPath) ? "pg_dump" : toolPath)
            : containerCli;

        var startInfo = new ProcessStartInfo(executable)
        {
            RedirectStandardOutput = !string.IsNullOrWhiteSpace(pgContainer),
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true,
        };

        if (!string.IsNullOrWhiteSpace(conn.Password))
        {
            startInfo.Environment["PGPASSWORD"] = conn.Password;
        }

        if (!string.IsNullOrWhiteSpace(pgContainer))
        {
            startInfo.ArgumentList.Add("exec");
            startInfo.ArgumentList.Add("-i");
            if (!string.IsNullOrWhiteSpace(conn.Password))
            {
                startInfo.ArgumentList.Add("-e");
                startInfo.ArgumentList.Add("PGPASSWORD");
            }

            startInfo.ArgumentList.Add(pgContainer);
            startInfo.ArgumentList.Add(string.IsNullOrWhiteSpace(toolPath) ? "pg_dump" : toolPath);
        }
        else
        {
            startInfo.ArgumentList.Add("-h");
            startInfo.ArgumentList.Add(string.IsNullOrWhiteSpace(conn.Host) ? "localhost" : conn.Host);
            startInfo.ArgumentList.Add("-p");
            startInfo.ArgumentList.Add((conn.Port > 0 ? conn.Port : 5432).ToString());
        }

        if (!string.IsNullOrWhiteSpace(conn.Username))
        {
            startInfo.ArgumentList.Add("-U");
            startInfo.ArgumentList.Add(conn.Username);
        }

        startInfo.ArgumentList.Add("-Fc");
        startInfo.ArgumentList.Add("--no-owner");
        startInfo.ArgumentList.Add("--no-privileges");

        if (string.IsNullOrWhiteSpace(pgContainer))
        {
            startInfo.ArgumentList.Add("-f");
            startInfo.ArgumentList.Add(outputFile);
        }

        startInfo.ArgumentList.Add(conn.Database!);

        using var process = Process.Start(startInfo)
            ?? throw new InvalidOperationException($"无法启动进程：{executable}");

        var stderrTask = process.StandardError.ReadToEndAsync();
        if (!string.IsNullOrWhiteSpace(pgContainer))
        {
            await using var outStream = File.Create(outputFile);
            await process.StandardOutput.BaseStream.CopyToAsync(outStream);
        }

        await process.WaitForExitAsync();
        var stderr = await stderrTask;
        if (process.ExitCode != 0)
        {
            throw new InvalidOperationException($"pg_dump 失败（退出码 {process.ExitCode}）：{stderr.Trim()}");
        }
    }

    public static async Task RunPgRestoreAsync(
        NpgsqlConnectionStringBuilder conn,
        string inputFile,
        string? toolPath,
        string? pgContainer,
        string containerCli)
    {
        var executable = string.IsNullOrWhiteSpace(pgContainer)
            ? (string.IsNullOrWhiteSpace(toolPath) ? "pg_restore" : toolPath)
            : containerCli;

        var startInfo = new ProcessStartInfo(executable)
        {
            RedirectStandardInput = !string.IsNullOrWhiteSpace(pgContainer),
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true,
        };

        if (!string.IsNullOrWhiteSpace(conn.Password))
        {
            startInfo.Environment["PGPASSWORD"] = conn.Password;
        }

        if (!string.IsNullOrWhiteSpace(pgContainer))
        {
            startInfo.ArgumentList.Add("exec");
            startInfo.ArgumentList.Add("-i");
            if (!string.IsNullOrWhiteSpace(conn.Password))
            {
                startInfo.ArgumentList.Add("-e");
                startInfo.ArgumentList.Add("PGPASSWORD");
            }

            startInfo.ArgumentList.Add(pgContainer);
            startInfo.ArgumentList.Add(string.IsNullOrWhiteSpace(toolPath) ? "pg_restore" : toolPath);
        }
        else
        {
            startInfo.ArgumentList.Add("-h");
            startInfo.ArgumentList.Add(string.IsNullOrWhiteSpace(conn.Host) ? "localhost" : conn.Host);
            startInfo.ArgumentList.Add("-p");
            startInfo.ArgumentList.Add((conn.Port > 0 ? conn.Port : 5432).ToString());
        }

        if (!string.IsNullOrWhiteSpace(conn.Username))
        {
            startInfo.ArgumentList.Add("-U");
            startInfo.ArgumentList.Add(conn.Username);
        }

        startInfo.ArgumentList.Add("--clean");
        startInfo.ArgumentList.Add("--if-exists");
        startInfo.ArgumentList.Add("--no-owner");
        startInfo.ArgumentList.Add("--no-privileges");
        startInfo.ArgumentList.Add("-d");
        startInfo.ArgumentList.Add(conn.Database!);

        if (string.IsNullOrWhiteSpace(pgContainer))
        {
            startInfo.ArgumentList.Add(inputFile);
        }

        using var process = Process.Start(startInfo)
            ?? throw new InvalidOperationException($"无法启动进程：{executable}");

        var stderrTask = process.StandardError.ReadToEndAsync();
        if (!string.IsNullOrWhiteSpace(pgContainer))
        {
            await using var inStream = File.OpenRead(inputFile);
            await inStream.CopyToAsync(process.StandardInput.BaseStream);
            await process.StandardInput.BaseStream.FlushAsync();
            process.StandardInput.Close();
        }

        await process.WaitForExitAsync();
        var stderr = await stderrTask;
        if (process.ExitCode != 0)
        {
            throw new InvalidOperationException($"pg_restore 失败（退出码 {process.ExitCode}）：{stderr.Trim()}");
        }
    }

    public static void CopyDirectory(string sourceDir, string targetDir)
    {
        Directory.CreateDirectory(targetDir);
        foreach (var file in Directory.EnumerateFiles(sourceDir, "*", SearchOption.AllDirectories))
        {
            var rel = Path.GetRelativePath(sourceDir, file);
            var dest = Path.Combine(targetDir, rel);
            Directory.CreateDirectory(Path.GetDirectoryName(dest)!);
            File.Copy(file, dest, overwrite: true);
        }
    }

    public static async Task<string> ComputeSha256Async(string filePath)
    {
        await using var stream = File.OpenRead(filePath);
        var hash = await SHA256.HashDataAsync(stream);
        return Convert.ToHexStringLower(hash);
    }

    public static string ResolveSafeChild(string rootFull, string relativePath)
    {
        if (string.IsNullOrWhiteSpace(relativePath) || Path.IsPathRooted(relativePath))
        {
            throw new InvalidOperationException($"非法清单路径：{relativePath}");
        }

        var osRel = relativePath.Replace('/', Path.DirectorySeparatorChar);
        var combined = Path.GetFullPath(Path.Combine(rootFull, osRel));
        var prefix = rootFull.EndsWith(Path.DirectorySeparatorChar)
            ? rootFull
            : rootFull + Path.DirectorySeparatorChar;
        if (!combined.StartsWith(prefix, StringComparison.Ordinal))
        {
            throw new InvalidOperationException($"清单路径越界：{relativePath}");
        }

        return combined;
    }
}
