using System.Collections.Concurrent;
using System.Security.Cryptography;
using Cardo.ServerControl.Contracts;
using Microsoft.Extensions.Options;

namespace Cardo.ServerControl.Services;

public sealed record TerminalTicket(
    Guid ServerId,
    Guid SessionId,
    Guid? UserId,
    string? UserName,
    DateTimeOffset ExpiresAt);

/// <summary>进程内一次性 WebSocket ticket；30 秒有效，消费即失效。</summary>
public sealed class TerminalTicketStore(IOptions<ServerRecordingOptions> options)
{
    private readonly ConcurrentDictionary<string, TerminalTicket> _tickets =
        new(StringComparer.Ordinal);

    public (string Ticket, TerminalTicket Value) Issue(
        Guid serverId,
        Guid sessionId,
        Guid? userId,
        string? userName)
    {
        var seconds = Math.Clamp(options.Value.TerminalTicketSeconds, 5, 300);
        var ticket = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32))
            .Replace('+', '-')
            .Replace('/', '_')
            .TrimEnd('=');

        var value = new TerminalTicket(
            serverId,
            sessionId,
            userId,
            userName,
            DateTimeOffset.UtcNow.AddSeconds(seconds));

        _tickets[ticket] = value;
        Sweep();
        return (ticket, value);
    }

    /// <summary>非消费校验：ticket 存在且未过期时返回；用于消费前检查绑定与配额。</summary>
    public TerminalTicket? Peek(string? ticket)
    {
        if (string.IsNullOrWhiteSpace(ticket)
            || !_tickets.TryGetValue(ticket, out var value))
        {
            return null;
        }

        if (value.ExpiresAt < DateTimeOffset.UtcNow)
        {
            _tickets.TryRemove(new KeyValuePair<string, TerminalTicket>(ticket, value));
            return null;
        }

        return value;
    }

    public TerminalTicket? Consume(string? ticket)
    {
        if (string.IsNullOrWhiteSpace(ticket))
        {
            return null;
        }

        if (!_tickets.TryRemove(ticket, out var value))
        {
            return null;
        }

        return value.ExpiresAt >= DateTimeOffset.UtcNow ? value : null;
    }

    private void Sweep()
    {
        var now = DateTimeOffset.UtcNow;

        foreach (var entry in _tickets)
        {
            if (entry.Value.ExpiresAt < now)
            {
                _tickets.TryRemove(entry.Key, out _);
            }
        }
    }
}
