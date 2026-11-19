using Mc609.Data;
using Mc609.Gateway.Services;
using Mc609.Shared.Abstractions;
using Microsoft.EntityFrameworkCore;

namespace Mc609.Management.Services;

/// <summary>
/// 删除资源或 Scope 前的网关引用保护。Management 同时引用 IdP 与 Gateway，
/// 因此在这里编排，保持 IdP 不引用 Gateway。
/// </summary>
public sealed class GatewayResourceProtection(
    Mc609DbContext db,
    GatewayReferenceService references)
{
    public async Task EnsureResourceNotReferencedAsync(Guid resourceId, CancellationToken cancellationToken)
    {
        var identifier = await db.OidcResources
            .AsNoTracking()
            .Where(x => x.Id == resourceId)
            .Select(x => x.Identifier)
            .FirstOrDefaultAsync(cancellationToken);

        if (identifier is null)
        {
            return;
        }

        var refs = await references.ListByResourceAsync(identifier, cancellationToken);
        if (refs.Count == 0)
        {
            return;
        }

        var summary = string.Join("、", refs
            .Take(5)
            .Select(reference => $"{reference.ApplicationName}/{reference.RouteName}"));

        throw BusinessErrorException.Conflict(
            "resource_in_use",
            $"该资源仍被 {refs.Count} 条网关路由引用：{summary}。");
    }

    public async Task EnsureScopeNotReferencedAsync(Guid scopeId, CancellationToken cancellationToken)
    {
        var name = await db.OidcScopes
            .AsNoTracking()
            .Where(x => x.Id == scopeId)
            .Select(x => x.Name)
            .FirstOrDefaultAsync(cancellationToken);

        if (name is null)
        {
            return;
        }

        var refs = await references.ListByScopeAsync(name, cancellationToken);
        if (refs.Count == 0)
        {
            return;
        }

        var summary = string.Join("、", refs
            .Take(5)
            .Select(reference => $"{reference.ApplicationName}/{reference.RouteName}"));

        throw BusinessErrorException.Conflict(
            "scope_in_use",
            $"该 Scope 仍被 {refs.Count} 条网关路由引用：{summary}。");
    }
}
