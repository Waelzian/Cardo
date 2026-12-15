namespace Cardo.GatewayControl.Contracts;

public sealed record DeclarativeSecretInput(
    string Kind,
    string ResourceId,
    string FieldPath,
    string Value);

public sealed record DeclarativeImportRequest(
    string Document,
    bool DryRun,
    string Mode,
    IReadOnlyList<DeclarativeSecretInput>? Secrets,
    bool AllowUnconverged = false,
    bool OverwriteNative = false);

public sealed record DeclarativeItemResult(
    string Kind,
    string Id,
    string Action,
    string? Reason);

public sealed record DeclarativeImportCounts(
    int Total,
    int Unchanged,
    int Adopt,
    int Conflict,
    int Invalid);

public sealed record DeclarativeImportResponse(
    string Mode,
    bool DryRun,
    bool CanApply,
    DeclarativeImportCounts Counts,
    IReadOnlyList<DeclarativeItemResult> Items,
    IReadOnlyList<string> Warnings);
