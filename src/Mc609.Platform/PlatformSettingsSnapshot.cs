namespace Mc609.Platform;

public sealed class SmtpSettings
{
    public bool Enabled { get; init; }

    public string? Host { get; init; }

    public int Port { get; init; } = 587;

    public string? User { get; init; }

    public string? Password { get; init; }

    public string? From { get; init; }

    public bool UseStartTls { get; init; } = true;
}

public sealed class PlatformSettingsSnapshot
{
    public string PlatformName { get; init; } = "MC609";

    public string? PublicBaseUrl { get; init; }

    public bool IsInitialized { get; init; }

    public DateTimeOffset? InitializedAt { get; init; }

    public SmtpSettings Smtp { get; init; } = new();
}

public static class PlatformSettingKeys
{
    public const string PlatformName = "platform.name";
    public const string PublicBaseUrl = "platform.public_base_url";
    public const string InitializedAt = "platform.initialized_at";

    public const string SmtpEnabled = "smtp.enabled";
    public const string SmtpHost = "smtp.host";
    public const string SmtpPort = "smtp.port";
    public const string SmtpUser = "smtp.user";
    public const string SmtpPassword = "smtp.password";
    public const string SmtpFrom = "smtp.from";
    public const string SmtpUseStartTls = "smtp.use_start_tls";
}
