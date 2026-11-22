namespace Cardo.IdentityEdge;

/// <summary>身份边缘的自有计数器；只暴露聚合数字，不含路由或令牌信息。</summary>
public sealed class EdgeMetrics
{
    private long _allowed;
    private long _unauthorized;
    private long _forbidden;
    private long _unavailable;

    public void Allowed() => Interlocked.Increment(ref _allowed);

    public void Unauthorized() => Interlocked.Increment(ref _unauthorized);

    public void Forbidden() => Interlocked.Increment(ref _forbidden);

    public void Unavailable() => Interlocked.Increment(ref _unavailable);

    public string Render()
    {
        var allowed = Interlocked.Read(ref _allowed);
        var unauthorized = Interlocked.Read(ref _unauthorized);
        var forbidden = Interlocked.Read(ref _forbidden);
        var unavailable = Interlocked.Read(ref _unavailable);

        return "# HELP cardo_edge_authorize_total Authorization decisions by result.\n"
               + "# TYPE cardo_edge_authorize_total counter\n"
               + $"cardo_edge_authorize_total{{result=\"allowed\"}} {allowed}\n"
               + $"cardo_edge_authorize_total{{result=\"unauthorized\"}} {unauthorized}\n"
               + $"cardo_edge_authorize_total{{result=\"forbidden\"}} {forbidden}\n"
               + $"cardo_edge_authorize_total{{result=\"unavailable\"}} {unavailable}\n";
    }
}
