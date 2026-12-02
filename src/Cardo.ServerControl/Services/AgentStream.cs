using System.Threading.Channels;
using Cardo.Agent.V1;
using Cardo.Shared.Abstractions;

namespace Cardo.ServerControl.Services;

/// <summary>
/// 代理侧流式响应的读取端。队列有界：消费者过慢时写入方会等待；
/// 等待超过 <c>stallTimeout</c> 则判定为慢消费者并中断该流，避免拖死整条控制连接。
/// </summary>
public sealed class AgentStream
{
    private readonly Channel<AgentMessage> _channel;
    private readonly TimeSpan _stallTimeout;

    public AgentStream(int capacity, TimeSpan stallTimeout)
    {
        _stallTimeout = stallTimeout;
        _channel = Channel.CreateBounded<AgentMessage>(new BoundedChannelOptions(Math.Max(1, capacity))
        {
            SingleReader = true,
            SingleWriter = false,
            FullMode = BoundedChannelFullMode.Wait,
            AllowSynchronousContinuations = false,
        });
    }

    public ChannelReader<AgentMessage> Reader => _channel.Reader;

    public Exception? Error { get; private set; }

    public async ValueTask<bool> WriteAsync(AgentMessage message, CancellationToken cancellationToken)
    {
        try
        {
            await _channel.Writer.WriteAsync(message, cancellationToken)
                .AsTask()
                .WaitAsync(_stallTimeout, cancellationToken);

            return true;
        }
        catch (TimeoutException)
        {
            Fail(new BusinessErrorException(
                504,
                "stream_stalled",
                "流式响应的消费速度过慢，已中断该流。"));
            return false;
        }
        catch (OperationCanceledException)
        {
            return false;
        }
        catch (ChannelClosedException)
        {
            return false;
        }
    }

    public void Complete() => _channel.Writer.TryComplete();

    public void Fail(Exception error)
    {
        Error = error;
        _channel.Writer.TryComplete(error);
    }
}
