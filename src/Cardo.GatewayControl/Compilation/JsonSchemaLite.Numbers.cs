using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using Cardo.GatewayControl.Contracts;
using Cardo.Shared.Abstractions;

namespace Cardo.GatewayControl.Compilation;

public static partial class JsonSchemaLite
{
    private static void ValidateInteger(
        string pluginName,
        JsonNode instance,
        JsonObject schema,
        string path)
    {
        if (!TryGetDouble(instance, out var number) || number != Math.Floor(number))
        {
            throw InvalidField(pluginName, path, $"插件 {pluginName} 的 {Display(path)} 必须是整数。");
        }

        ValidateRange(pluginName, schema, path, number);
    }

    private static void ValidateNumber(
        string pluginName,
        JsonNode instance,
        JsonObject schema,
        string path)
    {
        if (!TryGetDouble(instance, out var number))
        {
            throw InvalidField(pluginName, path, $"插件 {pluginName} 的 {Display(path)} 必须是数字。");
        }

        ValidateRange(pluginName, schema, path, number);
    }

    private static void ValidateRange(string pluginName, JsonObject schema, string path, double number)
    {
        if (schema["minimum"] is JsonValue minimum && number < minimum.GetValue<double>())
        {
            throw InvalidField(pluginName, path, $"插件 {pluginName} 的 {Display(path)} 小于最小值。");
        }

        if (schema["maximum"] is JsonValue maximum && number > maximum.GetValue<double>())
        {
            throw InvalidField(pluginName, path, $"插件 {pluginName} 的 {Display(path)} 大于最大值。");
        }

        ValidateExclusive(pluginName, schema, path, number, "exclusiveMinimum", isMinimum: true);
        ValidateExclusive(pluginName, schema, path, number, "exclusiveMaximum", isMinimum: false);

        if (schema["multipleOf"] is JsonValue multiple && multiple.TryGetValue<double>(out var factor) && factor > 0)
        {
            var quotient = number / factor;

            if (Math.Abs(quotient - Math.Round(quotient)) > 1e-9)
            {
                throw InvalidField(pluginName, path, $"插件 {pluginName} 的 {Display(path)} 必须是 {factor} 的倍数。");
            }
        }
    }

    private static void ValidateExclusive(
        string pluginName,
        JsonObject schema,
        string path,
        double number,
        string keyword,
        bool isMinimum)
    {
        if (schema[keyword] is not JsonValue value)
        {
            return;
        }

        double threshold;

        if (value.TryGetValue<bool>(out var enabled))
        {
            if (!enabled)
            {
                return;
            }

            var baseKeyword = isMinimum ? "minimum" : "maximum";

            if (schema[baseKeyword] is not JsonValue baseValue
                || !TryGetDouble(baseValue, out threshold))
            {
                return;
            }
        }
        else if (!TryGetDouble(value, out threshold))
        {
            return;
        }

        if (isMinimum ? number <= threshold : number >= threshold)
        {
            throw InvalidField(
                pluginName,
                path,
                $"插件 {pluginName} 的 {Display(path)} 必须{(isMinimum ? "大于" : "小于")} {threshold}。");
        }
    }

    private static bool IsEmpty(JsonNode? value)
        => value is null
           || (value is JsonValue jsonValue
               && jsonValue.TryGetValue<string>(out var text)
               && string.IsNullOrWhiteSpace(text));

    private static string JoinPath(string path, string name)
        => path.Length == 0 ? name : $"{path}.{name}";

    private static string Display(string path)
        => path.Length == 0 ? "配置" : path;

    private static BusinessErrorException InvalidField(string pluginName, string path, string message)
        => BusinessErrorException.InvalidField(
            "invalid_plugin",
            string.IsNullOrEmpty(pluginName) ? path : $"{pluginName}.{path}",
            message);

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

    private static BusinessErrorException Invalid(string message)
        => BusinessErrorException.Invalid("invalid_plugin", message);
}
