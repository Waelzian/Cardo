using System.Formats.Tar;
using System.IO.Compression;
using System.Text;
using System.Text.Json.Nodes;
using Cardo.Data;
using Cardo.Data.Entities;
using Cardo.GatewayControl.Contracts;
using Cardo.Shared.Abstractions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace Cardo.GatewayControl.Services;

/// <summary>
/// 无代理时的安装包/配置片段：生成 tar.gz、脚本与说明，不执行、不改配置。
/// 有代理时同一份内容由 Podman 执行器完成。
/// </summary>
public sealed class PluginBundleService(
    CardoDbContext db,
    PluginPackVersionService versions,
    StreamProfileService profiles,
    IOptions<PluginPackageOptions> options)
{
    public async Task<(byte[] Bundle, string FileName)> BuildPluginBundleAsync(
        Guid packId,
        Guid versionId,
        Guid deploymentId,
        CancellationToken cancellationToken)
    {
        var pack = await db.GatewayPluginPacks
                       .AsNoTracking()
                       .FirstOrDefaultAsync(x => x.Id == packId && x.DeletedAt == null, cancellationToken)
                   ?? throw BusinessErrorException.NotFound("插件包");

        var version = await db.GatewayPluginPackVersions
                          .AsNoTracking()
                          .FirstOrDefaultAsync(
                              x => x.Id == versionId && x.PackId == packId,
                              cancellationToken)
                      ?? throw BusinessErrorException.NotFound("插件版本");

        var deployment = await db.GatewayDeployments
                             .AsNoTracking()
                             .FirstOrDefaultAsync(
                                 x => x.Id == deploymentId && x.DeletedAt == null,
                                 cancellationToken)
                         ?? throw BusinessErrorException.NotFound("网关部署");

        if (version.ArchiveCiphertext is not { Length: > 0 })
        {
            throw BusinessErrorException.Conflict("plugin_pack_archive_missing", "该版本没有二进制归档。");
        }

        var (archive, _) = await versions.ReadArchiveAsync(packId, versionId, cancellationToken);
        var parsed = PluginPackageArchive.Read(archive, options.Value);
        var manifest = JsonNode.Parse(version.Manifest) as JsonObject ?? parsed.Manifest;
        var positions = (manifest["positions"] as JsonArray)?
            .Select(x => x?.GetValue<string>() ?? string.Empty)
            .Where(x => x.Length > 0)
            .ToList() ?? [];
        var stream = positions.Contains("stream");

        var manifestBytes = Encoding.UTF8.GetBytes(version.Manifest);
        var files = new SortedDictionary<string, byte[]>(StringComparer.Ordinal);

        foreach (var (path, content) in parsed.Files)
        {
            files[path] = content;
        }

        var sums = new StringBuilder();
        foreach (var (path, content) in files)
        {
            sums.Append(Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(content))
                .ToLowerInvariant()).Append("  ").Append(path).Append('\n');
        }

        var root = stream
            ? "/usr/local/apisix/cardo/plugins/apisix/stream/plugins"
            : "/usr/local/apisix/cardo/plugins/apisix/plugins";

        var installPodman = Script("""
            #!/usr/bin/env sh
            # Cardo 插件包安装脚本（Podman）。安装前请阅读 README.txt。
            set -eu
            CONTAINER="${CONTAINER:-cardo-apisix}"
            APISIX_HOME="${APISIX_HOME:-/usr/local/apisix}"
            ROOT="$APISIX_HOME/cardo/plugins"
            PLUGIN_DIR="PLUGIN_DIR"

            podman exec "$CONTAINER" mkdir -p "$PLUGIN_DIR"
            for file in files/*; do
              name="${file#files/}"
              case "$name" in
                lib/*)
                  target="$PLUGIN_DIR/PLUGIN_NAME/${name#lib/}"
                  podman exec "$CONTAINER" mkdir -p "$(dirname "$target")"
                  podman cp "$file" "$CONTAINER:$target"
                  ;;
                *)
                  podman cp "$file" "$CONTAINER:$PLUGIN_DIR/$name"
                  ;;
              esac
            done
            echo "文件已复制。请按 README.txt 合并 config-fragment.yaml 的 extra_lua_path 与插件清单，然后 reload/restart APISIX。"
            """).Replace("PLUGIN_DIR", root).Replace("PLUGIN_NAME", pack.Name);

        var installSystemd = Script("""
            #!/usr/bin/env sh
            # Cardo 插件包安装脚本（宿主机 APISIX）。安装前请阅读 README.txt。
            set -eu
            APISIX_HOME="${APISIX_HOME:-/usr/local/apisix}"
            PLUGIN_DIR="PLUGIN_DIR"

            mkdir -p "$PLUGIN_DIR"
            for file in files/*; do
              name="${file#files/}"
              case "$name" in
                lib/*)
                  target="$PLUGIN_DIR/PLUGIN_NAME/${name#lib/}"
                  mkdir -p "$(dirname "$target")"
                  cp "$file" "$target"
                  ;;
                *)
                  cp "$file" "$PLUGIN_DIR/$name"
                  ;;
              esac
            done
            echo "文件已复制。请按 README.txt 合并 config-fragment.yaml，然后 systemctl reload apisix。"
            """).Replace("PLUGIN_DIR", root).Replace("PLUGIN_NAME", pack.Name);

        var fragment = Script("""
            # 合并到 APISIX config.yaml 的 apisix 节；不要整体覆盖现有配置。
            apisix:
              extra_lua_path: "ROOT/?.lua"
              PLUGINS_KEY:
                - PLUGIN_NAME
            """).Replace("ROOT", "/usr/local/apisix/cardo/plugins")
            .Replace("PLUGINS_KEY", stream ? "stream_plugins" : "plugins")
            .Replace("PLUGIN_NAME", pack.Name);

        var readme = Script("""
            Cardo 插件包：PLUGIN_NAME VERSION
            部署：DEPLOYMENT

            1. 本包未自动修改 APISIX 配置；请先备份 conf/config.yaml。
            2. 解压后按 install-podman.sh 或 install-systemd.sh 复制文件。
            3. 按 config-fragment.yaml 在 apisix 节追加 extra_lua_path 与插件清单；
               已有 plugins/stream_plugins 时把插件名加入现有列表，不要删除其他插件。
            4. reload 或 restart APISIX，用 verify.sh 检查文件与插件清单。
            5. 若失败，恢复备份并移除新增文件。
            """).Replace("PLUGIN_NAME", pack.Name)
            .Replace("VERSION", version.Version)
            .Replace("DEPLOYMENT", deployment.Name);

        var verify = Script("""
            #!/usr/bin/env sh
            set -eu
            echo "检查文件：PLUGIN_DIR/PLUGIN_NAME.lua"
            echo "检查配置：apisix.extra_lua_path 与插件清单包含 PLUGIN_NAME"
            echo "本脚本只做提示，不修改配置。"
            """).Replace("PLUGIN_DIR", root).Replace("PLUGIN_NAME", pack.Name);

        var entries = new SortedDictionary<string, byte[]>(StringComparer.Ordinal)
        {
            ["manifest.json"] = manifestBytes,
            ["SHA256SUMS"] = Encoding.UTF8.GetBytes(sums.ToString()),
            ["README.txt"] = Encoding.UTF8.GetBytes(readme),
            ["install-podman.sh"] = Encoding.UTF8.GetBytes(installPodman),
            ["install-systemd.sh"] = Encoding.UTF8.GetBytes(installSystemd),
            ["config-fragment.yaml"] = Encoding.UTF8.GetBytes(fragment),
            ["verify.sh"] = Encoding.UTF8.GetBytes(verify),
        };

        foreach (var (path, content) in files)
        {
            entries["files/" + path] = content;
        }

        return (TarGz(entries), $"{pack.Name}-{version.Version}-{deployment.Name}.tar.gz");
    }

    public async Task<(byte[] Bundle, string FileName)> BuildStreamBundleAsync(
        Guid deploymentId,
        CancellationToken cancellationToken)
    {
        var deployment = await db.GatewayDeployments
                             .AsNoTracking()
                             .FirstOrDefaultAsync(
                                 x => x.Id == deploymentId && x.DeletedAt == null,
                                 cancellationToken)
                         ?? throw BusinessErrorException.NotFound("网关部署");

        var profile = await profiles.GetAsync(deploymentId, cancellationToken);

        if (profile.Listeners.Count == 0 && profile.Revision == 0)
        {
            throw BusinessErrorException.Conflict("stream_profile_invalid", "请先保存四层监听配置。");
        }

        var yaml = new StringBuilder();
        yaml.AppendLine("# 合并到 APISIX config.yaml 的 apisix 节；不要整体覆盖现有配置。");
        yaml.AppendLine("apisix:");
        yaml.AppendLine("  proxy_mode: http&stream");
        yaml.AppendLine("  stream_proxy:");

        var tcp = profile.Listeners.Where(x => x.Protocol == "tcp").ToList();
        var udp = profile.Listeners.Where(x => x.Protocol == "udp").ToList();

        if (tcp.Count > 0)
        {
            yaml.AppendLine("    tcp:");
            foreach (var listener in tcp)
            {
                yaml.AppendLine($"      - addr: {listener.Port}");
                if (listener.Tls)
                {
                    yaml.AppendLine("        tls: true");
                }
                if (listener.TlsPassthrough)
                {
                    yaml.AppendLine("        tls_passthrough: true");
                }
            }
        }

        if (udp.Count > 0)
        {
            yaml.AppendLine("    udp:");
            foreach (var listener in udp)
            {
                yaml.AppendLine($"      - {listener.Port}");
            }
        }

        var readme = Script("""
            Cardo 四层监听配置片段
            部署：DEPLOYMENT

            1. 备份 conf/config.yaml。
            2. 把 stream-proxy-fragment.yaml 的 apisix.stream_proxy 合并到现有配置；
               已有 tcp/udp 列表时按端口合并，不要删除现有监听。
            3. reload 或 restart APISIX。
            4. 用 verify.sh 从控制面板/宿主机检查端口可达性。
            5. TLS 证书由 Cardo 证书资源的 ssls 按 SNI 提供，不需要写入 config.yaml。
            """).Replace("DEPLOYMENT", deployment.Name);

        var verify = Script("""
            #!/usr/bin/env sh
            set -eu
            for port in PORTS; do
              echo "检查端口 $port"
              timeout 2 sh -c "</dev/tcp/127.0.0.1/$port" || echo "端口 $port 不可达"
            done
            """).Replace("PORTS", string.Join(' ', profile.Listeners.Select(x => x.Port).Distinct()));

        var entries = new SortedDictionary<string, byte[]>(StringComparer.Ordinal)
        {
            ["stream-proxy-fragment.yaml"] = Encoding.UTF8.GetBytes(yaml.ToString()),
            ["README.txt"] = Encoding.UTF8.GetBytes(readme),
            ["verify.sh"] = Encoding.UTF8.GetBytes(verify),
        };

        return (TarGz(entries), $"stream-profile-{deployment.Name}.tar.gz");
    }

    private static string Script(string value)
        => value.Replace("\r\n", "\n").TrimStart() + "\n";

    private static byte[] TarGz(IReadOnlyDictionary<string, byte[]> entries)
    {
        using var buffer = new MemoryStream();

        using (var gzip = new GZipStream(buffer, CompressionLevel.SmallestSize, leaveOpen: true))
        using (var tar = new TarWriter(gzip, TarEntryFormat.Pax, leaveOpen: true))
        {
            foreach (var (path, content) in entries)
            {
                var entry = new PaxTarEntry(TarEntryType.RegularFile, path)
                {
                    DataStream = new MemoryStream(content, writable: false),
                };

                if (path.EndsWith(".sh", StringComparison.Ordinal))
                {
                    entry.Mode = UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute
                                 | UnixFileMode.GroupRead | UnixFileMode.GroupExecute
                                 | UnixFileMode.OtherRead | UnixFileMode.OtherExecute;
                }

                tar.WriteEntry(entry);
            }
        }

        return buffer.ToArray();
    }
}
