using Mc609.Data;
using Mc609.Data.Entities;
using Mc609.Shared.Abstractions;
using Microsoft.EntityFrameworkCore;

namespace Mc609.IdP.Models;

public sealed record GroupInfo(
    Guid Id,
    string Name,
    string? Description,
    int MemberCount,
    DateTimeOffset CreatedAt);
