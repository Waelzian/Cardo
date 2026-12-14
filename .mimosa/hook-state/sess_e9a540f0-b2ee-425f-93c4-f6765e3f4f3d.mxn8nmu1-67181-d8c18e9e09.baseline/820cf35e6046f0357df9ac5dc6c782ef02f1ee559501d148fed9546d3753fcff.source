using System.Buffers;
using System.Diagnostics;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Threading.Channels;
using Cardo.ServerControl.Contracts;
using Microsoft.Extensions.Options;

namespace Cardo.ServerControl.Services;

public sealed record TerminalRecordingResult(long Bytes, string Sha256, bool Truncated);

/// <summary>
/// 实时写入 asciicast v2（NDJSON）录制文件；不依赖任何外部录制库。
/// 首行是文件头，后续每帧为 <c>[elapsedSec, "o", text]</c>。
/// 写盘走单写协程 + 有界队列，输出过快时由终端泵自然等待；超出字节上限后停止写入并标记截断。
/// </summary>
public sealed class TerminalRecordingWriter : IAsyncDisposable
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

        Append(Encoding.UTF8.GetBytes(header + "\n"));
        _writerTask = RunWriterAsync();
    }

    public bool Truncated => Volatile.Read(ref _truncated);

    public async ValueTask WriteOutputAsync(ReadOnlyMemory<byte> data, CancellationToken cancellationToken)
    {
        if (data.IsEmpty || Volatile.Read(ref _truncated))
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
        catch
        {
            ArrayPool<byte>.Shared.Return(buffer);
            throw;
        }
    }

    public async Task<TerminalRecordingResult> FinishAsync()
    {
        _queue.Writer.TryComplete();
        await _writerTask;
        return _result ??= new TerminalRecordingResult(_bytes, Hash(), _truncated);
    }

    public async ValueTask DisposeAsync()
    {
        try
        {
            await FinishAsync();
        }
        catch (IOException)
        {
            // 断线收尾时文件可能已被外部移走，忽略。
        }
        finally
        {
            _hash.Dispose();
        }
    }

    private async Task RunWriterAsync()
    {
        try
        {
            await foreach (var record in _queue.Reader.ReadAllAsync())
            {
                try
                {
                    if (_truncated)
                    {
                        continue;
                    }

                    if (_bytes + record.Length > _maxBytes)
                    {
                        _truncated = true;
                        continue;
                    }

                    await _file.WriteAsync(record.Buffer.AsMemory(0, record.Length));
                    _hash.AppendData(record.Buffer, 0, record.Length);
                    _bytes += record.Length;
                }
                finally
                {
                    ArrayPool<byte>.Shared.Return(record.Buffer);
                }
            }
        }
        finally
        {
            await _file.FlushAsync();
            await _file.DisposeAsync();
            _result = new TerminalRecordingResult(_bytes, Hash(), _truncated);
        }
    }

    private string Decode(ReadOnlySpan<byte> data)
    {
        lock (_decodeGate)
        {
            var count = _decoder.GetCharCount(data, false);
            if (count == 0)
            {
                return string.Empty;
            }

            var chars = count <= 1024 ? stackalloc char[count] : new char[count];
            var written = _decoder.GetChars(data, chars, false);
            return new string(chars[..written]);
        }
    }

    private void Append(byte[] payload)
    {
        _file.Write(payload);
        _hash.AppendData(payload);
        _bytes += payload.Length;
    }

    private string Hash()
        => Convert.ToHexString(_hash.GetHashAndReset()).ToLowerInvariant();

    private readonly record struct Record(byte[] Buffer, int Length);
}

/// <summary>按服务器/会话管理录制文件路径与写入器。</summary>
public sealed class TerminalRecordingService(IOptions<ServerRecordingOptions> options)
{
    public string RootPath
    {
        get
        {
            var configured = string.IsNullOrWhiteSpace(options.Value.RecordingsPath)
                ? "recordings"
                : options.Value.RecordingsPath;
            return Path.GetFullPath(configured);
        }
    }

    public string GetPath(Guid serverId, Guid sessionId)
        => Path.Combine(RootPath, serverId.ToString("N"), sessionId.ToString("N") + ".cast");

    public TerminalRecordingWriter Start(Guid serverId, Guid sessionId, int width, int height)
        => new(
            GetPath(serverId, sessionId),
            width,
            height,
            Math.Max(1024 * 1024, options.Value.MaxRecordingBytes));

    public bool Exists(Guid serverId, Guid sessionId) => File.Exists(GetPath(serverId, sessionId));

    public FileInfo? GetFile(Guid serverId, Guid sessionId)
    {
        var path = GetPath(serverId, sessionId);
        return File.Exists(path) ? new FileInfo(path) : null;
    }

    public void Delete(Guid serverId, Guid sessionId)
    {
        try
        {
            File.Delete(GetPath(serverId, sessionId));
        }
        catch (IOException)
        {
            // 文件可能已被清理任务删除。
        }
    }

    /// <summary>手动清理使用：文件不存在视为成功，占用或权限不足返回失败。</summary>
    public bool TryDelete(Guid serverId, Guid sessionId)
    {
        try
        {
            File.Delete(GetPath(serverId, sessionId));
            return true;
        }
        catch (FileNotFoundException)
        {
            return true;
        }
        catch (DirectoryNotFoundException)
        {
            return true;
        }
        catch (IOException)
        {
            return false;
        }
        catch (UnauthorizedAccessException)
        {
            return false;
        }
    }
}
