using System.Reflection;
using Cardo.Apps.Infrastructure;
using Microsoft.Extensions.Logging;

namespace Cardo.Apps.Services;

/// <summary>
/// 内置应用包种子。manifest 以嵌入资源维护，按 slug+version 幂等发布；
/// APISIX 包里的 __CARDO_AUTH_LUA__ 由仓库中的 cardo-auth.lua 填充后再签名。
/// </summary>
public sealed class AppPackageSeeder(
    AppPackageService packages,
    ILogger<AppPackageSeeder> logger)
{
    private const string BuiltinPrefix = "Cardo.Apps.BuiltIn.";
    private const string LuaResource = BuiltinPrefix + "cardo-auth.lua";
    private const string LuaPlaceholder = "__CARDO_AUTH_LUA__";

    public async Task SeedAsync(CancellationToken cancellationToken)
    {
        var assembly = typeof(AppPackageSeeder).Assembly;
        var lua = ReadResource(assembly, LuaResource);

        foreach (var resource in assembly.GetManifestResourceNames()
                     .Where(x => x.StartsWith(BuiltinPrefix, StringComparison.Ordinal)
                                 && x.EndsWith(".yaml", StringComparison.Ordinal))
                     .OrderBy(x => x, StringComparer.Ordinal))
        {
            var text = ReadResource(assembly, resource);
            if (text is null)
            {
                logger.LogWarning("内置应用包资源 {Resource} 为空。", resource);
                continue;
            }

            if (lua is not null && text.Contains(LuaPlaceholder, StringComparison.Ordinal))
            {
                text = text.Replace(
                    LuaPlaceholder,
                    IndentForPlaceholder(text, lua),
                    StringComparison.Ordinal);
            }

            var manifest = AppPackageManifestParser.Parse(text);
            if (await packages.ExistsVersionAsync(
                    manifest.Metadata.Slug,
                    manifest.Metadata.Version,
                    cancellationToken))
            {
                continue;
            }

            try
            {
                await packages.PublishBuiltinAsync(text, "内置应用包", cancellationToken);
                logger.LogInformation(
                    "已发布内置应用包 {Slug} {Version}。",
                    manifest.Metadata.Slug,
                    manifest.Metadata.Version);
            }
            catch (Exception ex)
            {
                logger.LogError(
                    ex,
                    "发布内置应用包 {Slug} {Version} 失败。",
                    manifest.Metadata.Slug,
                    manifest.Metadata.Version);
            }
        }
    }

    private static string? ReadResource(Assembly assembly, string name)
    {
        using var stream = assembly.GetManifestResourceStream(name);
        if (stream is null)
        {
            return null;
        }

        using var reader = new StreamReader(stream);
        return reader.ReadToEnd();
    }

    /// <summary>把多行 Lua 内容按占位符所在行的缩进写入 YAML 块标量。</summary>
    private static string IndentForPlaceholder(string yaml, string content)
    {
        var index = yaml.IndexOf(LuaPlaceholder, StringComparison.Ordinal);
        var lineStart = yaml.LastIndexOf('\n', index) + 1;
        var indent = yaml[lineStart..index];
        var normalized = content.Replace("\r\n", "\n", StringComparison.Ordinal);
        // 首行沿用占位符原有的行缩进；后续行补齐同样的缩进，保持 YAML 块标量合法。
        return string.Join("\n" + indent, normalized.Split('\n'));
    }
}
