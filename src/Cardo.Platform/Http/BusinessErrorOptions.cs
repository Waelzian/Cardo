namespace Cardo.Platform.Http;

/// <summary>错误输出兼容开关；回退时打开 LegacyEnvelope，恢复旧模块的嵌套包络。</summary>
public sealed class BusinessErrorOptions
{
    public const string SectionName = "Errors";

    public bool LegacyEnvelope { get; set; }
}
