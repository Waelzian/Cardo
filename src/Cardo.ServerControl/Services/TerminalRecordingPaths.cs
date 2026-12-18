using Cardo.ServerControl.Contracts;
using Microsoft.Extensions.Options;

namespace Cardo.ServerControl.Services;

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
