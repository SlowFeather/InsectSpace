[CmdletBinding()]
param(
    [Parameter(Position=0)]
    [ValidateSet('Run','Build','Patch','Package','Apply','Status','运行','构建','热更','打包','安装','状态')]
    [string]$Action = 'Run',
    [Parameter(Position=1)][string]$PatchZip,
    [string]$PackagePath,
    [string]$Commands,
    [Alias('ServerPort')][ValidateRange(1024,65535)][int]$CultivationPort,
    [switch]$Offline,
    [ValidateRange(1024,65535)][int]$Port = 18089,
    [ValidateRange(60,7200)][int]$TimeoutSeconds = 2400,
    [string]$Editor
)
$ErrorActionPreference = 'Stop'
$actions = @{ '运行'='Run'; '构建'='Build'; '热更'='Patch'; '打包'='Package'; '安装'='Apply'; '状态'='Status' }
if ($actions.ContainsKey($Action)) { $Action = $actions[$Action] }
if ($CultivationPort -and $Action -ne 'Run') { throw 'CultivationPort is only used by Run.' }
if ($Offline -and ($CultivationPort -or $Action -ne 'Run')) { throw 'Offline is only for Run without a server port.' }
if ($Action -eq 'Run' -and !$Offline -and !$CultivationPort) { $CultivationPort = 17779 }
Add-Type -AssemblyName System.IO.Compression.FileSystem
$repository = Split-Path $PSScriptRoot -Parent
$artifacts = Join-Path $repository '.artifacts/client-test'
$bundled = Test-Path -LiteralPath "$PSScriptRoot/local-test-package.json" -PathType Leaf
$versionPattern = '\Anative-patch-[a-f0-9]{32}\z'
$utf8 = [Text.UTF8Encoding]::new($false)

function Set-Pointer([string]$Path, [string]$Version) {
    if ($Version -cnotmatch $versionPattern) { throw 'Invalid local version.' }
    $temp = "$Path.$([Guid]::NewGuid().ToString('N')).tmp"
    [IO.File]::WriteAllText($temp, $Version, $utf8)
    if ([IO.File]::Exists($Path)) {
        [IO.File]::Replace($temp, $Path, "$temp.bak")
        [IO.File]::Delete("$temp.bak")
    }
    else { [IO.File]::Move($temp, $Path) }
}

function Get-Pointer([string]$Path) {
    if (![IO.File]::Exists($Path)) { throw "Missing $Path. Run tools\Start-InsectSpace.cmd Build first." }
    $version = [IO.File]::ReadAllText($Path).Trim()
    if ($version -cnotmatch $versionPattern) { throw "Invalid local version in $Path." }
    return $version
}

function Get-ClientRoot {
    if ($PackagePath) { return (Resolve-Path -LiteralPath $PackagePath).ProviderPath }
    if ($bundled) { return $PSScriptRoot }
    return Join-Path $artifacts (Get-Pointer "$artifacts/latest")
}

function Read-ZipText($Entry) {
    $reader = [IO.StreamReader]::new($Entry.Open(), $utf8)
    try { return $reader.ReadToEnd() } finally { $reader.Dispose() }
}

function Open-MudPatch([string]$Player, [string]$Path, [string]$Expected) {
    $zip = [IO.Compression.ZipFile]::OpenRead($Path)
    try {
        $info = Read-ZipText $zip.GetEntry('patch.json') | ConvertFrom-Json
        $v = $info.version
        if ($info.kind -cne 'LOCAL MUD WindowsPlayer/1' -or $v -cnotmatch $versionPattern -or
            ($Expected -and $Expected -cne $v) -or $v -cne (Read-ZipText $zip.GetEntry('Core.version')).Trim() -or
            !$zip.GetEntry("Core_$v.bytes") -or !$zip.GetEntry("Core_$v.hash") -or
            $info.gameplaySha256 -notmatch '\A[0-9a-f]{64}\z') {
            throw 'Invalid LOCAL MUD patch version or manifest.'
        }
        if ($info.nativeLibrarySha256 -ne (Get-FileHash -LiteralPath "$Player/GameAssembly.dll").Hash) {
            throw 'Patch and native Player do not match. Use the corresponding full client package.'
        }
        # Check every file even on a warm YooAsset cache. Never extract archive paths.
        $entries = @($info.files.PSObject.Properties)
        if ($entries.Count -lt 4 -or $entries.Count + 1 -ne $zip.Entries.Count -or
            $info.gameplaySha256 -notin $entries.Value) { throw 'Incomplete patch.' }
        foreach ($file in $entries) {
            $entry = $zip.GetEntry($file.Name)
            if (!$entry -or $file.Name -cnotmatch '\A(Core\.version|Core_native-patch-[0-9a-f]{32}\.(bytes|hash)|[0-9a-f]{32}\.rawfile)\z') {
                throw "Unexpected patch entry: $($file.Name)"
            }
            $stream = $entry.Open()
            try { $actual = (Get-FileHash -InputStream $stream -Algorithm SHA256).Hash }
            finally { $stream.Dispose() }
            if ($actual -ne $file.Value) { throw "Damaged patch file: $($file.Name)" }
        }
        return [pscustomobject]@{ Zip = $zip; Info = $info }
    } catch { $zip.Dispose(); throw }
}

function Get-ActivePatch([string]$Folder) {
    $meta = Get-Content -Raw -LiteralPath "$Folder/local-test-package.json" | ConvertFrom-Json
    if ($meta.kind -cne 'LOCAL MUD WindowsPlayer/1') { throw 'Not a LOCAL MUD test package.' }
    $v = Get-Pointer "$Folder/current"
    return Open-MudPatch "$Folder/Player" "$Folder/Patches/$v.zip" $v
}

function Install-MudPatch([string]$Folder, [string]$Source) {
    if (!(Test-Path -LiteralPath "$Folder/local-test-package.json" -PathType Leaf)) {
        throw "Not a LOCAL MUD client: $Folder"
    }
    $patch = Open-MudPatch "$Folder/Player" $Source
    try {
        $version = $patch.Info.version
        $dest = "$Folder/Patches/$version.zip"
        if ([IO.File]::Exists($dest)) {
            if ((Get-FileHash -LiteralPath $dest).Hash -ne (Get-FileHash -LiteralPath $Source).Hash) {
                throw 'Refusing to overwrite a different patch with the same version.'
            }
        } else {
            $temp = "$dest.$([Guid]::NewGuid().ToString('N')).tmp"
            [IO.File]::Copy($Source, $temp)
            [IO.File]::Move($temp, $dest)
        }
        Set-Pointer "$Folder/current" $version
        if (!$bundled -and $Folder -ne $PSScriptRoot) {
            # The launcher is trusted repository code, never executable content from a patch ZIP.
            Copy-Item -LiteralPath "$PSScriptRoot/Start-InsectSpace.cmd","$PSScriptRoot/Start-InsectSpace.ps1" -Destination $Folder -Force
        }
        Write-Host "InsectSpace · LOCAL  补丁已就绪  $version  |  :重载 / :reload"
    } finally { $patch.Zip.Dispose() }
}

function Send-MudResource($Context, $Patch, [string]$Player) {
    $response = $Context.Response
    $stream = $null
    try {
        $path = $Context.Request.Url.AbsolutePath
        if ($Context.Request.HttpMethod -in 'GET','HEAD') {
            if ($path -cmatch '^/Core/([a-zA-Z0-9_.-]+)$' -and $Matches[1] -ne 'patch.json') {
                $entry = $Patch.Zip.GetEntry($Matches[1])
                if ($entry) { $stream = $entry.Open(); $response.ContentLength64 = $entry.Length }
            } elseif ($path -cmatch '^/WorldCommon/([a-zA-Z0-9_-]+\.(?:version|bytes|hash|bundle))$') {
                $file = "$Player/InsectSpace.Validation_Data/StreamingAssets/yoo/WorldCommon/$($Matches[1])"
                if ([IO.File]::Exists($file)) {
                    $stream = [IO.File]::OpenRead($file)
                    $response.ContentLength64 = $stream.Length
                }
            }
        }
        if (!$stream) { $response.StatusCode = 404; return }
        $response.ContentType = 'application/octet-stream'
        if ($Context.Request.HttpMethod -eq 'GET') { $stream.CopyTo($response.OutputStream) }
        if ($path -ceq '/Core/Core.version') { return $true }
    } finally {
        if ($stream) { $stream.Dispose() }
        $response.Close()
    }
}

function Write-InsectText([string]$Text, [bool]$Color) {
    # Dialogue may include echoed free text. Keep line breaks but never replay terminal controls.
    $plain = $Text -replace '\r\n?', "`n" -replace '[\x00-\x09\x0b-\x1f\x7f-\x9f]', ''
    if (!$Color) { Write-Host $plain; return }
    foreach ($row in $plain.Split("`n")) {
        if ($row -match '^(InsectSpace|〔)') { Write-Host $row -ForegroundColor Yellow }
        elseif ($row -match '^\[\d+\]') { Write-Host $row -ForegroundColor Green }
        elseif ($row -match '^(林砚 ·|元石  |蛊虫  |背包  |生命 |预览  |状态  )') { Write-Host $row -ForegroundColor Cyan }
        elseif ($row -match '^(─|帮助 (help|/h)|我：|新旅程 ·|已载入本机进度)') { Write-Host $row -ForegroundColor DarkGray }
        else { Write-Host $row }
    }
}

# MUD/1 patches predating slash commands treat unknown input as dialogue.
function Convert-LegacyMudShortcut([string]$Command) {
    $inputLine = $Command.Trim() -replace '^／', '/'
    if (!$inputLine.StartsWith('/')) { return $Command }
    $shortcuts = @{
        '/b'='bag'; '/s'='stats'; '/g'='gu'; '/w'='stones'; '/h'='help'; '/?'='help'; '/q'='quit'
        '/r'='relations'; '/v'='save'; '/l'='look'; '/k'='skip'; '/n'='next'; '/p'='progress'; '/x'='cancel'
        '/t'='train'; '/a'='attack'; '/m'='blade'; '/d'='rest'; '/f'='retreat'
    }
    if ($Command.Length -le 64) {
        if ($shortcuts.ContainsKey($inputLine)) { return $shortcuts[$inputLine] }
        if ($inputLine -match '^/j(?: +(.+))?$') { return "跳转 $($Matches[1])" }
    }
    Write-Host '未识别这条快捷指令。输入 /h 查看指令。'
    return 'help'
}

function Wait-MudBeat([int]$Milliseconds) {
    if ([Console]::IsInputRedirected) {
        Start-Sleep -Milliseconds $Milliseconds
        return 'continue'
    }
    $timer = [Diagnostics.Stopwatch]::StartNew()
    while ($timer.ElapsedMilliseconds -lt $Milliseconds) {
        if ([Console]::KeyAvailable) {
            $key = [Console]::ReadKey($true).Key
            if ($key -eq 'Spacebar') { return 'skip' }
            if ($key -eq 'Enter') { return 'continue' }
        }
        Start-Sleep -Milliseconds 40
    }
    return 'continue'
}

function Start-MudSession([string]$Player, $Patch, [string]$Logs, $Queue, [string]$SavePath) {
    $v = $Patch.Info.version
    New-Item -ItemType Directory -Force -Path $Logs | Out-Null
    $log = Join-Path $Logs ("mud-{0}.log" -f [Guid]::NewGuid().ToString('N'))
    $endpoint = "http://127.0.0.1:$Port/"
    $http = [Net.HttpListener]::new()
    $http.Prefixes.Add($endpoint)
    $terminal = [Net.Sockets.TcpListener]::new([Net.IPAddress]::Loopback, 0)
    $run = $peer = $null
    $reload = $false
    try {
        $http.Start()
        $terminal.Start(1)
        $argsList = @('-batchmode','-nographics','-silent-crashes','-insectspace-mud-beats',
            '-insectspace-mud-capabilities','-insectspace-local-test',
            $terminal.LocalEndpoint.Port,'-insectspace-remote',$endpoint,'-logFile',"`"$log`"")
        if ($CultivationPort) {
            $argsList += @('-insectspace-mud-cultivation', $CultivationPort)
            $SavePath = $null
        } else {
            $argsList += '-insectspace-mud-offline'
            [void][IO.Directory]::CreateDirectory([IO.Path]::GetDirectoryName($SavePath))
        }
        $saveVariable = 'INSECTSPACE_MUD_SAVE_PATH'
        $previousSavePath = [Environment]::GetEnvironmentVariable($saveVariable, 'Process')
        try {
            [Environment]::SetEnvironmentVariable($saveVariable, $SavePath, 'Process')
            $run = Start-Process -FilePath "$Player/InsectSpace.Validation.exe" -WorkingDirectory $Player `
                -ArgumentList $argsList -PassThru -WindowStyle Hidden
        } finally {
            [Environment]::SetEnvironmentVariable($saveVariable, $previousSavePath, 'Process')
        }
        $run.PriorityClass = 'BelowNormal'
        $deadline = [DateTime]::UtcNow.AddSeconds(120)
        $pending = $http.GetContextAsync()
        $discovered = $false
        while (!$terminal.Pending()) {
            if ($run.HasExited -or [DateTime]::UtcNow -gt $deadline -or
                ((Test-Path -LiteralPath $log) -and (Select-String -LiteralPath $log -Pattern 'BOOT_FAILED' -Quiet))) {
                if ($CultivationPort) { throw "联调启动失败，请检查本机测试服端口 $CultivationPort 和补丁版本。未切换到离线剧情。" }
                throw 'Native Player did not start the MUD terminal.'
            }
            if (!$pending.Wait(50)) { continue }
            $request = $pending.GetAwaiter().GetResult()
            $pending = $http.GetContextAsync()
            if (Send-MudResource $request $Patch $Player) { $discovered = $true }
        }
        $peer = $terminal.AcceptTcpClient()
        $terminal.Stop()
        # All MUD resources are pinned during cold boot. No HTTP server while waiting for input.
        $http.Stop()
        $peer.ReceiveTimeout = 15000
        $peer.SendTimeout = 5000
        $reader = [IO.StreamReader]::new($peer.GetStream(), $utf8)
        $writer = [IO.StreamWriter]::new($peer.GetStream(), $utf8)
        $writer.AutoFlush = $true
        $hello = $reader.ReadLine()
        $legacyShortcuts = $hello -ceq "MUD/1 $v"
        if ($CultivationPort) {
            if (!$discovered -or $hello -cne "MUD/1 $v shortcuts authority") {
                throw "未连接本机角色服 127.0.0.1:$CultivationPort。请先运行 tools\Start-InsectSpaceServer.cmd Background 并检查补丁。未切换离线。"
            }
            Write-Host "LOCAL 联机 · 玩家 1 · 服务端存档 127.0.0.1:$CultivationPort"
        } elseif (!$discovered -or (!$legacyShortcuts -and $hello -cne "MUD/1 $v shortcuts")) {
            throw 'Player did not load the requested Core.'
        } else { Write-Host 'LOCAL 离线预览 · 独立本机存档' }
        $text = Get-Content -LiteralPath $log -Raw
        if ($text -notmatch 'FOUNDATION_READY modules=8 tables=4' -or
            $text -notmatch "NATIVE_CODE_LOADED .*sha256=$($Patch.Info.gameplaySha256)" -or
            $text -notmatch 'GAMEPLAY_REVISION native-patch-002') { throw 'Native gameplay verification failed.' }
        $color = $null -eq $Queue -and ![Console]::IsOutputRedirected -and ![Console]::IsInputRedirected -and !$env:NO_COLOR
        if ($null -eq $Queue) {
            $short = $v.Substring('native-patch-'.Length, 8)
            Write-InsectText "`nInsectSpace  /  LOCAL    第一章 · 山雨初晴    #$short`n$('─' * 52)" $color
        } else { Write-Host "LOCAL MUD | $v" }
        $oldHint = '帮助 help    环顾 look    属性 stats    行囊 bag    退出 quit'
        while ($true) {
            $line = $reader.ReadLine()
            if ($line -ceq 'BYE') { break }
            if (!$line) { throw '连接已断开。请检查服务端和客户端后重新登录，未切换存档。' }
            # MORE is a narration beat, not a prompt. Scripted runs never consume a choice here.
            $more = $line -cmatch '^MORE ([0-9]{1,4}) (.+)$'
            if ($more) {
                $delay = [int]$Matches[1]
                $line = $Matches[2]
            }
            $message = $utf8.GetString([Convert]::FromBase64String($line))
            if ($legacyShortcuts -and $message.EndsWith($oldHint, [StringComparison]::Ordinal)) {
                $message = $message.Replace($oldHint, '帮助 /h    背包 /b    属性 /s    蛊虫 /g    元石 /w    环顾 /l    退出 /q')
            }
            if ($legacyShortcuts -and $message.StartsWith('〔指令一览〕')) {
                $message = @"
〔快捷指令〕
  /b 背包    /s 属性    /g 蛊虫    /w 元石    /r 关系    /v 存档
  /l 环顾    /k 跳过    /n 继续或下一页       /h 帮助    /q 退出
  /t 试招    /a 普攻    /m 月刃    /d 调息    /f 撤退
  /p 进度    /x 取消    /j 7 跳转（替换本机进度）

$message
"@
            }
            if ($message.StartsWith('〔')) { $message = "`n$message" }
            Write-InsectText $message $color
            if ($more) {
                $next = if ($null -eq $Queue) { Wait-MudBeat $delay } else { 'continue' }
                $writer.WriteLine($next)
                continue
            }
            if ($null -ne $Queue) {
                $command = if ($Queue.Count) { $Queue.Dequeue() } else { 'quit' }
            } else {
                if ($color) { Write-Host "`n> " -NoNewline -ForegroundColor Green }
                else { [Console]::Write('> ') }
                $command = [Console]::ReadLine()
                if ($null -eq $command) { $command = 'quit' }
            }
            if ($legacyShortcuts) { $command = Convert-LegacyMudShortcut $command }
            $control = $command.Trim() -replace '^：', ':'
            if ($control -in ':patch',':热更' -or $control -match '^:(?:apply|安装)(?:\s+(.+))?$') {
                try {
                    if ($control -in ':patch',':热更') {
                        if ($bundled) { throw '独立包请使用 :安装 / :apply <补丁.zip>。' }
                        & "$PSScriptRoot/Start-InsectSpace.ps1" Patch -PackagePath $PackagePath -Port $Port `
                            -Editor $Editor -TimeoutSeconds $TimeoutSeconds
                    } else {
                        if (!$Matches[1]) { throw '用法：:安装 / :apply <补丁.zip>' }
                        $source = (Resolve-Path -LiteralPath $Matches[1].Trim().Trim('"')).ProviderPath
                        Install-MudPatch (Get-ClientRoot) $source
                    }
                    $control = ':reload'
                } catch {
                    if ($null -ne $Queue) { throw }
                    Write-Warning "更新失败，仍使用原版本。$($_.Exception.Message)"
                    $command = 'help'
                }
            }
            if ($control -in ':reload',':重载') { $reload = $true; $command = 'quit' }
            if ($command.Length -gt 64) { $command = $command.Substring(0,65) }
            $writer.WriteLine($command)
        }
        if (!$run.WaitForExit(15000) -or $run.ExitCode -ne 0 -or
            (Select-String -LiteralPath $log -Pattern 'BOOT_FAILED|Exception:' -Quiet)) {
            throw 'MUD Player failed to shut down cleanly.'
        }
        return $reload
    } catch {
        throw "$($_.Exception.Message) Player log: $log"
    } finally {
        if ($peer) { $peer.Close() }
        $terminal.Stop()
        $http.Close()
        if ($run) {
            if (!$run.HasExited -and !$run.WaitForExit(1500)) { $run.Kill(); $run.WaitForExit() }
            $run.Dispose()
        }
    }
}

if ($PatchZip -and $Action -ne 'Apply') { throw 'PatchZip is only used by Apply.' }
if ($Action -in 'Build','Patch','Package') {
    if ($bundled) { throw 'Build tools require the source repository.' }
    if ($PSVersionTable.PSVersion.Major -lt 7) {
        # A normal CMD shell may have a different PATH from the developer's build shell.
        $pwsh = (Get-Command pwsh.exe -ErrorAction SilentlyContinue).Source
        if (!$pwsh -and (Test-Path -LiteralPath "$artifacts/pshome")) {
            $pwsh = Join-Path ([IO.File]::ReadAllText("$artifacts/pshome")) 'pwsh.exe'
        }
        if (!$pwsh -or !(Test-Path -LiteralPath $pwsh -PathType Leaf)) { throw 'Install PowerShell 7 (pwsh) to build a client or patch.' }
        $forward = @($Action,'-Port',$Port,'-TimeoutSeconds',$TimeoutSeconds)
        if ($Editor) { $forward += @('-Editor',$Editor) }
        if ($PackagePath) { $forward += @('-PackagePath',$PackagePath) }
        & $pwsh -NoLogo -NoProfile -File $PSCommandPath @forward | Out-Host
        if ($LASTEXITCODE) { throw "InsectSpace $Action failed." }
        return
    }
    & "$PSScriptRoot/platform/Publish-MudTest.ps1" -Task $Action
    return
}
if ($Action -eq 'Apply') {
    if (!$PatchZip) { throw 'Usage: Start-InsectSpace.cmd Apply <patch.zip>' }
    Install-MudPatch (Get-ClientRoot) (Resolve-Path -LiteralPath $PatchZip).ProviderPath
    return
}
$queue = $null
if ($PSBoundParameters.ContainsKey('Commands')) {
    if ($Commands -match "[`r`n]") { throw 'Separate test commands using semicolons.' }
    $queue = [Collections.Generic.Queue[string]]::new([string[]]$Commands.Split(';'))
}
do {
    $folder = Get-ClientRoot
    $patch = Get-ActivePatch $folder
    try {
        if ($Action -eq 'Status') {
            Write-Host "InsectSpace  /  LOCAL`n版本  $($patch.Info.version)`n目录  $folder"
            return
        }
        $reload = Start-MudSession "$folder/Player" $patch "$folder/Logs" $queue `
            (Join-Path $folder 'UserData/mud-progress.json')
    } finally { $patch.Zip.Dispose() }
} while ($reload)
