using System.Reflection;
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
            // 单个内置包损坏不能拖垮整个 Host：读取、解析、签名、写入全部收口到本循环内。
            try
            {
                await SeedResourceAsync(resource, lua, cancellationToken);
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "内置应用包资源 {Resource} 处理失败，已跳过。", resource);
            }
        }
    }

    private async Task SeedResourceAsync(
        string resource,
        string? lua,
        CancellationToken cancellationToken)
    {
        var text = ReadResource(typeof(AppPackageSeeder).Assembly, resource);
        if (text is null)
        {
            logger.LogWarning("内置应用包资源 {Resource} 为空。", resource);
            return;
        }

        if (lua is not null && text.Contains(LuaPlaceholder, StringComparison.Ordinal))
        {
            text = text.Replace(
                LuaPlaceholder,
                IndentForPlaceholder(text, lua),
                StringComparison.Ordinal);
        }

        var result = await packages.SeedBuiltinAsync(text, "内置应用包", cancellationToken);

        if (result.Outcome == BuiltinSeedOutcome.Created)
        {
            logger.LogInformation(
                "已发布内置应用包 {Slug} {Version}。",
                result.Slug,
                result.Version);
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
