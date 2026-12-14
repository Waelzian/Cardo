using System.Formats.Tar;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Cardo.Shared.Abstractions;

namespace Cardo.GatewayControl.Services;

public sealed record PluginArchiveFiles(
    JsonObject Manifest,
    IReadOnlyDictionary<string, byte[]> Files,
    string Sha256);

/// <summary>
/// 插件包归档读取：tar.gz 解包到内存，限制大小/条目/路径，拒绝链接与设备文件。
/// manifest 语义、files 哈希与签名由 PluginPackageService 继续校验。
/// </summary>
public static class PluginPackageArchive
{
    public static PluginArchiveFiles Read(byte[] archive, PluginPackageOptions options)
    {
        if (archive.Length == 0)
        {
            throw BusinessErrorException.Invalid("plugin_pack_archive_missing", "插件包为空。");
        }

        if (archive.Length > options.MaxArchiveBytes)
        {
            throw BusinessErrorException.Invalid(
                "plugin_pack_too_large",
                $"插件包不能超过 {options.MaxArchiveBytes / 1024 / 1024} MB。");
        }

        var sha256 = Convert.ToHexString(SHA256.HashData(archive)).ToLowerInvariant();
        var files = new Dictionary<string, byte[]>(StringComparer.Ordinal);
        long total = 0;

        try
        {
            using var compressed = new MemoryStream(archive, writable: false);
            using var gzip = new GZipStream(compressed, CompressionMode.Decompress);
            using var reader = new TarReader(gzip);

            TarEntry? entry;
            while ((entry = reader.GetNextEntry()) is not null)
            {
                if (entry.DataStream is null)
                {
                    continue;
                }

                if (entry.EntryType is not (TarEntryType.RegularFile
                    or TarEntryType.V7RegularFile
                    or TarEntryType.ContiguousFile))
                {
                    throw BusinessErrorException.Invalid(
                        "plugin_pack_path_invalid",
                        "插件包只能包含普通文件，不能包含链接或设备文件。");
                }

                var path = NormalizePath(entry.Name, options.MaxPathLength);

                if (files.ContainsKey(path))
                {
                    throw BusinessErrorException.Invalid(
                        "plugin_pack_path_invalid",
                        $"插件包包含重复路径：{path}。");
                }

                if (files.Count >= options.MaxFiles)
                {
                    throw BusinessErrorException.Invalid(
                        "plugin_pack_too_large",
                        $"插件包文件数不能超过 {options.MaxFiles}。");
                }

                using var buffer = new MemoryStream();
                entry.DataStream.CopyTo(buffer);
                total += buffer.Length;

                if (total > options.MaxUncompressedBytes)
                {
                    throw BusinessErrorException.Invalid(
                        "plugin_pack_too_large",
                        $"插件包解压后不能超过 {options.MaxUncompressedBytes / 1024 / 1024} MB。");
                }

                if (path == "manifest.json" && buffer.Length > options.MaxManifestBytes)
                {
                    throw BusinessErrorException.Invalid(
                        "plugin_pack_manifest_invalid",
                        "manifest.json 过大。");
                }

                files[path] = buffer.ToArray();
            }
        }
        catch (InvalidDataException)
        {
            throw BusinessErrorException.Invalid("plugin_pack_manifest_invalid", "插件包不是合法的 tar.gz。");
        }
        catch (IOException)
        {
            throw BusinessErrorException.Invalid("plugin_pack_manifest_invalid", "插件包解压失败。");
        }

        if (!files.TryGetValue("manifest.json", out var manifestBytes))
        {
            throw BusinessErrorException.Invalid(
                "plugin_pack_manifest_invalid",
                "插件包缺少 manifest.json。");
        }

        JsonObject manifest;

        try
        {
            manifest = JsonNode.Parse(Encoding.UTF8.GetString(manifestBytes)) as JsonObject
                       ?? throw BusinessErrorException.Invalid(
                           "plugin_pack_manifest_invalid",
                           "manifest 必须是 JSON 对象。");
        }
        catch (JsonException)
        {
            throw BusinessErrorException.Invalid("plugin_pack_manifest_invalid", "manifest 不是合法 JSON。");
        }

        files.Remove("manifest.json");
        return new PluginArchiveFiles(manifest, files, sha256);
    }

    private static string NormalizePath(string raw, int maxLength)
    {
        var name = raw.Replace('\\', '/').Trim();

        while (name.StartsWith("./", StringComparison.Ordinal))
        {
            name = name[2..];
        }

        if (name.Length == 0
            || name.Length > maxLength
            || name.StartsWith("/", StringComparison.Ordinal)
            || name.Contains(':')
            || name.Contains('\0'))
        {
            throw BusinessErrorException.Invalid("plugin_pack_path_invalid", "插件包包含非法路径。");
        }

        var segments = name.Split('/');

        if (segments.Any(x => x.Length == 0 || x == "." || x == ".."))
        {
            throw BusinessErrorException.Invalid(
                "plugin_pack_path_invalid",
                $"插件包包含非法路径：{raw}。");
        }

        return string.Join('/', segments);
    }
}
