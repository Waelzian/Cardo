using System.Reflection;
using System.Text;
using Microsoft.Extensions.Logging;

namespace Cardo.Apps.Services;

/// <summary>
/// 内置应用包种子。manifest 以嵌入资源维护，按 slug+version 幂等发布；
/// APISIX 包里的 __CARDO_AUTH_LUA__ 与 __CARDO_AUTH_LOGGER_LUA__ 由仓库中的插件源码填充后再签名。
/// </summary>
public sealed class AppPackageSeeder(
    AppPackageService packages,
    ILogger<AppPackageSeeder> logger)
{
    private const string BuiltinPrefix = "Cardo.Apps.BuiltIn.";
    private const string AuthLuaPlaceholder = "__CARDO_AUTH_LUA__";
    private const string AuthLoggerLuaPlaceholder = "__CARDO_AUTH_LOGGER_LUA__";

    public async Task SeedAsync(CancellationToken cancellationToken)
    {
        var assembly = typeof(AppPackageSeeder).Assembly;
        var luaSources = new (string Placeholder, string? Content)[]
        {
            (AuthLuaPlaceholder, ReadResource(assembly, BuiltinPrefix + "cardo-auth.lua")),
            (AuthLoggerLuaPlaceholder, ReadResource(assembly, BuiltinPrefix + "cardo-auth-logger.lua")),
        };

        var activeSlugs = new HashSet<string>(StringComparer.Ordinal);
        var resourcesComplete = true;

        foreach (var resource in assembly.GetManifestResourceNames()
                     .Where(x => x.StartsWith(BuiltinPrefix, StringComparison.Ordinal)
                                 && x.EndsWith(".yaml", StringComparison.Ordinal))
                     .OrderBy(x => x, StringComparer.Ordinal))
        {
            // 单个内置包损坏不能拖垮整个 Host：读取、解析、签名、写入全部收口到本循环内。
            try
            {
                var slug = await SeedResourceAsync(resource, luaSources, cancellationToken);
                if (slug is null)
                {
                    resourcesComplete = false;
                }
                else
                {
                    activeSlugs.Add(slug);
                }
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception ex)
            {
                resourcesComplete = false;
                logger.LogError(ex, "内置应用包资源 {Resource} 处理失败，已跳过。", resource);
            }
        }

        if (!resourcesComplete)
        {
            logger.LogWarning("部分内置应用包处理失败，本次跳过已下架内置包清理。");
            return;
        }

        try
        {
            await packages.RetireMissingBuiltinsAsync(activeSlugs, cancellationToken);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "清理已下架内置应用包失败，已跳过。");
        }
    }

    private async Task<string?> SeedResourceAsync(
        string resource,
        IReadOnlyList<(string Placeholder, string? Content)> luaSources,
        CancellationToken cancellationToken)
    {
        var text = ReadResource(typeof(AppPackageSeeder).Assembly, resource);
        if (text is null)
        {
            logger.LogWarning("内置应用包资源 {Resource} 为空。", resource);
            return null;
        }

        text = InjectLua(text, luaSources);

        var result = await packages.SeedBuiltinAsync(text, "内置应用包", cancellationToken);

        if (result.Outcome == BuiltinSeedOutcome.Created)
        {
            logger.LogInformation(
                "已发布内置应用包 {Slug} {Version}。",
                result.Slug,
                result.Version);
        }

        return result.Slug;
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

    /// <summary>把每个 Lua 占位符替换为按所在行缩进写入 YAML 块标量的源码。</summary>
    private static string InjectLua(
        string yaml,
        IReadOnlyList<(string Placeholder, string? Content)> luaSources)
    {
        foreach (var (placeholder, content) in luaSources)
        {
            if (!yaml.Contains(placeholder, StringComparison.Ordinal))
            {
                continue;
            }

            if (string.IsNullOrEmpty(content))
            {
                throw new InvalidOperationException($"内置资源引用了 {placeholder}，但没有对应的 Lua 源码。");
            }

            yaml = ReplacePlaceholder(yaml, placeholder, content);
        }

        return yaml;
    }

    private static string ReplacePlaceholder(string yaml, string placeholder, string content)
    {
        var normalized = content.Replace("\r\n", "\n", StringComparison.Ordinal);
        var builder = new StringBuilder(yaml.Length + normalized.Length);
        var cursor = 0;

        while (true)
        {
            var index = yaml.IndexOf(placeholder, cursor, StringComparison.Ordinal);
            if (index < 0)
            {
                builder.Append(yaml, cursor, yaml.Length - cursor);
                return builder.ToString();
            }

            var lineStart = yaml.LastIndexOf('\n', index) + 1;
            var indent = yaml[lineStart..index];

            builder.Append(yaml, cursor, index - cursor);
            // 首行沿用占位符原有的行缩进；后续行补齐同样的缩进，保持 YAML 块标量合法。
            builder.Append(string.Join("\n" + indent, normalized.Split('\n')));
            cursor = index + placeholder.Length;
        }
    }
}
