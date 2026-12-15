using System.Net;
using System.Net.Sockets;
using IP2Region.Net.Abstractions;
using MaxMind.GeoIP2;
using MaxMind.GeoIP2.Exceptions;
using Microsoft.Extensions.Logging;

namespace Cardo.Observability.RealtimeMap.Geo;

/// <summary>
/// 双引擎解析：GeoLite2/mmdb 负责全球与 IPv6；中国 IPv4 再用 ip2region 补省市/运营商，
/// 并用国内城市坐标字典落点；字典未命中时降级到 GeoLite2 坐标。
/// </summary>
internal static class GeoIpLookup
{
    public static GeoResult Resolve(
        IPAddress address,
        DatabaseReader? geoLite,
        ISearcher? ip2Region,
        RealtimeMapOptions options,
        ILogger logger)
    {
        if (GeoIpRules.IsPrivate(address))
        {
            return GeoResult.Private(options.DefaultLongitude, options.DefaultLatitude);
        }

        var geoCountryCode = string.Empty;
        var geoCountry = string.Empty;
        string? geoProvince = null;
        string? geoCity = null;
        double? geoLng = null;
        double? geoLat = null;

        if (geoLite is not null)
        {
            try
            {
                var city = geoLite.City(address);
                geoCountryCode = city.Country.IsoCode ?? string.Empty;
                geoCountry = city.Country.Name ?? string.Empty;
                geoProvince = city.MostSpecificSubdivision.Name;
                geoCity = city.City.Name;
                geoLng = city.Location.Longitude;
                geoLat = city.Location.Latitude;
            }
            catch (AddressNotFoundException)
            {
                // 私有地址已在上面处理；这里保留空结果走 unknown。
            }
            catch (Exception ex)
            {
                logger.LogDebug(ex, "GeoLite2 查询失败：{Ip}", address);
            }
        }

        var isIpv4 = address.AddressFamily == AddressFamily.InterNetwork;
        Ip2RegionRecord? region = null;

        if (isIpv4 && ip2Region is not null)
        {
            try
            {
                region = Ip2RegionParser.Parse(ip2Region.Search(address.ToString()));
            }
            catch (Exception ex)
            {
                logger.LogDebug(ex, "ip2region 查询失败：{Ip}", address);
            }
        }

        var isChina = string.Equals(geoCountryCode, "CN", StringComparison.OrdinalIgnoreCase)
                      || (region is not null
                          && string.Equals(region.Country, "中国", StringComparison.Ordinal)
                          && string.IsNullOrEmpty(geoCountryCode));

        if (isChina && region is not null)
        {
            var province = string.IsNullOrWhiteSpace(region.Province) ? geoProvince : region.Province;
            var cityName = string.IsNullOrWhiteSpace(region.City) ? geoCity : region.City;
            var isp = region.Isp;

            if (ChinaCoordinates.TryResolve(province, cityName, out var point))
            {
                return new GeoResult(
                    "中国",
                    "CN",
                    province,
                    cityName,
                    isp,
                    point.Longitude,
                    point.Latitude,
                    GeoIpRules.BuildChinaLabel(province, cityName, isp),
                    "ip2region",
                    false);
            }

            if (geoLng is not null && geoLat is not null)
            {
                return new GeoResult(
                    "中国",
                    "CN",
                    province,
                    cityName,
                    isp,
                    geoLng,
                    geoLat,
                    GeoIpRules.BuildChinaLabel(province, cityName, isp),
                    "geolite2",
                    false);
            }

            return new GeoResult(
                "中国",
                "CN",
                province,
                cityName,
                isp,
                null,
                null,
                GeoIpRules.BuildChinaLabel(province, cityName, isp),
                "ip2region",
                false);
        }

        if (!string.IsNullOrEmpty(geoCountryCode) || geoLng is not null)
        {
            var country = string.IsNullOrWhiteSpace(geoCountry) ? geoCountryCode : geoCountry;
            var label = GeoIpRules.BuildOverseasLabel(country, geoProvince, geoCity);

            return new GeoResult(
                country,
                geoCountryCode,
                geoProvince,
                geoCity,
                null,
                geoLng,
                geoLat,
                label,
                "geolite2",
                false);
        }

        return GeoResult.Unknown();
    }
}
