# PowerShell 7, Windows. CliOnly stays offline; full validation uses an isolated loopback port.
param([switch]$CliOnly)
$ErrorActionPreference = 'Stop'
$tools = Split-Path $PSScriptRoot -Parent
$tool = Join-Path $tools 'Start-InsectSpaceServer.ps1'
& $tool Build
$batch = '发道具 月兰花瓣 8;/gg 月光蛊 2 @once;give gu 1001 2 @once;/gs 50;/b'
$rows = @(& $tool Offline -NoBuild -Json -Commands $batch | ConvertFrom-Json)
if ($LASTEXITCODE -ne 0 -or $rows.Count -ne 5 -or !$rows[2].replayed -or
    $rows[4].data.gu.Count -ne 2 -or $rows[4].data.items[0].count -ne 8 -or $rows[4].data.yuanShi -ne 150) {
    throw 'Unexpected GM batch state.'
}
$bad = @(& $tool Offline -NoBuild -Json -Commands 'give gu 1001 65;bag' | ConvertFrom-Json)
if ($LASTEXITCODE -ne 1 -or $bad.Count -ne 1 -or $bad[0].code -ne 'CapacityExceeded') {
    throw 'Failed command must stop the batch with a nonzero exit code.'
}
$rows = @('发元石 17','背包','退出' | & $tool Offline -NoBuild -Json -Commands 'give gu 1002' -StayOpen | ConvertFrom-Json)
if ($LASTEXITCODE -ne 0 -or $rows.Count -ne 4 -or $rows[2].data.yuanShi -ne 117 -or
    $rows[2].data.gu[0].definitionId -ne 1002) { throw 'PowerShell pipeline lost the GM state.' }

# Do not close stdin between requests: automation must receive a reply before sending the next command.
$terminal = [Diagnostics.ProcessStartInfo]::new('cmd.exe', '/d /c Start-InsectSpaceServer.cmd Offline -NoBuild -Json')
$terminal.WorkingDirectory = $tools
$terminal.UseShellExecute = $false
$terminal.CreateNoWindow = $true
$terminal.RedirectStandardInput = $true
$terminal.RedirectStandardOutput = $true
$terminal.StandardOutputEncoding = [Text.Encoding]::UTF8
$child = [Diagnostics.Process]::Start($terminal)
try {
    foreach ($command in '/gi 30002 4','give gu 1001','/B','/q') {
        $child.StandardInput.WriteLine($command)
        $read = $child.StandardOutput.ReadLineAsync()
        if (!$read.Wait(10000)) { throw "No reply to $command while stdin was open." }
        $row = $read.Result | ConvertFrom-Json
        if (!$row.ok -or $row.mode -ne 'local-offline') { throw "Unexpected response to $command" }
        if ($command -eq '/B' -and ($row.data.items[0].count -ne 4 -or $row.data.gu[0].name -ne '月光蛊')) {
            throw 'CMD session lost its inventory.'
        }
    }
    $child.StandardInput.Close()
    if (!$child.WaitForExit(5000) -or $child.ExitCode -ne 0) { throw 'CMD session did not exit cleanly.' }
} finally {
    if (!$child.HasExited) { $child.Kill($true); $child.WaitForExit() }
    $child.Dispose()
}
Write-Host 'LOCAL_GM_CLI_PASSED: CMD, PowerShell, JSONL, batch, stdin and exit codes.'

if ($CliOnly) { return }
$listener = [Net.Sockets.TcpListener]::new([Net.IPAddress]::Loopback, 0)
try {
    $listener.Start()
    $port = $listener.LocalEndpoint.Port
    $folder = Join-Path (Split-Path $tools -Parent) ".artifacts/mud-server/$port"
    $profileDir = Join-Path $env:LOCALAPPDATA "InsectSpace/LocalMud/$port"
    if ((Test-Path $folder) -or (Test-Path $profileDir)) { throw "Port $port has existing data. Retry the test." }
    & $tool BuildBackground -ServerPort $port
} finally { $listener.Stop() }
$exe = Join-Path $folder 'InsectSpace.Server.exe'
$log = Join-Path $folder 'validation.log'
# Check the executable itself, not just the test harness's CreateNoWindow setting.
$image = [System.Reflection.PortableExecutable.PEReader]::new([IO.File]::OpenRead($exe))
try {
    if ($image.PEHeaders.PEHeader.Subsystem -ne 'WindowsGui') { throw 'Double-click would open a console.' }
} finally { $image.Dispose() }

function Invoke-BackgroundValidation([int]$ExpectedExit) {
    $start = [Diagnostics.ProcessStartInfo]::new($exe, '--validate')
    $start.UseShellExecute = $false
    $start.CreateNoWindow = $true
    $child = [Diagnostics.Process]::Start($start)
    try {
        if (!$child.WaitForExit(10000) -or $child.ExitCode -ne $ExpectedExit) {
            throw "Unexpected windowless validation result. Check $log"
        }
        return $child.Id
    } finally {
        if (!$child.HasExited) { $child.Kill(); $child.WaitForExit() }
        $child.Dispose()
    }
}

$validationId = Invoke-BackgroundValidation 0
$report = Get-Content -Raw -LiteralPath $log
if ($report -notmatch "LOCAL BACKGROUND pid=$validationId\b" -or
    $report -notmatch 'SERVER_FOUNDATION_READY scenes=\d+ deterministicFrames=20' -or
    $report -match 'LOCAL_SERVER_READY|SERVER_FAILED') { throw 'Invalid offline windowless log.' }
$lock = [IO.File]::Open($log, 'Open', 'Write', 'Read')
try { $null = Invoke-BackgroundValidation 2 } finally { $lock.Dispose() }
if ((Get-Content -Raw -LiteralPath $log) -cne $report) { throw 'A duplicate launch overwrote the log.' }
Write-Host 'BACKGROUND_SERVER_PASSED: Windows GUI executable, offline startup, PID, log and duplicate protection.'

$cmd = Join-Path $tools 'Start-InsectSpaceServer.cmd'
$reply = & $cmd -NoBuild -ServerPort $port -Commands /s -Json | ConvertFrom-Json
if ($LASTEXITCODE -ne 1 -or $reply.code -ne 'ServerUnavailable' -or (Test-Path $profileDir)) {
    throw 'Scripted GM must not start a missing host.'
}
function Invoke-DefaultGM {
    $terminal.Arguments = "/d /c Start-InsectSpaceServer.cmd -NoBuild -ServerPort $port"
    $child = [Diagnostics.Process]::Start($terminal)
    try {
        $output = $child.StandardOutput.ReadToEndAsync()
        $child.StandardInput.WriteLine('/s')
        $child.StandardInput.WriteLine('/q')
        $child.StandardInput.Close()
        if (!$child.WaitForExit(20000) -or !$output.Wait(3000)) { throw 'GM or its output pipe stayed open after /q.' }
        if ($child.ExitCode -ne 0 -or $output.Result -notmatch '服务端持久存档') {
            throw "Default GM failed: $($output.Result)"
        }
        return $output.Result
    } finally {
        if (!$child.HasExited) { $child.Kill($true); $child.WaitForExit() }
        $child.Dispose()
    }
}

try {
    $null = Invoke-DefaultGM
    $server = Get-Process -Name InsectSpace.Server | Where-Object Path -eq $exe
    if (!$server) { throw 'Default CMD did not leave its background host running.' }
    $second = Invoke-DefaultGM
    if ($server.HasExited -or $second -match '正在启动') { throw "Default CMD failed to reuse the host: $second" }
    $reply = & $cmd GM -NoBuild -ServerPort $port -Commands /s -Json | ConvertFrom-Json
    if ($LASTEXITCODE -ne 0 -or !$reply.ok -or $reply.mode -ne 'local-server' -or $reply.data.playerId -ne 1) {
        throw 'GM did not stay connected to the persistent player service after terminal exit.'
    }
} finally {
    # Only this run's newly built executable and its previously absent test profile.
    Get-Process -Name InsectSpace.Server -ErrorAction SilentlyContinue | Where-Object Path -eq $exe | ForEach-Object {
        $_.Kill()
        $_.WaitForExit()
        $_.Dispose()
    }
    if (Test-Path -LiteralPath $profileDir) {
        [IO.File]::Delete((Join-Path $profileDir 'player-1.isp'))
        [IO.File]::Delete((Join-Path $profileDir 'player-1.isp.lock'))
        [IO.Directory]::Delete($profileDir)
    }
}
Write-Host "SERVER_LAUNCHER_PASSED: port $port, no batch autostart, cold start, reuse, GM exit and reconnect."
