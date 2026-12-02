using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Cardo.Host.Infrastructure;

/// <summary>
/// 统一按 UTC RFC3339 毫秒输出时间（如 <c>2026-12-02T08:37:24.123Z</c>）。
/// 存储与传输均使用 UTC，展示时由前端按浏览器时区本地化。
/// </summary>
public sealed class UtcDateTimeOffsetConverter : JsonConverter<DateTimeOffset>
{
    private const string Format = "yyyy-MM-dd'T'HH:mm:ss.fff'Z'";

    public override DateTimeOffset Read(
        ref Utf8JsonReader reader,
        Type typeToConvert,
        JsonSerializerOptions options)
        => reader.GetDateTimeOffset();

    public override void Write(
        Utf8JsonWriter writer,
        DateTimeOffset value,
        JsonSerializerOptions options)
        => writer.WriteStringValue(
            value.ToUniversalTime().ToString(Format, CultureInfo.InvariantCulture));
}
