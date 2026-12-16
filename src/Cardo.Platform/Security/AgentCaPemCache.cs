namespace Cardo.Platform.Security;

/// <summary>面板共享代理 CA 证书 PEM 的进程内只读缓存；CA 创建后不再变更。</summary>
public sealed class AgentCaPemCache
{
    private volatile string? _caPem;

    public bool TryGet(out string caPem)
    {
        var value = _caPem;
        if (!string.IsNullOrEmpty(value))
        {
            caPem = value;
            return true;
        }

        caPem = string.Empty;
        return false;
    }

    public void Set(string caPem)
    {
        if (!string.IsNullOrWhiteSpace(caPem))
        {
            _caPem = caPem;
        }
    }
}
