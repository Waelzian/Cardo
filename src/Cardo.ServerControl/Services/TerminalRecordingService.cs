using System.Diagnostics;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Cardo.ServerControl.Contracts;
using Microsoft.Extensions.Options;

namespace Cardo.ServerControl.Services;

public sealed record TerminalRecordingResult(long Bytes, string Sha256);

/// <summary>
/// 实时写入 asciicast v2（NDJSON）录制文件；不依赖任何外部录制库。
/// 首行是文件头，后续每帧为 <c>[elapsedSec, "o", text]</c>。
/// </summary>
public sealed class TerminalRecordingWriter : IDisposable
{
    private readonly FileStream _file;
    private readonly IncrementalHash _hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
    private readonly Decoder _decoder = new UTF8Encoding(false, false).GetDecoder();
    private readonly Stopwatch _clock = Stopwatch.StartNew();
    private readonly object _gate = new();
    private long _bytes;
    private TerminalRecordingResult? _result;

    internal TerminalRecordingWriter(string path, int width, int height)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        _file = new FileStream(path, FileMode.Create, FileAccess.Write, FileShare.Read, 8192);

        var header = JsonSerializer.Serialize(new
        {
            version = 2,
            width = Math.Max(1, width),
            height = Math.Max(1, height),
            timestamp = DateTimeOffset.UtcNow.ToUnixTimeSeconds(),
        });

        Append(Encoding.UTF8.GetBytes(header + "\n"));
    }

    public void WriteOutput(ReadOnlySpan<byte> data)
    {
        if (data.Length == 0)
        {
            return;
        }

        lock (_gate)
        {
            if (_result is not null)
            {
                return;
            }

            var count = _decoder.GetCharCount(data, false);
            if (count == 0)
            {
                return;
            }

            var chars = new char[count];
            _decoder.GetChars(data, chars, false);

            var line = JsonSerializer.Serialize(new object?[]
            {
                Math.Round(_clock.Elapsed.TotalSeconds, 3),
                "o",
                new string(chars),
            });

            Append(Encoding.UTF8.GetBytes(line + "\n"));
        }
    }

    public TerminalRecordingResult Finish()
    {
        lock (_gate)
        {
            if (_result is not null)
            {
                return _result;
            }

            _file.Flush();
            _file.Dispose();

            var sha256 = Convert.ToHexString(_hash.GetHashAndReset()).ToLowerInvariant();
            _result = new TerminalRecordingResult(_bytes, sha256);
            return _result;
        }
    }

    public void Dispose()
    {
        try
        {
            Finish();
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

    private void Append(byte[] payload)
    {
        _file.Write(payload);
        _file.Flush();
        _hash.AppendData(payload);
        _bytes += payload.Length;
    }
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
        => new(GetPath(serverId, sessionId), width, height);

    public bool Exists(Guid serverId, Guid sessionId) => File.Exists(GetPath(serverId, sessionId));

    public async Task<byte[]?> ReadAsync(Guid serverId, Guid sessionId, CancellationToken cancellationToken)
    {
        var path = GetPath(serverId, sessionId);
        return File.Exists(path)
            ? await File.ReadAllBytesAsync(path, cancellationToken)
            : null;
    }
}
