namespace Cardo.Observability.RealtimeMap.Geo;

/// <summary>把配置中的相对路径解析到仓库或发布目录；不要求文件存在。</summary>
public static class GeoIpPaths
{
    public static string ResolveGeoLite2(RealtimeMapOptions options, string contentRoot)
    {
        if (!string.IsNullOrWhiteSpace(options.GeoLite2CityPath))
        {
            return Path.GetFullPath(options.GeoLite2CityPath);
        }

        return Resolve(options.DataDirectory, options.GeoLite2CityFile, contentRoot);
    }

    public static string ResolveIp2Region(RealtimeMapOptions options, string contentRoot)
    {
        if (!string.IsNullOrWhiteSpace(options.Ip2RegionPath))
        {
            return Path.GetFullPath(options.Ip2RegionPath);
        }

        var configured = Resolve(options.DataDirectory, options.Ip2RegionFile, contentRoot);
        if (File.Exists(configured))
        {
            return configured;
        }

        // 官方 v3 数据文件名是 ip2region_v4.xdb；兼容旧文件名。
        var alternative = Resolve(options.DataDirectory, "ip2region_v4.xdb", contentRoot);
        return File.Exists(alternative) ? alternative : configured;
    }

    private static string Resolve(string directory, string file, string contentRoot)
    {
        if (Path.IsPathRooted(directory))
        {
            return Path.GetFullPath(Path.Combine(directory, file));
        }

        var candidates = new[]
        {
            Path.Combine(contentRoot, directory),
            Path.Combine(contentRoot, "..", directory),
            Path.Combine(contentRoot, "..", "..", directory),
            Path.Combine(AppContext.BaseDirectory, directory),
        };

        foreach (var candidate in candidates)
        {
            var full = Path.GetFullPath(Path.Combine(candidate, file));
            if (File.Exists(full))
            {
                return full;
            }
        }

        return Path.GetFullPath(Path.Combine(contentRoot, directory, file));
    }
}
