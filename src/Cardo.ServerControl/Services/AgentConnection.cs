using System.Collections.Concurrent;
using System.Threading.Channels;
using Cardo.Agent.V1;

namespace Cardo.ServerControl.Services;

/// <summary>代理握手后上报的会话信息。</summary>
public sealed record ServerAgentPeer(
    string AgentVersion,
    string Os,
    string Arch,
    IReadOnlyList<string> Capabilities);

/// <summary>代理侧流式响应的读取端；异常通过 <see cref="Reader"/> 完成时抛出。</summary>
public sealed class AgentStream
{
    private readonly Channel<AgentMessage> _channel =
        Channel.CreateUnbounded<AgentMessage>(new UnboundedChannelOptions { SingleReader = true });

    public ChannelReader<AgentMessage> Reader => _channel.Reader;

    public Exception? Error { get; private set; }

    public bool TryWrite(AgentMessage message) => _channel.Writer.TryWrite(message);

    public void Complete() => _channel.Writer.TryComplete();

    public void Fail(Exception error)
    {
        Error = error;
        _channel.Writer.TryComplete(error);
    }
}

/// <summary>
/// 单个在线代理的会话连接：出站队列、请求-响应关联表与流式订阅表。
/// 读写都在进程内完成，不落库。
/// </summary>
public sealed class AgentConnection(Guid serverId)
{
    private readonly Channel<ServerMessage> _outbound =
        Channel.CreateUnbounded<ServerMessage>(new UnboundedChannelOptions { SingleReader = true });

    private readonly ConcurrentDictionary<string, TaskCompletionSource<AgentMessage>> _pending =
        new(StringComparer.Ordinal);

    private readonly ConcurrentDictionary<string, AgentStream> _streams =
        new(StringComparer.Ordinal);

    public Guid ServerId { get; } = serverId;

    public ServerAgentPeer? Peer { get; set; }

    public ChannelReader<ServerMessage> Outbound => _outbound.Reader;

    public bool Send(ServerMessage message) => _outbound.Writer.TryWrite(message);

    public TaskCompletionSource<AgentMessage> RegisterPending(string key)
    {
        var source = new TaskCompletionSource<AgentMessage>(
            TaskCreationOptions.RunContinuationsAsynchronously);
        _pending[key] = source;
        return source;
    }

    public void RemovePending(string key) => _pending.TryRemove(key, out _);

    public bool CompletePending(string key, AgentMessage message)
        => _pending.TryRemove(key, out var source) && source.TrySetResult(message);

    public AgentStream RegisterStream(string key)
    {
        var stream = new AgentStream();
        _streams[key] = stream;
        return stream;
    }

    public void RemoveStream(string key, AgentStream stream)
        => _streams.TryRemove(new KeyValuePair<string, AgentStream>(key, stream));

    public bool DeliverToStream(string key, AgentMessage message)
        => _streams.TryGetValue(key, out var stream) && stream.TryWrite(message);

    public void CompleteStream(string key)
    {
        if (_streams.TryRemove(key, out var stream))
        {
            stream.Complete();
        }
    }

    public void FailAll(Exception error)
    {
        _outbound.Writer.TryComplete();

        foreach (var entry in _pending)
        {
            entry.Value.TrySetException(error);
        }

        _pending.Clear();

        foreach (var entry in _streams)
        {
            entry.Value.Fail(error);
        }

        _streams.Clear();
    }
}
