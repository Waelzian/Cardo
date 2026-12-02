$service = Get-Service -Name CardoAgent -ErrorAction SilentlyContinue
if (-not $service) {
    Write-Host 'CardoAgent 未安装。'
    exit 1
}

$service | Select-Object Name, Status, StartType, DisplayName | Format-List
Write-Host '最近事件：'
Get-WinEvent -FilterHashtable @{ LogName = 'Application'; ProviderName = 'CardoAgent' } -MaxEvents 10 -ErrorAction SilentlyContinue |
    Select-Object TimeCreated, LevelDisplayName, Message | Format-List
