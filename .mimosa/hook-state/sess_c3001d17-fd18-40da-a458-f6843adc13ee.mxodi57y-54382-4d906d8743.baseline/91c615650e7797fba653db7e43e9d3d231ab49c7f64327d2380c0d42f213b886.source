namespace Cardo.Data.Entities;

/// <summary>
/// 命令模板：只保存白名单动作与默认目标，不保存任何凭据；
/// 下发时仍走 <see cref="ServerCommand"/> 的审批、只读与在线校验。
/// </summary>
public sealed class ServerCommandTemplate
{
    public Guid Id { get; set; }

    public string Name { get; set; } = string.Empty;

    /// <summary>展示分类，如「服务」「容器」「主机」。</summary>
    public string Category { get; set; } = string.Empty;

    /// <summary>白名单动作，与 <see cref="ServerCommand.Action"/> 一致。</summary>
    public string Action { get; set; } = string.Empty;

    /// <summary>默认目标；为空表示下发时必须手工填写。</summary>
    public string? DefaultTarget { get; set; }

    public string? Description { get; set; }

    public Guid? CreatedByUserId { get; set; }

    public string? CreatedByName { get; set; }

    public DateTimeOffset CreatedAt { get; set; }

    public DateTimeOffset UpdatedAt { get; set; }
}
