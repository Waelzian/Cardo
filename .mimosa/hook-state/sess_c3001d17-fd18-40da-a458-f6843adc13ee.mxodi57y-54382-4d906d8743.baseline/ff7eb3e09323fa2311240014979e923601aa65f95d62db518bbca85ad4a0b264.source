namespace Cardo.ServerControl.Services;

/// <summary>生产端等待信用超时；调用方应终止该 stream 并回 ERROR{timeout}。</summary>
public sealed class BulkCreditTimeoutException : Exception
{
    public BulkCreditTimeoutException()
        : base("等待代理信用窗口超时。")
    {
    }
}

/// <summary>
/// 按字节授予的发送窗口。仅允许一个生产端调用 <see cref="WaitAsync"/>，
/// 因此内部用 FIFO 等待队列而不是信号量，保证部分信用也能被准确消费。
/// </summary>
public sealed class BulkCreditWindow(long initialBytes)
{
    private readonly object _gate = new();
    private readonly Queue<Waiter> _waiters = new();
    private long _available = Math.Max(0, initialBytes);

    public long Available
    {
        get
        {
            lock (_gate)
            {
                return _available;
            }
        }
    }

    public async Task WaitAsync(int bytes, TimeSpan timeout, CancellationToken cancellationToken)
    {
        if (bytes <= 0)
        {
            return;
        }

        Waiter waiter;

        lock (_gate)
        {
            if (_available >= bytes)
            {
                _available -= bytes;
                return;
            }

            waiter = new Waiter(bytes);
            _waiters.Enqueue(waiter);
        }

        using var timeoutSource = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeoutSource.CancelAfter(timeout);

        try
        {
            await waiter.Signal.Task.WaitAsync(timeoutSource.Token);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            Remove(waiter);

            // 超时与 Grant 并发时信用可能已被授予并扣除，此时按成功继续。
            if (waiter.Signal.Task.IsCompleted)
            {
                return;
            }

            throw new BulkCreditTimeoutException();
        }
        catch
        {
            Remove(waiter);

            if (waiter.Signal.Task.IsCompleted)
            {
                return;
            }

            throw;
        }
    }

    public void Grant(long bytes)
    {
        if (bytes <= 0)
        {
            return;
        }

        List<TaskCompletionSource>? ready = null;

        lock (_gate)
        {
            _available += bytes;

            while (_waiters.Count > 0)
            {
                var waiter = _waiters.Peek();
                if (_available < waiter.Bytes)
                {
                    break;
                }

                _waiters.Dequeue();
                _available -= waiter.Bytes;
                (ready ??= []).Add(waiter.Signal);
            }
        }

        if (ready is not null)
        {
            foreach (var signal in ready)
            {
                signal.TrySetResult();
            }
        }
    }

    private void Remove(Waiter waiter)
    {
        lock (_gate)
        {
            if (_waiters.Count == 0)
            {
                return;
            }

            var kept = new Queue<Waiter>(_waiters.Count);
            while (_waiters.Count > 0)
            {
                var item = _waiters.Dequeue();
                if (!ReferenceEquals(item, waiter))
                {
                    kept.Enqueue(item);
                }
            }

            while (kept.Count > 0)
            {
                _waiters.Enqueue(kept.Dequeue());
            }
        }
    }

    private sealed class Waiter(int bytes)
    {
        public int Bytes { get; } = bytes;

        public TaskCompletionSource Signal { get; } =
            new(TaskCreationOptions.RunContinuationsAsynchronously);
    }
}
