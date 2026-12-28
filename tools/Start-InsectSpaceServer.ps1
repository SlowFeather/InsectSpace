[CmdletBinding()]
param(
    [Parameter(Position=0)]
    [ValidateSet('Run','Ready','GM','Serve','Offline','Workshop','Background','Status','Build','BuildBackground','Validate','Help',
                 '运行','联调','后台','状态','构建','构建后台','验证','帮助')]
    [string]$Action = 'Run',
    [string]$Commands,
    [switch]$Json,
    [switch]$StayOpen,
    [switch]$NoBuild,
    [ValidateRange(1024,65535)][int]$TcpPort = 7777,
    [ValidateRange(1024,65535)][int]$KcpPort = 7778,
    [Alias('ServerPort')][ValidateRange(1024,65535)][int]$EconomyPort = 17779,
    [ValidateRange(1024,65535)][int]$EconomyBattlePort = 7780,
    [ValidateRange(1024,65535)][int]$MoonlightBattlePort = 7781,
    [Parameter(ValueFromPipeline)][AllowEmptyString()][string]$InputCommand
)

begin {
    $ErrorActionPreference = 'Stop'
    $aliases = @{ '运行'='Run'; '联调'='Serve'; '后台'='Background'; '状态'='Status'
                  '构建'='Build'; '构建后台'='BuildBackground'; '验证'='Validate'; '帮助'='Help' }
    if ($aliases.ContainsKey($Action)) { $Action = $aliases[$Action] }
    if ($Action -eq 'Workshop' -and !$PSBoundParameters.ContainsKey('EconomyPort')) { $EconomyPort = 7779 }
    if ($Action -eq 'Help') {
        Write-Output @'
InsectSpace Server  /  LOCAL GM
  Start-InsectSpaceServer.cmd             启动或复用本机角色服并进入 GM，默认 -ServerPort 17779
  Start-InsectSpaceAll.cmd                启动或复用角色服，同时打开 GM 和客户端
  Start-InsectSpaceServer.cmd Ready       启动或复用角色服，输出 GM 状态 JSON
  Start-InsectSpaceServer.cmd GM          只连接已有角色服；-Commands 和 -Json 也不自动开服
  Start-InsectSpaceServer.cmd Serve       前台角色服及 GM
  Start-InsectSpaceServer.cmd Background  持久化角色服，无控制台
  Start-InsectSpaceServer.cmd Offline     隔离的内存 GM，退出清空
  Start-InsectSpaceServer.cmd Workshop    旧版 TCP/KCP 工作坊联调，退出清空
  Start-InsectSpaceServer.cmd Status      查看本仓库后台进程和日志位置
  Start-InsectSpaceServer.cmd BuildBackground  只生成可双击的无窗口版
  Start-InsectSpaceServer.cmd Build       编译服务端
  Start-InsectSpaceServer.cmd Validate    读表和模拟验证，不监听网络
  Start-InsectSpaceServer.cmd -Commands "give gu 1001 2;bag" -Json
  -StayOpen  执行后继续读取标准输入    -NoBuild  使用已有构建
'@
        exit 0
    }
    $batch = $PSBoundParameters.ContainsKey('Commands')
    if ($batch -and ([string]::IsNullOrWhiteSpace($Commands) -or $Commands -match "[`r`n]")) {
        throw 'Commands must be a nonempty line of semicolon-separated GM commands.'
    }
    if ($Action -notin 'Run','GM','Serve','Offline','Workshop' -and ($batch -or $Json -or $StayOpen)) { throw 'GM options require a GM terminal.' }
    if ($StayOpen -and !$batch) { throw 'StayOpen requires Commands.' }
    if ($Action -in 'Build','BuildBackground' -and $NoBuild) { throw 'Build cannot be used with NoBuild.' }
    $root = Split-Path $PSScriptRoot -Parent
    $project = Join-Path $root 'server/InsectSpace.Server/InsectSpace.Server.csproj'
    $dll = Join-Path $root '.artifacts/dotnet/bin/InsectSpace.Server/Debug/net10.0/InsectSpace.Server.dll'
    $buildArgs = @()
    if ($Action -in 'Background','BuildBackground','Status') {
        if ($env:OS -ne 'Windows_NT') { throw 'The windowless server requires Windows.' }
        $folder = Join-Path $root ".artifacts\mud-server\$EconomyPort"
        $exe = Join-Path $folder 'InsectSpace.Server.exe'
        $log = Join-Path $folder 'server.log'
        $running = Get-Process -Name InsectSpace.Server -ErrorAction SilentlyContinue |
            Where-Object { $_.Path -eq $exe } | Select-Object -First 1
        if ($running) {
            if ($Action -eq 'BuildBackground') { throw "Stop InsectSpace.Server.exe (PID $($running.Id)) before rebuilding." }
            Write-Output "LOCAL · 后台角色服 127.0.0.1:$EconomyPort  PID $($running.Id)  日志 $log"
            exit 0
        }
        if ($Action -eq 'Status') { Write-Output "LOCAL · 后台未运行  日志 $log"; exit 0 }
        $buildArgs = @('--configuration','Background','--output',$folder)
    }
    if (!$NoBuild) {
        # Keep stdout exclusively for protocol responses in JSON mode.
        $build = & dotnet build $project --nologo --verbosity quiet @buildArgs
        if ($LASTEXITCODE -ne 0) { throw ($build -join [Environment]::NewLine) }
        if ($Action -eq 'Build') { Write-Output "InsectSpace Server · $dll"; exit 0 }
    }
    $options = @('--gm-connect','--mud-port',"$EconomyPort")
    if ($Action -eq 'Offline') { $options = @('--gm') }
    elseif ($Action -eq 'Workshop') {
        $options = @('--gm-serve','--tcp-port',"$TcpPort",'--kcp-port',"$KcpPort",
            '--economy-port',"$EconomyPort",'--economy-battle-port',"$EconomyBattlePort",
            '--moonlight-battle-port',"$MoonlightBattlePort")
    } elseif ($Action -in 'Serve','Background') {
        $chapter = Join-Path $root 'client/unity/InsectSpaceClient/Assets/InsectSpace/Content/Data/mud_chapter_01.json'
        $options = @('--mud-port',"$EconomyPort",'--mud-chapter',$chapter)
        if ($Action -eq 'Serve') { $options = @('--gm-mud') + $options }
    } elseif ($Action -eq 'Validate') { $options = @('--validate') }
    if ($Action -in 'Background','BuildBackground') {
        if (!(Test-Path -LiteralPath $exe -PathType Leaf)) { throw 'Run Start-InsectSpaceServer.cmd BuildBackground first.' }
        if ($Action -eq 'BuildBackground') { Write-Output "LOCAL · 后台版 $exe"; exit 0 }
        $start = [Diagnostics.ProcessStartInfo]::new($exe, "--mud-port $EconomyPort --mud-chapter `"$chapter`"")
        $start.WorkingDirectory = $folder
        # The windowless host must not inherit the terminal's redirected handles.
        $start.UseShellExecute = $true
        $start.WindowStyle = [Diagnostics.ProcessWindowStyle]::Hidden
        $server = [Diagnostics.Process]::Start($start)
        try {
            # Wait for all loopback listeners, not just the initial table load.
            $ready = "^LOCAL_SERVER_READY pid=$($server.Id)$"
            for ($attempt = 0; $attempt -lt 100; $attempt++) {
                if ($server.WaitForExit(100)) {
                    $detail = if ($server.ExitCode -eq 1 -and (Test-Path -LiteralPath $log)) {
                        Get-Content -LiteralPath $log -Encoding UTF8 -Tail 1
                    }
                    throw "角色服启动失败 (exit $($server.ExitCode))。$detail 日志：$log"
                }
                if ((Test-Path -LiteralPath $log) -and (Select-String -LiteralPath $log -Pattern $ready -Quiet)) {
                    Write-Output "LOCAL · 后台联调已就绪  127.0.0.1:$EconomyPort  InsectSpace.Server.exe  PID $($server.Id)  日志 $log"
                    exit 0
                }
            }
            throw "Server startup not confirmed (PID $($server.Id)). Check Status and $log"
        } finally { $server.Dispose() }
    }
    if (!(Test-Path -LiteralPath $dll -PathType Leaf)) { throw 'Run Start-InsectSpaceServer.cmd Build first.' }
    if ($Action -in 'Run','Ready' -and !$batch -and !$Json -and !$MyInvocation.ExpectingInput -and $env:OS -eq 'Windows_NT') {
        # A foreground Serve or a host from another checkout also owns this port.
        # Never open a gameplay TCP connection as a probe or retry a GM command.
        $listeners = [Net.NetworkInformation.IPGlobalProperties]::GetIPGlobalProperties().GetActiveTcpListeners()
        $listening = $listeners | Where-Object {
            $_.Port -eq $EconomyPort -and $_.Address -in [Net.IPAddress]::Loopback, [Net.IPAddress]::Any, [Net.IPAddress]::IPv6Any
        }
        if (!$listening) {
            if ($Action -eq 'Run') { Write-Host "LOCAL · 正在启动后台角色服 127.0.0.1:$EconomyPort ..." }
            $started = & $PSCommandPath Background -ServerPort $EconomyPort -NoBuild:$NoBuild
            if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }
            if ($Action -eq 'Run') { Write-Output $started }
        }
    }
    if ($Action -eq 'Ready') {
        $Json = $batch = $true
        $Commands = '/s'
    }
    if ($Json) { $options += '--gm-json' }
    if ($batch) { $options += "--gm-commands=$Commands" }
    if ($StayOpen) { $options += '--gm-stay' }
    if (!$MyInvocation.ExpectingInput -or $Action -eq 'Validate' -or ($batch -and !$StayOpen)) {
        & dotnet $dll @options
        exit $LASTEXITCODE
    }
    # Forward records as they arrive; waiting for $input would deadlock a request/reply driver.
    $OutputEncoding = [Text.UTF8Encoding]::new($false)
    $pipe = { & dotnet $dll @options }.GetSteppablePipeline($MyInvocation.CommandOrigin)
    $pipe.Begin($PSCmdlet)
}
process { $pipe.Process($InputCommand) }
end {
    $pipe.End()
    exit $LASTEXITCODE
}
