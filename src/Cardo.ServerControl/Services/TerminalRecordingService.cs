using System.Buffers;
using System.Diagnostics;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Threading.Channels;

namespace Cardo.ServerControl.Services;

public sealed record TerminalRecordingResult(
    long Bytes,
    string Sha256,
    bool Truncated,
    string? Error = null);

/// <summary>
/// 实时写入 asciicast v2（NDJSON）录制文件；不依赖任何外部录制库。
/// 首行是文件头，后续每帧为 <c>[elapsedSec, "o", text]</c>。
/// 写盘走单写协程 + 有界队列，输出过快时由终端泵自然等待；超出字节上限后停止写入并标记截断。
/// 写入失败会记录错误并关闭队列，保证实时输出不被录制故障拖死。
/// </summary>
public sealed partial class TerminalRecordingWriter : IAsyncDisposable
{
    private readonly FileStream _file;
    private readonly IncrementalHash _hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
    private readonly Decoder _decoder = new UTF8Encoding(false, false).GetDecoder();
    private readonly object _decodeGate = new();
    private readonly Stopwatch _clock = Stopwatch.StartNew();
    private readonly Channel<Record> _queue = Channel.CreateBounded<Record>(new BoundedChannelOptions(256)
    {
        SingleReader = true,
        SingleWriter = false,
        FullMode = BoundedChannelFullMode.Wait,
    });

    private readonly long _maxBytes;
    private readonly Task _writerTask;
    private long _bytes;
    private bool _truncated;
    private bool _stopped;
    private Exception? _writerError;
    private TerminalRecordingResult? _result;

    internal TerminalRecordingWriter(string path, int width, int height, long maxBytes)
    {
        _maxBytes = maxBytes;

        var directory = Path.GetDirectoryName(path);
        if (!string.IsNullOrEmpty(directory))
        {
            Directory.CreateDirectory(directory);
        }

        var options = new FileStreamOptions
        {
            Mode = FileMode.CreateNew,
            Access = FileAccess.Write,
            Share = FileShare.Read,
            BufferSize = 64 * 1024,
            Options = FileOptions.Asynchronous | FileOptions.SequentialScan,
        };

        if (!OperatingSystem.IsWindows())
        {
            options.UnixCreateMode = UnixFileMode.UserRead | UnixFileMode.UserWrite;
        }

        _file = new FileStream(path, options);

        var header = JsonSerializer.Serialize(new
        {
            version = 2,
            width = Math.Max(1, width),
            height = Math.Max(1, height),
            timestamp = DateTimeOffset.UtcNow.ToUnixTimeSeconds(),
        });

        try
        {
            Append(Encoding.UTF8.GetBytes(header + "\n"));
        }
        catch
        {
            try
            {
                _hash.Dispose();
            }
            catch
            {
                // 构造失败清理，忽略二次异常。
            }

            try
            {
                _file.Dispose();
            }
            catch
            {
                // 构造失败清理，忽略二次异常。
            }

            throw;
        }

        _writerTask = RunWriterAsync();
    }

    public bool Truncated => Volatile.Read(ref _truncated);

    public async ValueTask WriteOutputAsync(ReadOnlyMemory<byte> data, CancellationToken cancellationToken)
    {
        if (data.IsEmpty
            || Volatile.Read(ref _truncated)
            || Volatile.Read(ref _stopped)
            || Volatile.Read(ref _writerError) is not null)
        {
            return;
        }

        var text = Decode(data.Span);
        if (text.Length == 0)
        {
            return;
        }

        var line = JsonSerializer.Serialize(new object?[]
        {
            Math.Round(_clock.Elapsed.TotalSeconds, 3),
            "o",
            text,
        }) + "\n";

        var length = Encoding.UTF8.GetByteCount(line);
        var buffer = ArrayPool<byte>.Shared.Rent(length);
        Encoding.UTF8.GetBytes(line, buffer);

        try
        {
            await _queue.Writer.WriteAsync(new Record(buffer, length), cancellationToken);
        }
        catch (ChannelClosedException)
        {
            ArrayPool<byte>.Shared.Return(buffer);
        }
        catch (OperationCanceledException)
        {
            ArrayPool<byte>.Shared.Return(buffer);
            throw;
        }
        catch
        {
            // 录制写入失败不应中断实时输出；错误由写协程记录到结果。
            ArrayPool<byte>.Shared.Return(buffer);
        }
    }

    public async Task<TerminalRecordingResult> FinishAsync()
    {
        _queue.Writer.TryComplete();
        try
        {
            await _writerTask;
        }
        catch (Exception ex)
        {
            Volatile.Write(ref _writerError, ex);
            Volatile.Write(ref _stopped, true);
        }

        if (_result is { } result)
        {
            return result;
        }

        var error = Volatile.Read(ref _writerError);
        _result = new TerminalRecordingResult(
            _bytes,
            SafeHash(),
            _truncated,
            ErrorMessage(error));
        return _result;
    }

    public async ValueTask DisposeAsync()
    {
        try
        {
            await FinishAsync();
        }
        catch (Exception ex)
        {
            Volatile.Write(ref _writerError, ex);
        }
        finally
        {
            try
            {
                _hash.Dispose();
            }
            catch
            {
                // 释放阶段不再抛错掩盖原始结果。
            }
        }
    }

    private readonly record struct Record(byte[] Buffer, int Length);
}
