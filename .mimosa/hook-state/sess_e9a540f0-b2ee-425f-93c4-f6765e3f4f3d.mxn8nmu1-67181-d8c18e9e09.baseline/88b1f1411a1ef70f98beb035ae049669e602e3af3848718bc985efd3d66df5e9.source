using System.Collections.Concurrent;
using System.Globalization;
using System.Text;

namespace Cardo.Platform.Observability;

/// <summary>
/// 控制面 Prometheus 文本指标。只允许调用方传固定枚举标签，保持低基数；
/// 不在这里做直方图/摘要，避免把请求级细节带进指标。
/// </summary>
public sealed class CardoMetrics
{
    private readonly ConcurrentDictionary<string, Entry> _entries = new(StringComparer.Ordinal);

    public void Increment(
        string name,
        string help,
        params (string Key, string Value)[] labels)
        => Add(name, help, "counter", 1, labels);

    public void Add(
        string name,
        string help,
        string type,
        long delta,
        params (string Key, string Value)[] labels)
    {
        var entry = _entries.GetOrAdd(Key(name, labels), _ => new Entry(name, help, type, labels));
        Interlocked.Add(ref entry.Value, delta);
    }

    public void SetGauge(
        string name,
        string help,
        long value,
        params (string Key, string Value)[] labels)
    {
        var entry = _entries.GetOrAdd(Key(name, labels), _ => new Entry(name, help, "gauge", labels));
        Interlocked.Exchange(ref entry.Value, value);
    }

    public string Render()
    {
        var builder = new StringBuilder();

        foreach (var group in _entries.Values
                     .OrderBy(x => x.Name, StringComparer.Ordinal)
                     .ThenBy(x => x.LabelText, StringComparer.Ordinal)
                     .GroupBy(x => (x.Name, x.Help, x.Type)))
        {
            builder.Append("# HELP ").Append(group.Key.Name).Append(' ').AppendLine(group.Key.Help);
            builder.Append("# TYPE ").Append(group.Key.Name).Append(' ').AppendLine(group.Key.Type);

            foreach (var entry in group)
            {
                builder.Append(entry.Name);

                if (entry.Labels.Count > 0)
                {
                    builder.Append('{');
                    for (var i = 0; i < entry.Labels.Count; i++)
                    {
                        if (i > 0)
                        {
                            builder.Append(',');
                        }

                        builder.Append(entry.Labels[i].Key)
                            .Append("=\"")
                            .Append(Escape(entry.Labels[i].Value))
                            .Append('"');
                    }

                    builder.Append('}');
                }

                builder.Append(' ')
                    .AppendLine(entry.Value.ToString(CultureInfo.InvariantCulture));
            }
        }

        return builder.ToString();
    }

    private static string Key(string name, (string Key, string Value)[] labels)
        => name + "{" + string.Join(
            ",",
            labels.OrderBy(x => x.Key, StringComparer.Ordinal)
                .Select(x => x.Key + "=" + x.Value)) + "}";

    private static string Escape(string value)
        => value.Replace("\\", "\\\\", StringComparison.Ordinal)
            .Replace("\"", "\\\"", StringComparison.Ordinal)
            .Replace("\n", "\\n", StringComparison.Ordinal);

    private sealed class Entry(
        string name,
        string help,
        string type,
        IReadOnlyList<(string Key, string Value)> labels)
    {
        public string Name { get; } = name;

        public string Help { get; } = help;

        public string Type { get; } = type;

        public IReadOnlyList<(string Key, string Value)> Labels { get; } = labels;

        public string LabelText { get; } = string.Join(
            ",",
            labels.Select(x => x.Key + "=" + x.Value));

        public long Value;
    }
}
