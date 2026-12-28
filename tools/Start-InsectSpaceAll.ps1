[CmdletBinding()]
param(
    [ValidateRange(1024,65535)][int]$ServerPort = 17779,
    [ValidateRange(1024,65535)][int]$Port = 18089,
    [string]$Commands
)
$ErrorActionPreference = 'Stop'
if ($ServerPort -eq $Port) { throw '角色服和客户端资源端口不能相同。' }
$server = Join-Path $PSScriptRoot 'Start-InsectSpaceServer.ps1'
$client = Join-Path $PSScriptRoot 'Start-InsectSpace.ps1'
Write-Host "InsectSpace / LOCAL  正在检查客户端与角色服 127.0.0.1:$ServerPort ..."
& $client Status 6>$null

# Check readiness through the GM pipe. A TCP probe would sign in as the player.
$status = & $server Ready -ServerPort $ServerPort | ConvertFrom-Json
if ($LASTEXITCODE -ne 0 -or !$status.ok -or $status.mode -ne 'local-server' -or
    $status.data.playerId -ne 1 -or $null -eq $status.data.clientConnected) {
    throw "无法确认本机角色服 127.0.0.1:$ServerPort 就绪，未启动客户端。$($status.message)"
}
if ($status.data.clientConnected) { throw '玩家 1 已在线，请切回已有客户端。' }
if ($PSBoundParameters.ContainsKey('Commands')) {
    & $client Run -ServerPort $ServerPort -Port $Port -Commands $Commands
    return
}

# Keep the original console for GM and give keyboard focus to the new game window.
[Console]::Title = "InsectSpace / LOCAL Server + GM :$ServerPort"
$window = Start-Process -FilePath $env:ComSpec -WorkingDirectory $PSScriptRoot -WindowStyle Normal -PassThru `
    -ArgumentList "/d /c Start-InsectSpace.cmd Run -ServerPort $ServerPort -Port $Port"
# Avoid printing an immediately stale "offline" banner during the native Player's cold boot.
Write-Host '角色服已就绪，等待客户端登录 ...'
try {
    foreach ($wait in 500,800,1200,1800,2500,3500) {
        if ($window.WaitForExit($wait)) { break }
        $status = & $server GM -NoBuild -ServerPort $ServerPort -Commands /s -Json | ConvertFrom-Json
        if (!$status.ok -or $status.data.clientConnected) { break }
    }
    if (!$status.data.clientConnected) { Write-Warning '尚未检测到客户端登录。请检查客户端窗口，输入 /s 刷新 GM 状态。' }
} finally { $window.Dispose() }
& $server GM -NoBuild -ServerPort $ServerPort
exit $LASTEXITCODE
