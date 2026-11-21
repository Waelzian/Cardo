namespace Cardo.Shared;

/// <summary>
/// 平台输入与存储字段的统一长度上限。数据库列、API 校验与审计截断共用同一组口径，
/// 避免登录入口、管理入口和审计写入对同一字段使用不同上限。
/// </summary>
public static class CardoLimits
{
    public const int UserNameMaxLength = 64;
    public const int PasswordMaxLength = 128;
    public const int EmailMaxLength = 256;
    public const int DisplayNameMaxLength = 128;
    public const int GroupNameMaxLength = 64;
    public const int PlatformNameMaxLength = 64;

    public const int AuditActionMaxLength = 64;
    public const int AuditActorNameMaxLength = 128;
    public const int AuditTargetTypeMaxLength = 64;
    public const int AuditTargetIdMaxLength = 128;
    public const int AuditIpMaxLength = 64;
}