using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using Cardo.GatewayControl.Contracts;
using Cardo.Shared.Abstractions;

namespace Cardo.GatewayControl.Compilation;

public static partial class PluginValidator
{
    private static void ValidateNumber(string pluginName, PluginField field, JsonNode value)
    {
        if (!TryGetDouble(value, out var number))
        {
            throw InvalidField(pluginName, field.Name, $"插件 {pluginName} 的字段 {field.Name} 必须是数字。");
        }

        if ((field.Min is { } min && number < min) || (field.Max is { } max && number > max))
        {
            throw InvalidField(pluginName, field.Name, $"插件 {pluginName} 的字段 {field.Name} 超出允许范围。");
        }
    }

    private static void ValidateInteger(string pluginName, PluginField field, JsonNode value)
    {
        if (!TryGetDouble(value, out var number) || number != Math.Floor(number))
        {
            throw InvalidField(pluginName, field.Name, $"插件 {pluginName} 的字段 {field.Name} 必须是整数。");
        }

        if ((field.Min is { } min && number < min) || (field.Max is { } max && number > max))
        {
            throw InvalidField(pluginName, field.Name, $"插件 {pluginName} 的字段 {field.Name} 超出允许范围。");
        }
    }

    private static void ValidateText(string pluginName, PluginField field, JsonNode value)
    {
        var text = value is JsonValue textValue && textValue.TryGetValue<string>(out var candidateText)
            ? candidateText
            : null;

        if (text is null || (field.Required && string.IsNullOrWhiteSpace(text)))
        {
            throw InvalidField(pluginName, field.Name, $"插件 {pluginName} 的字段 {field.Name} 必须是文本。");
        }

        if (text.Length > MaxTextLength)
        {
            throw InvalidField(
                pluginName,
                field.Name,
                $"插件 {pluginName} 的字段 {field.Name} 不能超过 {MaxTextLength} 个字符。");
        }
    }

    private static void ValidateStringList(string pluginName, PluginField field, JsonNode value)
    {
        if (value is not JsonArray array
            || array.Any(x => x is not JsonValue item || !item.TryGetValue<string>(out _)))
        {
            throw InvalidField(pluginName, field.Name, $"插件 {pluginName} 的字段 {field.Name} 必须是字符串列表。");
        }
    }

    private static void ValidateStringListOrWildcard(
        string pluginName,
        PluginField field,
        JsonNode value)
    {
        if (value is JsonValue single
            && single.TryGetValue<string>(out var text)
            && text == "*")
        {
            return;
        }

        ValidateStringList(pluginName, field, value);
    }

    private static void ValidateNumberOrVariable(
        string pluginName,
        PluginField field,
        JsonNode value)
    {
        if (value is JsonValue json && json.TryGetValue<string>(out var text))
        {
            if (string.IsNullOrWhiteSpace(text))
            {
                throw InvalidField(pluginName, field.Name, $"插件 {pluginName} 的字段 {field.Name} 不能为空。");
            }

            return;
        }

        ValidateNumber(pluginName, field, value);
    }

    private static void ValidateIntList(string pluginName, PluginField field, JsonNode value)
    {
        if (value is not JsonArray array
            || array.Any(x => x is not JsonValue item || !TryGetDouble(item, out var number)
                              || number != Math.Floor(number)))
        {
            throw InvalidField(pluginName, field.Name, $"插件 {pluginName} 的字段 {field.Name} 必须是整数列表。");
        }
    }

    private static void ValidateHeaders(string pluginName, PluginField field, JsonNode value)
    {
        if (value is not JsonObject headers)
        {
            throw InvalidField(pluginName, field.Name, $"插件 {pluginName} 的字段 {field.Name} 必须是请求头映射。");
        }

        foreach (var header in headers)
        {
            if (!IsValidHeaderName(header.Key))
            {
                throw InvalidField(pluginName, field.Name, $"插件 {pluginName} 的请求头名称 {header.Key} 不合法。");
            }

            if (header.Value is not JsonValue headerValue
                || (!headerValue.TryGetValue<string>(out _) && !TryGetDouble(headerValue, out _)))
            {
                throw InvalidField(pluginName, field.Name, $"插件 {pluginName} 的请求头 {header.Key} 值必须是文本或数字。");
            }

            if (pluginName == "proxy-rewrite"
                && field.Name is "headers.set" or "headers.add"
                && ReservedHeaders.Contains(header.Key, StringComparer.OrdinalIgnoreCase))
            {
                throw InvalidField(pluginName, field.Name, $"请求头 {header.Key} 由系统管理，不能在插件中覆盖。");
            }
        }
    }

    private static bool IsValidHeaderName(string name)
        => name.Length is > 0 and <= 128
           && name.All(ch => char.IsLetterOrDigit(ch) || ch is '-' or '_' or '.');

    private static bool TryGetDouble(JsonNode value, out double number)
    {
        number = 0;

        if (value is not JsonValue jsonValue)
        {
            return false;
        }

        if (jsonValue.TryGetValue<double>(out number))
        {
            return true;
        }

        if (jsonValue.TryGetValue<long>(out var integer))
        {
            number = integer;
            return true;
        }

        return false;
    }
}
