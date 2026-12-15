namespace Cardo.ServerControl.Contracts;

public sealed record ServerCommandTemplateResponse(
    Guid Id,
    string Name,
    string Category,
    string Action,
    string? DefaultTarget,
    string? Description,
    Guid? CreatedByUserId,
    string? CreatedByName,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt);

public sealed record SaveServerCommandTemplateRequest(
    string Name,
    string Category,
    string Action,
    string? DefaultTarget,
    string? Description);
