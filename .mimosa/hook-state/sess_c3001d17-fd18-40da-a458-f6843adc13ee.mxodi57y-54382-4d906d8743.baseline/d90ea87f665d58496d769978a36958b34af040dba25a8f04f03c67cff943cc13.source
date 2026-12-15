namespace Cardo.Identity.Stores;

public static class DeviceCodeStatuses
{
    public const string Pending = "pending";
    public const string Approved = "approved";
    public const string Denied = "denied";
    public const string Consumed = "consumed";
    public const string Expired = "expired";
}

public sealed record DeviceCodeRecord(
    Guid Id,
    string DeviceCodeHash,
    string UserCode,
    string ClientId,
    Guid? UserId,
    Guid? Sid,
    string Scope,
    string? GrantedScope,
    string? ResourceIdentifier,
    string Status,
    int IntervalSeconds,
    DateTimeOffset? LastPolledAt,
    bool OfflineAccessGranted,
    DateTimeOffset? AuthTime,
    IReadOnlyList<string> Amr,
    DateTimeOffset CreatedAt,
    DateTimeOffset ExpiresAt,
    DateTimeOffset? ApprovedAt);

public enum DevicePollState
{
    NotFound,
    Pending,
    SlowDown,
    Approved,
    Denied,
    Expired,
    Consumed,
}

public sealed record DevicePollResult(DevicePollState State, DeviceCodeRecord? Record);
