namespace Mc609.Management.Contracts;

/// <summary>统一的错误响应体。前端按 code 做分支，message 直接展示。</summary>
public sealed record ApiError(string Code, string Message);
