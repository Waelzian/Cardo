namespace Cardo.Shared.Abstractions;

/// <summary>统一的时间来源，便于替换与观察。</summary>
public interface IClock
{
    DateTimeOffset UtcNow { get; }
}

public sealed class SystemClock : IClock
{
    public DateTimeOffset UtcNow => DateTimeOffset.UtcNow;
}
