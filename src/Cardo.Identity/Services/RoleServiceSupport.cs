using Cardo.Data;
using Cardo.Identity.Settings;
using Cardo.Data.Entities;
using Cardo.Identity.Models;
using Cardo.Platform;
using Cardo.Shared;
using Cardo.Shared.Abstractions;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;

namespace Cardo.Identity.Services;

public sealed partial class RoleService
{
    private static RoleInfo ToInfo(Role role, Dictionary<Guid, (int Users, int Groups)> counts)
        => new(
            role.Id,
            role.Name,
            role.Description,
            role.IsBuiltin,
            role.Permissions.Select(x => x.Permission).OrderBy(x => x).ToList(),
            counts.TryGetValue(role.Id, out var count) ? count.Users : 0,
            counts.TryGetValue(role.Id, out var count2) ? count2.Groups : 0,
            role.CreatedAt);

    private static void ValidateName(string name)
    {
        var trimmed = name.Trim();
        if (trimmed.Length is < 2 or > NameMaxLength)
        {
            throw BusinessErrorException.Invalid("invalid_role_name", $"角色名长度需在 2 到 {NameMaxLength} 个字符之间。");
        }

        foreach (var ch in trimmed)
        {
            if (!char.IsLetterOrDigit(ch) && ch is not ('.' or '_' or '-'))
            {
                throw BusinessErrorException.Invalid("invalid_role_name", "角色名只能包含字母、数字、点、下划线和连字符。");
            }
        }
    }

    private static IReadOnlyList<string> ValidatePermissions(
        IReadOnlyCollection<string> permissions,
        bool allowAdmin)
    {
        var cleaned = permissions.Distinct(StringComparer.Ordinal).ToList();

        foreach (var permission in cleaned)
        {
            if (!CardoPermissions.IsKnown(permission))
            {
                throw BusinessErrorException.Invalid("unknown_permission", $"未知权限：{permission}。");
            }

            if (!allowAdmin && permission == CardoPermissions.PlatformAdmin)
            {
                throw BusinessErrorException.Invalid("invalid_permission", "自定义角色不能包含平台超管权限。");
            }
        }

        return cleaned;
    }

    private static string? CleanDescription(string? description)
        => string.IsNullOrWhiteSpace(description) ? null : description.Trim();

    private Task WriteAuditAsync(
        string action,
        Guid actorId,
        string? actorName,
        Guid targetId,
        string? detail,
        CancellationToken cancellationToken)
        => audit.WriteAsync(
            action,
            actorId,
            actorName,
            "role",
            targetId.ToString(),
            detail,
            null,
            cancellationToken);
}
