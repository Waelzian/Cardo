using System.Reflection;
using System.Text.Json;

namespace Cardo.Observability.RealtimeMap.Geo;

public readonly record struct GeoPoint(double Longitude, double Latitude);

/// <summary>
/// 中国省/市中心点。数据由 tools/build-china-geo.ps1 生成，作为嵌入资源随程序发布；
/// 运行时不再下载。ip2region 的城市名可能是「湘西」这类简称，先走别名再走省级降级。
/// </summary>
public static class ChinaCoordinates
{
    private static readonly Lazy<Data> Source = new(Load, LazyThreadSafetyMode.ExecutionAndPublication);

    public static bool Available => Source.Value.Cities.Count > 0 || Source.Value.Provinces.Count > 0;

    public static string? Error => Source.Value.Error;

    public static bool TryResolve(string? province, string? city, out GeoPoint point)
    {
        var data = Source.Value;

        foreach (var candidate in Candidates(city))
        {
            if (data.Cities.TryGetValue(candidate, out var coords))
            {
                point = ToPoint(coords);
                return true;
            }
        }

        foreach (var candidate in Candidates(province))
        {
            if (data.Provinces.TryGetValue(candidate, out var coords))
            {
                point = ToPoint(coords);
                return true;
            }
        }

        point = default;
        return false;
    }

    private static IEnumerable<string> Candidates(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            yield break;
        }

        var name = value.Trim();
        if (name is "0" or "中国")
        {
            yield break;
        }

        var data = Source.Value;
        yield return name;

        if (data.Aliases.TryGetValue(name, out var alias))
        {
            yield return alias;
        }

        var stripped = StripSuffix(name);
        if (stripped != name)
        {
            yield return stripped;
            if (data.Aliases.TryGetValue(stripped, out var strippedAlias))
            {
                yield return strippedAlias;
            }
        }

        foreach (var suffix in new[] { "市", "地区", "盟" })
        {
            var withSuffix = name + suffix;
            if (data.Cities.ContainsKey(withSuffix))
            {
                yield return withSuffix;
            }
        }
    }

    private static string StripSuffix(string name)
    {
        foreach (var suffix in new[] { "特别行政区", "自治州", "自治县", "地区", "省", "市", "盟" })
        {
            if (name.EndsWith(suffix, StringComparison.Ordinal) && name.Length > suffix.Length)
            {
                return name[..^suffix.Length];
            }
        }

        return name;
    }

    private static GeoPoint ToPoint(double[] coords)
        => new(coords[0], coords[1]);

    private static Data Load()
    {
        try
        {
            var assembly = typeof(ChinaCoordinates).Assembly;
            var name = assembly.GetManifestResourceNames()
                .FirstOrDefault(x => x.EndsWith("ChinaCityCoordinates.json", StringComparison.Ordinal));

            if (name is null)
            {
                return new Data { Error = "缺少嵌入资源 ChinaCityCoordinates.json。" };
            }

            using var stream = assembly.GetManifestResourceStream(name);
            if (stream is null)
            {
                return new Data { Error = "无法读取 ChinaCityCoordinates.json。" };
            }

            var data = JsonSerializer.Deserialize<Data>(
                stream,
                new JsonSerializerOptions(JsonSerializerDefaults.Web));

            return data ?? new Data { Error = "ChinaCityCoordinates.json 为空。" };
        }
        catch (Exception ex)
        {
            return new Data { Error = ex.Message };
        }
    }

    private sealed class Data
    {
        public Dictionary<string, double[]> Provinces { get; set; } = [];

        public Dictionary<string, double[]> Cities { get; set; } = [];

        public Dictionary<string, string> Aliases { get; set; } = [];

        public string? Error { get; set; }
    }
}
