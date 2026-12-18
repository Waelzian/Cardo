using Cardo.Agent.V1;
using Google.Protobuf;

namespace Cardo.ServerControl.Services;

public sealed partial class BulkStream
{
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
}
