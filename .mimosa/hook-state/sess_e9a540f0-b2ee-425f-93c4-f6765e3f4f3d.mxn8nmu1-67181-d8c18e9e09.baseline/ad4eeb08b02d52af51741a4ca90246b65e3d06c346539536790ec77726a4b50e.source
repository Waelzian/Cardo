namespace Cardo.GatewayControl.Contracts;

/// <summary>分页响应。pageSize 默认 25、最大 100。</summary>
public sealed record PagedResponse<T>(IReadOnlyList<T> Items, int Total);

public sealed record PageQuery(int Page = 1, int PageSize = 25, string? Search = null)
{
    public const int MaxPageSize = 100;

    public int NormalizedPage => Page < 1 ? 1 : Page;

    public int NormalizedPageSize => PageSize switch
    {
        < 1 => 25,
        > MaxPageSize => MaxPageSize,
        _ => PageSize,
    };

    public string? NormalizedSearch
        => string.IsNullOrWhiteSpace(Search) ? null : Search.Trim();
}
