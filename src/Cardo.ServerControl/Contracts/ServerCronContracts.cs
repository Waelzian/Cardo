namespace Cardo.ServerControl.Contracts;

/// <summary>托管 Cron 条目；仅对应 /etc/cron.d/cardo-*。</summary>
public sealed record ServerCronEntryResponse(
    string Id,
    string Name,
    string Schedule,
    string Command,
    string User,
    bool Enabled,
    string File);

public sealed record ServerCronListResponse(IReadOnlyList<ServerCronEntryResponse> Items);

public sealed record SaveServerCronRequest(
    string? Id,
    string Name,
    string Schedule,
    string Command,
    bool Enabled);
