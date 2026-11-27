namespace Cardo.Data.Entities;

public static class ReleaseStepPhases
{
    public const string Precheck = "precheck";
    public const string Apply = "apply";
    public const string Verify = "verify";
    public const string Compensate = "compensate";
    public const string Finalize = "finalize";
}

public static class ReleaseStepActions
{
    public const string Create = "create";
    public const string Update = "update";
    public const string Delete = "delete";
    public const string Verify = "verify";
}

public static class CompensationStatuses
{
    public const string NotNeeded = "not_needed";
    public const string Succeeded = "succeeded";
    public const string Failed = "failed";
}

/// <summary>步骤备注约定：部分“错误”只是提示，不代表 apply 失败。</summary>
public static class ReleaseStepNotes
{
    /// <summary>写结果未知但读回确认已生效；重试收尾时应视为成功。</summary>
    public const string ConfirmedAfterUnknown = "写入结果未知，读回确认已生效。";
}

/// <summary>发布步骤留痕：before/after 资源体、HTTP 状态、错误与补偿结果。</summary>
public sealed class ReleaseStep
{
    public Guid Id { get; set; }

    public Guid ReleaseId { get; set; }

    public int Sequence { get; set; }

    /// <summary>取值见 <see cref="ReleaseStepPhases"/>。</summary>
    public string Phase { get; set; } = ReleaseStepPhases.Apply;

    /// <summary>取值见 <see cref="ReleaseStepActions"/>。</summary>
    public string Action { get; set; } = string.Empty;

    /// <summary>upstream / route。</summary>
    public string? Kind { get; set; }

    public string? ResourceId { get; set; }

    public string? Before { get; set; }

    public string? After { get; set; }

    public string? BeforeHash { get; set; }

    public string? AfterHash { get; set; }

    /// <summary>before/after 密文字段（Data Protection 加密的 path→明文 JSON）；步骤本身只存脱敏体。</summary>
    public string? BeforeSecrets { get; set; }

    public string? AfterSecrets { get; set; }

    public int? HttpStatus { get; set; }

    /// <summary>不含密钥的错误摘要。</summary>
    public string? Error { get; set; }

    /// <summary>取值见 <see cref="CompensationStatuses"/>。</summary>
    public string? CompensationStatus { get; set; }

    public DateTimeOffset StartedAt { get; set; }

    public DateTimeOffset? CompletedAt { get; set; }

    public GatewayRelease? Release { get; set; }
}
