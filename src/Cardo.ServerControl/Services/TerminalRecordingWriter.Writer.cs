using System.Buffers;
using System.Text.Json;

namespace Cardo.ServerControl.Services;

public sealed partial class TerminalRecordingWriter
{
    private async Task RunWriterAsync()
    {
        Exception? failure = null;
        var aborted = false;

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
                catch (Exception ex)
                {
                    failure = ex;
                    aborted = true;
                    break;
                }
                finally
                {
                    ArrayPool<byte>.Shared.Return(record.Buffer);
                }
            }
        }
        catch (Exception ex)
        {
            failure ??= ex;
        }
        finally
        {
            if (aborted || failure is not null)
            {
                // 先完成队列唤醒等待写入的调用方，再归还队列中残留缓冲区。
                _queue.Writer.TryComplete(failure ?? new IOException("终端录制写入已中止。"));
                while (_queue.Reader.TryRead(out var leftover))
                {
                    ArrayPool<byte>.Shared.Return(leftover.Buffer);
                }
            }
            else
            {
                _queue.Writer.TryComplete();
            }

            Exception? cleanupError = null;
            try
            {
                await _file.FlushAsync();
            }
            catch (Exception ex)
            {
                cleanupError = ex;
            }

            try
            {
                await _file.DisposeAsync();
            }
            catch (Exception ex)
            {
                cleanupError ??= ex;
            }

            var error = failure ?? cleanupError;
            if (error is not null)
            {
                Volatile.Write(ref _writerError, error);
            }

            Volatile.Write(ref _stopped, true);
            _result = new TerminalRecordingResult(
                _bytes,
                SafeHash(),
                _truncated,
                ErrorMessage(error));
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

    private static string? ErrorMessage(Exception? error)
    {
        if (error is null)
        {
            return null;
        }

        var message = error.GetBaseException().Message;
        return string.IsNullOrWhiteSpace(message) ? error.GetType().Name : message;
    }

    private string SafeHash()
    {
        try
        {
            return Convert.ToHexString(_hash.GetHashAndReset()).ToLowerInvariant();
        }
        catch
        {
            return string.Empty;
        }
    }
}
