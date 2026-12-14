using System.Runtime.CompilerServices;
using System.Threading.Channels;
using Cardo.Agent.V1;
using Cardo.Shared.Abstractions;
using Google.Protobuf;

namespace Cardo.ServerControl.Services;

/// <summary>bulk 流类型，取值与 Agent 协议一致。</summary>
public static class BulkStreamTypes
{
    public const uint Download = 1;
    public const uint Upload = 2;
    public const uint Terminal = 3;
    public const uint ContainerLogs = 4;

    /// <summary>跟随型日志（journalctl -f / tail -F / logs -f）。</summary>
    public const uint LogFollow = 5;
}

public enum BulkEventKind
{
    Data,
    End,
    Error,
}

/// <summary>bulk 流上的数据事件；<see cref="Data"/> 只在 <see cref="BulkEventKind.Data"/> 时有效。</summary>
public sealed record BulkEvent(
    BulkEventKind Kind,
    ReadOnlyMemory<byte> Data,
    string Sha256,
    ulong TotalBytes,
    string ErrorCode,
    string ErrorMessage);

/// <summary>
/// 单条 bulk 流的读端与写端。出站按字节信用窗口节流；入站按窗口校验，
/// 消费过半自动补授，因此内存上限固定在约 1MiB/流。
/// </summary>
public sealed class BulkStream
{
    public const int MaxPayloadBytes = 256 * 1024;
    public const int InitialWindowBytes = 1024 * 1024;
    private const int CreditThresholdBytes = InitialWindowBytes / 2;
    private static readonly TimeSpan CreditTimeout = TimeSpan.FromSeconds(30);

    private readonly Channel<BulkEvent> _events = Channel.CreateUnbounded<BulkEvent>(
        new UnboundedChannelOptions
        {
            SingleReader = true,
            AllowSynchronousContinuations = false,
        });

    private readonly Channel<AgentMessage> _controlEvents = Channel.CreateUnbounded<AgentMessage>(
        new UnboundedChannelOptions
        {
            SingleReader = true,
            AllowSynchronousContinuations = false,
        });

    private readonly BulkCreditWindow _outbound = new(InitialWindowBytes);
    private readonly TaskCompletionSource _completion =
        new(TaskCreationOptions.RunContinuationsAsynchronously);

    private long _inboundAllowed = InitialWindowBytes;
    private long _consumedSinceGrant;
    private long _sequence;
    private ulong _inboundSequence;
    private int _closed;

    internal BulkStream(
        string id,
        uint streamType,
        Func<BulkFrame, CancellationToken, ValueTask> send,
        Action release)
    {
        Id = id;
        StreamType = streamType;
        Send = send;
        Release = release;
    }

    public string Id { get; }

    public uint StreamType { get; }

    public ChannelReader<BulkEvent> Reader => _events.Reader;

    /// <summary>控制流上与当前流关联的消息（如 <c>TerminalClosed</c>）。</summary>
    public ChannelReader<AgentMessage> ControlReader => _controlEvents.Reader;

    public Task Completion => _completion.Task;

    private Func<BulkFrame, CancellationToken, ValueTask> Send { get; }

    private Action Release { get; }

    public async ValueTask SendDataAsync(ReadOnlyMemory<byte> data, CancellationToken cancellationToken)
    {
        while (data.Length > 0)
        {
            ThrowIfClosed();

            var take = Math.Min(data.Length, MaxPayloadBytes);
            var chunk = data[..take];

            await _outbound.WaitAsync(take, CreditTimeout, cancellationToken);
            ThrowIfClosed();

            var sequence = (ulong)Interlocked.Increment(ref _sequence) - 1;
            await SendFrameAsync(new BulkFrame
            {
                Kind = BulkFrame.Types.Kind.Data,
                StreamId = Id,
                StreamType = StreamType,
                Seq = sequence,
                Payload = ByteString.CopyFrom(chunk.Span),
            }, cancellationToken);

            data = data[take..];
        }
    }

    public ValueTask SendEndAsync(string sha256, ulong totalBytes, CancellationToken cancellationToken)
        => SendFrameAsync(new BulkFrame
        {
            Kind = BulkFrame.Types.Kind.End,
            StreamId = Id,
            StreamType = StreamType,
            Sha256 = sha256,
            TotalBytes = totalBytes,
        }, cancellationToken);

    public ValueTask SendErrorAsync(string code, string message, CancellationToken cancellationToken)
        => SendFrameAsync(new BulkFrame
        {
            Kind = BulkFrame.Types.Kind.Error,
            StreamId = Id,
            StreamType = StreamType,
            ErrorCode = code,
            ErrorMessage = message,
        }, cancellationToken);

    /// <summary>对端授予本流可继续发送的字节数。</summary>
    public void Grant(long bytes) => _outbound.Grant(bytes);

    /// <summary>校验代理数据帧序号严格连续；乱序或重放帧直接判协议错误。</summary>
    internal bool AcceptInboundSequence(ulong sequence)
    {
        if (sequence != _inboundSequence)
        {
            return false;
        }

        _inboundSequence++;
        return true;
    }

    /// <summary>投递一帧数据；信用按消费补授，不在这里放行。</summary>
    internal void DeliverData(ReadOnlyMemory<byte> data, ulong totalHint)
    {
        if (data.Length > _inboundAllowed)
        {
            Fail(new BusinessErrorException(
                502,
                "agent_protocol_error",
                "代理发送的数据超过信用窗口。"));
            return;
        }

        _inboundAllowed -= data.Length;
        _events.Writer.TryWrite(new BulkEvent(
            BulkEventKind.Data,
            data,
            string.Empty,
            totalHint,
            string.Empty,
            string.Empty));
    }

    /// <summary>读取数据事件；每消费过半窗口补授一次信用。</summary>
    public async IAsyncEnumerable<BulkEvent> ReadAsync(
        [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        await foreach (var item in _events.Reader.ReadAllAsync(cancellationToken))
        {
            if (item.Kind == BulkEventKind.Data && item.Data.Length > 0)
            {
                _consumedSinceGrant += item.Data.Length;

                if (_consumedSinceGrant >= CreditThresholdBytes)
                {
                    var credit = _consumedSinceGrant;
                    _consumedSinceGrant = 0;
                    _inboundAllowed += credit;

                    // END 可能已到达；流结束后补授无意义，不能因此中断读取。
                    try
                    {
                        await SendFrameAsync(new BulkFrame
                        {
                            Kind = BulkFrame.Types.Kind.Credit,
                            StreamId = Id,
                            StreamType = StreamType,
                            CreditBytes = (ulong)credit,
                        }, cancellationToken);
                    }
                    catch (BusinessErrorException)
                    {
                        // 通道已关闭或流已结束，继续把已缓冲的数据交给调用方。
                    }
                }
            }

            yield return item;
        }
    }

    internal void DeliverEnd(string sha256, ulong totalBytes)
    {
        _events.Writer.TryWrite(new BulkEvent(
            BulkEventKind.End,
            default,
            sha256,
            totalBytes,
            string.Empty,
            string.Empty));
        _completion.TrySetResult();
        Close();
    }

    internal void DeliverError(string code, string message)
    {
        var error = BulkErrorMapper.ToException(code, message);
        _events.Writer.TryWrite(new BulkEvent(
            BulkEventKind.Error,
            default,
            string.Empty,
            0,
            code,
            message));
        _completion.TrySetException(error);
        Close();
    }

    internal bool DeliverControl(AgentMessage message) => _controlEvents.Writer.TryWrite(message);

    internal void Fail(Exception error)
    {
        _events.Writer.TryWrite(new BulkEvent(
            BulkEventKind.Error,
            default,
            string.Empty,
            0,
            "agent_bulk_disconnected",
            error.Message));
        _completion.TrySetException(error);
        Close();
    }

    internal void Close()
    {
        if (Interlocked.Exchange(ref _closed, 1) != 0)
        {
            return;
        }

        _events.Writer.TryComplete();
        _controlEvents.Writer.TryComplete();
        _completion.TrySetResult();
        Release();
    }

    private async ValueTask SendFrameAsync(BulkFrame frame, CancellationToken cancellationToken)
    {
        ThrowIfClosed();
        await Send(frame, cancellationToken);
    }

    private void ThrowIfClosed()
    {
        if (!_completion.Task.IsCompleted)
        {
            return;
        }

        if (_completion.Task.IsFaulted)
        {
            throw _completion.Task.Exception!.InnerException
                  ?? new BusinessErrorException(502, "agent_protocol_error", "代理数据通道已中断。");
        }

        throw new BusinessErrorException(409, "agent_stream_closed", "数据流已结束。");
    }
}
