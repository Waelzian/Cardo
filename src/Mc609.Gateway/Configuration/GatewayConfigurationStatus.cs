using System.Collections.Concurrent;
using Mc609.Shared.Abstractions;

namespace Mc609.Gateway.Configuration;

public sealed record GatewayApplyOutcome(
    long Version,
    string Status,
    DateTimeOffset? AppliedAt,
    string? Error)
{
    public const string Applied = "applied";
    public const string Pending = "pending";
    public const string Failed = "failed";
}

/// <summary>
/// 实例本地的配置应用状态。保存与手动重试都通过这里等待 YARP 的 ConfigurationApplied；
/// 不落库，重启后从 pointer 重新加载并再次确认。
/// </summary>
public sealed class GatewayConfigurationStatus(IClock clock)
{
    private readonly object _gate = new();
    private readonly ConcurrentDictionary<long, List<TaskCompletionSource<bool>>> _waiters = new();

    private long _desiredVersion;
    private long _appliedVersion;
    private long _errorVersion;
    private DateTimeOffset? _appliedAt;
    private string? _lastError;

    public long DesiredVersion
    {
        get
        {
            lock (_gate)
            {
                return _desiredVersion;
            }
        }
    }

    public long AppliedVersion
    {
        get
        {
            lock (_gate)
            {
                return _appliedVersion;
            }
        }
    }

    public DateTimeOffset? AppliedAt
    {
        get
        {
            lock (_gate)
            {
                return _appliedAt;
            }
        }
    }

    public string? LastError
    {
        get
        {
            lock (_gate)
            {
                return _lastError;
            }
        }
    }

    public string Status
    {
        get
        {
            lock (_gate)
            {
                return ResolveStatus();
            }
        }
    }

    public GatewayApplyOutcome Snapshot()
    {
        lock (_gate)
        {
            return new GatewayApplyOutcome(_desiredVersion, ResolveStatus(), _appliedAt, _lastError);
        }
    }

    /// <summary>
    /// 登记 pointer 的当前版本。回滚到旧版本时 desired 随 pointer 下降，
    /// 因此不能只取最大值；同一版本重试时保留上次失败信息。
    /// </summary>
    public void Expect(long version)
    {
        lock (_gate)
        {
            if (version != _desiredVersion)
            {
                _desiredVersion = version;
                _lastError = null;
                _errorVersion = 0;
            }
        }
    }

    public void MarkApplied(long version)
    {
        List<TaskCompletionSource<bool>> completed;
        lock (_gate)
        {
            // 以最后一次实际应用的配置为准；回滚到旧版本时 applied 也随之回退。
            // 启动时的空配置 0 或被新版本取代的旧回调不覆盖当前目标版本。
            if (version == _desiredVersion || version > _appliedVersion)
            {
                _appliedVersion = version;
                _appliedAt = clock.UtcNow;
            }

            if (version >= _errorVersion)
            {
                _lastError = null;
                _errorVersion = 0;
            }

            completed = TakeWaiters(version);
        }

        Complete(completed, true);
    }

    public void MarkFailed(long version, string error)
    {
        List<TaskCompletionSource<bool>> completed;
        lock (_gate)
        {
            // 只有当前目标版本的失败才算失败；被新版本取代后随新版本。
            if (version >= _desiredVersion)
            {
                _errorVersion = version;
                _lastError = Truncate(error);
            }

            completed = TakeWaiters(version);
        }

        Complete(completed, false);
    }

    public async Task<GatewayApplyOutcome> WaitForAppliedAsync(
        long version,
        TimeSpan timeout,
        CancellationToken cancellationToken)
    {
        var completion = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);

        lock (_gate)
        {
            var current = ResolveStatus();
            if (_appliedVersion >= version && version > 0)
            {
                return new GatewayApplyOutcome(_desiredVersion, GatewayApplyOutcome.Applied, _appliedAt, null);
            }

            if (_errorVersion >= version && _lastError is not null)
            {
                return new GatewayApplyOutcome(_desiredVersion, GatewayApplyOutcome.Failed, _appliedAt, _lastError);
            }

            if (version == 0 && current == GatewayApplyOutcome.Applied)
            {
                return new GatewayApplyOutcome(_desiredVersion, GatewayApplyOutcome.Applied, _appliedAt, null);
            }

            _waiters.GetOrAdd(version, _ => []).Add(completion);
        }

        using var timeoutSource = new CancellationTokenSource(timeout);
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(
            cancellationToken,
            timeoutSource.Token);

        try
        {
            await completion.Task.WaitAsync(linked.Token);
        }
        catch (OperationCanceledException)
        {
            // 超时或调用方取消都返回当前状态，不把保存结果变成失败。
        }
        finally
        {
            lock (_gate)
            {
                if (_waiters.TryGetValue(version, out var list))
                {
                    list.Remove(completion);
                }
            }
        }

        return SnapshotFor(version);
    }

    private GatewayApplyOutcome SnapshotFor(long version)
    {
        lock (_gate)
        {
            var status = ResolveStatus();
            return new GatewayApplyOutcome(
                version,
                status,
                _appliedAt,
                status == GatewayApplyOutcome.Failed ? _lastError : null);
        }
    }

    private string ResolveStatus()
    {
        if (_desiredVersion == 0 && _appliedVersion == 0)
        {
            // 从未发布过快照视为空配置已应用；但启动加载失败（数据库不可用等）
            // 会留下错误记录，此时不能误报“已生效”。
            return _lastError is not null
                ? GatewayApplyOutcome.Failed
                : GatewayApplyOutcome.Applied;
        }

        if (_appliedVersion >= _desiredVersion)
        {
            return GatewayApplyOutcome.Applied;
        }

        if (_lastError is not null && _errorVersion >= _desiredVersion)
        {
            return GatewayApplyOutcome.Failed;
        }

        return GatewayApplyOutcome.Pending;
    }

    private List<TaskCompletionSource<bool>> TakeWaiters(long version)
    {
        var completed = new List<TaskCompletionSource<bool>>();
        foreach (var (target, list) in _waiters)
        {
            if (target > version)
            {
                continue;
            }

            completed.AddRange(list);
            _waiters.TryRemove(target, out _);
        }

        return completed;
    }

    private static void Complete(List<TaskCompletionSource<bool>> waiters, bool success)
    {
        foreach (var waiter in waiters)
        {
            waiter.TrySetResult(success);
        }
    }

    private static string Truncate(string value)
        => value.Length <= 500 ? value : value[..500];
}
