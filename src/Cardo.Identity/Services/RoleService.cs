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

/// <summary>
/// 平台角色与分配。权限取直接角色和组继承角色的并集；
/// 最后一个平台管理员的保护同时覆盖直接分配与组继承。
/// </summary>
public sealed partial class RoleService
{
    public const int NameMaxLength = 64;
    public const int DescriptionMaxLength = 256;

    // “CARDOADM”的 ASCII 十六进制，用作最后管理员检查的事务级 advisory lock。
    private const long AdminMutationLockKey = 0x4D4336303941444D;

    private readonly IdpDbContext db;
    private readonly IdpAuditEventWriter audit;
    private readonly PermissionSnapshotCache permissionCache;
    private readonly IClock clock;

    public RoleService(
        IdpDbContext db,
        IdpAuditEventWriter audit,
        PermissionSnapshotCache permissionCache,
        IClock clock)
    {
        this.db = db;
        this.audit = audit;
        this.permissionCache = permissionCache;
        this.clock = clock;
    }

    /// <summary>
    /// 串行化所有可能移除最后一个平台管理员的操作。调用方必须已经在事务中。
    /// </summary>
    public Task AcquireAdminMutationLockAsync(CancellationToken cancellationToken)
        => db.Database.ExecuteSqlRawAsync(
            "SELECT pg_advisory_xact_lock({0})",
            new object[] { AdminMutationLockKey },
            cancellationToken);

    public static string Normalize(string name) => name.Trim().ToUpperInvariant();

    public static IReadOnlyList<PermissionInfo> Catalog { get; } =
    [
        new(CardoPermissions.PlatformAdmin, "平台", "平台超管", "拥有全部权限，仅内置平台管理员角色可用。"),
        new(CardoPermissions.PlatformRead, "平台", "查看平台概览", null),
        new(CardoPermissions.PlatformSettingsRead, "平台", "查看平台设置", null),
        new(CardoPermissions.PlatformSettingsWrite, "平台", "修改平台设置", null),
        new(CardoPermissions.UsersRead, "用户与组", "查看用户", null),
        new(CardoPermissions.UsersWrite, "用户与组", "管理用户", null),
        new(CardoPermissions.GroupsRead, "用户与组", "查看用户组", null),
        new(CardoPermissions.GroupsWrite, "用户与组", "管理用户组", null),
        new(CardoPermissions.SessionsRead, "用户与组", "查看会话", null),
        new(CardoPermissions.SessionsRevoke, "用户与组", "结束会话", null),
        new(CardoPermissions.ClientsRead, "应用与授权", "查看客户端", null),
        new(CardoPermissions.ClientsWrite, "应用与授权", "管理客户端", null),
        new(CardoPermissions.ResourcesRead, "应用与授权", "查看资源与 Scope", null),
        new(CardoPermissions.ResourcesWrite, "应用与授权", "管理资源与 Scope", null),
        new(CardoPermissions.RolesRead, "角色与密钥", "查看角色", null),
        new(CardoPermissions.RolesWrite, "角色与密钥", "管理角色", null),
        new(CardoPermissions.SigningKeysRead, "角色与密钥", "查看签名密钥", null),
        new(CardoPermissions.SigningKeysRotate, "角色与密钥", "轮换签名密钥", null),
        new(CardoPermissions.AuditRead, "角色与密钥", "查看审计", null),
        new(CardoPermissions.GatewayRead, "网关", "查看网关配置", "查看业务应用、路由、上游集群与目标实例。"),
        new(CardoPermissions.GatewayWrite, "网关", "管理网关配置", "新建、修改与删除业务应用、路由、上游集群与目标实例。"),
        new(CardoPermissions.GatewayPublish, "网关", "发布网关配置", "发布或回滚网关配置变更；仅编辑权限的角色无法发布。"),
        new(CardoPermissions.ServersRead, "服务器", "查看服务器", "查看服务器清单、指标、库存、文件与终端会话记录。"),
        new(CardoPermissions.ServersWrite, "服务器", "管理服务器", "注册、编辑、删除服务器，管理入网令牌与代理证书。"),
        new(CardoPermissions.ServersOperate, "服务器", "执行运维命令", "提交白名单内的服务与容器启停/重启命令。"),
        new(CardoPermissions.ServersTerminal, "服务器", "打开终端", "经 MFA 再认证后打开录制型 Web 终端。"),
        new(CardoPermissions.ServersFiles, "服务器", "传输文件", "在白名单根目录下浏览、上传、下载与管理文件。"),
        new(CardoPermissions.ServersApprove, "服务器", "审批运维命令", "批准或驳回其他管理员提交的高危运维命令。"),
    ];

    public async Task<IReadOnlyList<RoleInfo>> ListAsync(CancellationToken cancellationToken)
    {
        var roles = await db.Roles
            .AsNoTracking()
            .Include(x => x.Permissions)
            .OrderByDescending(x => x.IsBuiltin)
            .ThenBy(x => x.Name)
            .ToListAsync(cancellationToken);

        var counts = await GetAssignmentCountsAsync(cancellationToken);
        return roles.Select(x => ToInfo(x, counts)).ToList();
    }

    public async Task<RoleInfo> GetAsync(Guid id, CancellationToken cancellationToken)
    {
        var role = await db.Roles
                       .AsNoTracking()
                       .Include(x => x.Permissions)
                       .FirstOrDefaultAsync(x => x.Id == id, cancellationToken)
                   ?? throw BusinessErrorException.NotFound("角色");

        var counts = await GetAssignmentCountsAsync(cancellationToken);
        return ToInfo(role, counts);
    }

    public async Task<IReadOnlyList<RoleRef>> GetRolesForUserAsync(
        Guid userId,
        CancellationToken cancellationToken)
    {
        var rows = await db.RoleAssignments
            .AsNoTracking()
            .Where(x => x.UserId == userId)
            .Select(x => new RoleRef(x.Role!.Id, x.Role.Name, x.Role.IsBuiltin))
            .ToListAsync(cancellationToken);

        return rows.OrderBy(x => x.Name).ToList();
    }

    public async Task<IReadOnlyList<RoleRef>> GetRolesForGroupAsync(
        Guid groupId,
        CancellationToken cancellationToken)
    {
        var rows = await db.RoleAssignments
            .AsNoTracking()
            .Where(x => x.GroupId == groupId)
            .Select(x => new RoleRef(x.Role!.Id, x.Role.Name, x.Role.IsBuiltin))
            .ToListAsync(cancellationToken);

        return rows.OrderBy(x => x.Name).ToList();
    }

    public async Task<Dictionary<Guid, List<RoleRef>>> GetRolesForUsersAsync(
        IReadOnlyCollection<Guid> userIds,
        CancellationToken cancellationToken)
    {
        if (userIds.Count == 0)
        {
            return [];
        }

        var rows = await db.RoleAssignments
            .AsNoTracking()
            .Where(x => x.UserId != null && userIds.Contains(x.UserId.Value))
            .Select(x => new { UserId = x.UserId!.Value, Role = new RoleRef(x.Role!.Id, x.Role.Name, x.Role.IsBuiltin) })
            .ToListAsync(cancellationToken);

        return rows
            .GroupBy(x => x.UserId)
            .ToDictionary(g => g.Key, g => g.Select(x => x.Role).OrderBy(x => x.Name).ToList());
    }

    public async Task<Dictionary<Guid, List<RoleRef>>> GetRolesForGroupsAsync(
        IReadOnlyCollection<Guid> groupIds,
        CancellationToken cancellationToken)
    {
        if (groupIds.Count == 0)
        {
            return [];
        }

        var rows = await db.RoleAssignments
            .AsNoTracking()
            .Where(x => x.GroupId != null && groupIds.Contains(x.GroupId.Value))
            .Select(x => new { GroupId = x.GroupId!.Value, Role = new RoleRef(x.Role!.Id, x.Role.Name, x.Role.IsBuiltin) })
            .ToListAsync(cancellationToken);

        return rows
            .GroupBy(x => x.GroupId)
            .ToDictionary(g => g.Key, g => g.Select(x => x.Role).OrderBy(x => x.Name).ToList());
    }
}
