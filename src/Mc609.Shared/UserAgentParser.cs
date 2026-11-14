namespace Mc609.Shared;

/// <summary>
/// 从 User-Agent 提取可读的设备、浏览器与操作系统，只用于会话列表展示。
/// 解析失败一律返回"未知"，不影响鉴权。
/// </summary>
public static class UserAgentParser
{
    public static UserAgentInfo Parse(string? userAgent)
    {
        if (string.IsNullOrWhiteSpace(userAgent))
        {
            return new UserAgentInfo("未知设备", "未知浏览器", "未知系统");
        }

        var browser = DetectBrowser(userAgent);
        var os = DetectOs(userAgent);
        var device = DetectDevice(userAgent, os);

        return new UserAgentInfo(device, browser, os);
    }

    private static string DetectBrowser(string ua)
    {
        if (ua.Contains("Edg/", StringComparison.Ordinal))
        {
            return "Edge";
        }

        if (ua.Contains("OPR/", StringComparison.Ordinal) || ua.Contains("Opera", StringComparison.Ordinal))
        {
            return "Opera";
        }

        if (ua.Contains("Firefox/", StringComparison.Ordinal))
        {
            return "Firefox";
        }

        if (ua.Contains("Chrome/", StringComparison.Ordinal) || ua.Contains("CriOS", StringComparison.Ordinal))
        {
            return "Chrome";
        }

        if (ua.Contains("Safari/", StringComparison.Ordinal))
        {
            return "Safari";
        }

        return ua.Contains("curl/", StringComparison.Ordinal) ? "curl" : "未知浏览器";
    }

    private static string DetectOs(string ua)
    {
        if (ua.Contains("Android", StringComparison.Ordinal))
        {
            return "Android";
        }

        if (ua.Contains("iPhone", StringComparison.Ordinal) || ua.Contains("iPad", StringComparison.Ordinal))
        {
            return "iOS";
        }

        if (ua.Contains("Windows", StringComparison.Ordinal))
        {
            return "Windows";
        }

        if (ua.Contains("Mac OS X", StringComparison.Ordinal) || ua.Contains("Macintosh", StringComparison.Ordinal))
        {
            return "macOS";
        }

        if (ua.Contains("Linux", StringComparison.Ordinal))
        {
            return "Linux";
        }

        return "未知系统";
    }

    private static string DetectDevice(string ua, string os)
    {
        if (os is "Android" or "iOS")
        {
            return ua.Contains("iPad", StringComparison.Ordinal) ? "平板" : "手机";
        }

        if (ua.Contains("Mobile", StringComparison.Ordinal))
        {
            return "手机";
        }

        return os == "未知系统" ? "未知设备" : "桌面";
    }
}

public sealed record UserAgentInfo(string Device, string Browser, string Os);
