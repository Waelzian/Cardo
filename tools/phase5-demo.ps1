<#
.SYNOPSIS
  阶段 5 本机演示环境：与阶段 4 同一套环境（PostgreSQL、Mailpit、平台 Host、受保护 API、上游 echo）。

.DESCRIPTION
  直接复用 tools/phase4-demo.ps1 起环境与停止，本脚本只负责阶段 5 的演示指引。
  日志与 PID 状态文件沿用 %TEMP%\mc609-phase4-demo*。

.EXAMPLE
  powershell -ExecutionPolicy Bypass -File tools/phase5-demo.ps1
  powershell -ExecutionPolicy Bypass -File tools/phase5-demo.ps1 -Stop
#>
param(
    [switch]$Stop,
    [switch]$NoBuild
)

$ErrorActionPreference = 'Stop'

if ($Stop) {
    & (Join-Path $PSScriptRoot 'phase4-demo.ps1') -Stop
    Write-Host '阶段 5 演示进程已停止。'
    return
}

& (Join-Path $PSScriptRoot 'phase4-demo.ps1') @PSBoundParameters

Write-Host ''
Write-Host '阶段 5 演示步骤（配置草稿、变更集与发布）：' -ForegroundColor Green
Write-Host '  1. 控制台 → 网关 → 业务应用：修改任意路由的路径前缀并保存，'
Write-Host '     提示「已保存为草稿」；此时旧路径仍正常转发。'
Write-Host '  2. 状态栏显示「未发布变更 K 项」；点「配置发布」查看差异、影响清单与校验结果。'
Write-Host '  3. 输入发布说明并发布：提示「已发布并生效（版本 N）」，下一次请求按新前缀转发。'
Write-Host '  4. 依赖阻断演示：在 IdP 停用路由引用的资源 → 变更集页出现阻断项，发布返回 400，'
Write-Host '     旧配置继续服务；恢复资源或停用该路由后可发布。'
Write-Host '  5. 回滚演示：发布记录页对历史版本点「回滚到此版本」→ 运行中配置回到该版本，'
Write-Host '     待发布变更列表出现被回滚的草稿修改（带警示横幅）。'
Write-Host '  6. 权限演示：仅授予 gateway.write 的账号可编辑草稿但看不到发布按钮。'
