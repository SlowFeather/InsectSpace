# The terminal adapter must also work with the MUD/1 text emitted by existing Players.
param([switch]$Installed)
$ErrorActionPreference = 'Stop'
$tools = Split-Path $PSScriptRoot -Parent
if (!('InsectSpace.Terminal.MudReply' -as [type])) { Add-Type -LiteralPath "$tools/MudConsole.cs" }
$story = "〔浅水里〕`r`n还剩两步水路。"
$status = "林砚 · 未开窍    元石 20 枚`n背包  小包干粮、旧木牌"
$actions = "[1] 往前走一步  /  step`n[2] 一口气往前赶  /  press"
$notice = '【系统提示】获得 小包干粮 x 1、旧木牌 x 1'
$beat = [InsectSpace.Terminal.MudReply]::new("$story`r`n`r`n$status", 1800, $null, $null)
if ($beat.Lines.Count -ne 2 -or $beat.Actions -or ($beat.Status -join "`n") -ne $status -or
    !$beat.Types($beat.Lines[1])) { throw 'The first beat must include status without revealing choices.' }
$welcome = [InsectSpace.Terminal.MudReply]::new("〔林砚 · UID：12345678〕`n$story`n`n$status", 1800, '', $null)
if ($welcome.PlayerName -cne '林砚' -or $welcome.Uid -cne '12345678' -or $welcome.Lines.Count -ne 2 -or
    $welcome.Status.Count -ne 2 -or $beat.Uid) { throw 'The server nameplate belongs in the title only.' }
$grant = [InsectSpace.Terminal.MudReply]::new("$notice`n`n$status`n蛊虫  月光蛊", 1500, 'continue', $null)
if ($grant.Status.Count -ne 3 -or $grant.Actions -or $grant.Lines.Count -ne 1 -or
    $grant.Types($grant.Lines[0])) { throw 'A status change must not enter the story log.' }
$first = [InsectSpace.Terminal.MudReply]::new("我：旧木牌`n$notice`n$story", 1800, '1', $null)
if (!$first.Types($first.Lines[3]) -or $first.Types($first.Lines[0]) -or $first.Types($notice) -or
    $first.Types($first.Lines[2]) -or $first.Actions) { throw 'Only story text should type during a beat.' }
$message = "$story`n`n$status`n`n$actions`n自由回答  /  最多 64 字`n`n帮助 /h    背包 /b"
$panel = [InsectSpace.Terminal.MudReply]::new($message, 0, 'continue', $null)
if ($panel.Lines.Count -ne 2 -or $panel.Status.Count -ne 2 -or $panel.Actions.Count -ne 3 -or
    !$panel.Types($panel.Lines[1])) { throw 'The final beat, controls and shortcuts were not separated.' }
$newPanel = [InsectSpace.Terminal.MudReply]::new($message.Replace('帮助 /h    背包 /b','帮助 H    背包 B'), 0, 'continue', $null)
if ($newPanel.Actions.Count -ne 3 -or $newPanel.Lines.Count -ne 2) { throw 'New menu leaked into story or choices.' }
$skip = [InsectSpace.Terminal.MudReply]::new("$notice`n$message", 0, 'skip', $panel)
if ($skip.Narration -or $skip.Lines[0] -ne $notice -or !$skip.Actions) { throw 'Fast-forward lost a receipt or prompt.' }
foreach ($command in 'step','1','往前走一步') {
    $step = [InsectSpace.Terminal.MudReply]::new('第二步。', 0, $command, $panel)
    if (!$step.Narration -or $step.Actions) { throw "Missing consecutive walking beat: $command" }
}
$stats = [InsectSpace.Terminal.MudReply]::new("〔角色 · 林砚〕`n$status$([char]27)", 0, '/s', $panel)
if ($stats.Status -or $stats.Narration -or $stats.Lines.Count -ne 3 -or
    ($stats.Lines -join '').Contains([char]27)) { throw 'Stats replaced controls or replayed an escape.' }
$trial = [InsectSpace.Terminal.MudReply]::new(
    "我：月刃`n草人生命 100 → 65`n`n$status`n蛊虫  月光蛊`n生命 96/100  真元 80/100  草人 65/100  月刃 冷却 60 帧`n`n[1] 普攻  /  attack`n[2] 调息  /  rest",
    0, 'blade', $panel)
if (!$trial.Battle -or $trial.Narration -or $trial.Status.Count -ne 4 -or $trial.Actions[1] -notmatch '调息') {
    throw 'Combat must update immediately.'
}
$menu = [InsectSpace.Terminal.MudReply]::new("预设  2/2`n`n[6] 近岸登记  /  c01s01.registration`n上一页 prev    取消 cancel", 0, 'next', $panel)
if (!$menu.Status -or $menu.Actions.Count -ne 2) { throw 'Missing paged menu.' }
$rows = @([InsectSpace.Terminal.MudConsole]::Wrap('AB河水。', 6))
if ($rows.Count -ne 2 -or $rows[0] -ne 'AB河' -or $rows[1] -ne '水。') { throw 'Incorrect Chinese wrapping.' }
foreach ($columns in 20,36,37,54,55,61,67,76,78,79,91,103,112,118) {
    $bar = [InsectSpace.Terminal.MudConsole]::MenuBar($columns)
    $wrapped = @([InsectSpace.Terminal.MudConsole]::Wrap($bar, $columns))
    if ($wrapped.Count -ne 1 -or $bar -cnotmatch '^帮助 H .+退出 Q$' -or $bar.Contains('/')) { throw "Invalid menu at $columns columns." }
    $paint = [InsectSpace.Terminal.MudConsole]::PaintMenu($bar)
    if (($paint -replace '\x1b\[[0-9;]+m','') -cne $bar -or
        [regex]::Matches($paint,'\x1b\[4m[A-Z]\x1b\[24m').Count -ne [regex]::Matches($bar,'[A-Z]').Count) {
        throw "Invalid menu underline at $columns columns."
    }
    if ($columns -ge 48 -and ($bar -replace '[ │]', '') -cne '帮助H背包B属性S蛊虫G杀招Z环顾L退出Q') {
        throw "Missing menu command at $columns columns."
    }
    foreach ($online in $true,$false) {
        $title = [InsectSpace.Terminal.MudConsole]::Heading('第一章', '山雨初晴', $online, '林砚', '12345678', $columns)
        if (@([InsectSpace.Terminal.MudConsole]::Wrap($title, $columns)).Count -ne 1 -or
            $title -match 'LOCAL|17779|#|玩家 1' -or ($columns -ge 36 -and !$title.Contains('山雨初晴')) -or
            ($columns -ge 24 -and !$title.Contains('林砚')) -or
            ($online -and $title -notmatch '在线.+UID：12345678') -or
            (!$online -and (!$title.Contains('离线预览') -or $title.Contains('UID')))) {
            throw "Invalid player title at $columns columns: $title"
        }
    }
}
$rank = '林砚 · 一转初阶  ·  丁等资质  ·  空窍容量 25%    元石 55 枚'
$aligned = [InsectSpace.Terminal.MudConsole]::StatusLine($rank, 72)
if (@([InsectSpace.Terminal.MudConsole]::Wrap($aligned, 72)).Count -ne 1 -or
    @([InsectSpace.Terminal.MudConsole]::Wrap($aligned, 71)).Count -ne 2 -or !$aligned.EndsWith('元石 55 枚') -or
    [InsectSpace.Terminal.MudConsole]::StatusLine($rank, 20) -cne $rank) { throw 'Currency column displaced the rank.' }
$choices = @('[1] 走一步  /  step','[2] 一口气往前赶  /  press','自由回答  /  最多 64 字')
$aligned = @([InsectSpace.Terminal.MudConsole]::ActionLines($choices, 72))
$narrow = @([InsectSpace.Terminal.MudConsole]::ActionLines($choices, 20))
if ($aligned[0] -cne '[1] 走一步        /  step' -or $aligned[1] -cne $choices[1] -or $aligned[2] -cne $choices[2] -or
    $narrow[0] -cne $choices[0]) {
    throw 'Choice labels and shortcuts did not align or wrap correctly.'
}
Write-Host 'MUD_CONSOLE_PASSED: story, live status, receipts, quick skip, walking, queries, battle, wrapping, title, menu and aligned choices.'

if (!$Installed) { return }
# Never attach a test client to the developer's default player or reuse another save.
$listener = [Net.Sockets.TcpListener]::new([Net.IPAddress]::Loopback, 0)
$http = [Net.Sockets.TcpListener]::new([Net.IPAddress]::Loopback, 0)
try {
    $listener.Start()
    $http.Start()
    $port = $listener.LocalEndpoint.Port
    $resourcePort = $http.LocalEndpoint.Port
    $folder = Join-Path (Split-Path $tools -Parent) ".artifacts/mud-server/$port"
    $profileDir = Join-Path $env:LOCALAPPDATA "InsectSpace/LocalMud/$port"
    if ($port -eq 17779 -or (Test-Path $folder) -or (Test-Path $profileDir)) { throw 'Test port has existing data.' }
} finally {
    $listener.Stop()
    $http.Stop()
}
$exe = Join-Path $folder 'InsectSpace.Server.exe'
try {
    foreach ($commands in 'token;B;q','h;s;b;g;z;W;L;Q') {
        $text = & "$tools/Start-InsectSpaceAll.cmd" -ServerPort $port -Port $resourcePort -Commands $commands | Out-String
        if ($LASTEXITCODE -ne 0 -or $text -notmatch "服务端存档 127.0.0.1:$port" -or
            $text -notmatch '〔行囊 · 服务端〕' -or $text -notmatch '旧木牌' -or $text.Contains([char]27)) {
            throw "Unexpected combined launch: $text"
        }
        $hostProcess = Get-Process -Name InsectSpace.Server | Where-Object Path -eq $exe
        if (!$hostProcess) { throw 'Missing test host.' }
        $gm = & "$tools/Start-InsectSpaceServer.cmd" GM -NoBuild -ServerPort $port -Commands /s -Json | ConvertFrom-Json
        $identity = "$($gm.data.displayName) · UID：$($gm.data.uid)"
        if ($identity -notmatch '^[\u4e00-\u9fff]{2} · UID：[1-9][0-9]{7}$' -or !$text.Contains("〔$identity〕") -or
            $gm.data.sceneId -ne 'c01s01.topic') { throw 'Client and GM identity or story mismatch.' }
        if ($commands.StartsWith('token')) {
            $firstId = $hostProcess.Id
            $firstIdentity = $identity
            if ($text -notmatch '【系统提示】获得') { throw 'Missing receipt.' }
        } elseif ($hostProcess.Id -ne $firstId -or $identity -cne $firstIdentity -or $text -notmatch '〔指令一览〕' -or
            $text -notmatch '〔杀招 · 服务端〕' -or $text -notmatch '尚未习得杀招' -or
            $text -notmatch '〔元石 · 服务端〕' -or $text -match '【系统提示】获得' -or $text -notmatch '服务端进度 · 石阶闲谈') {
            throw 'Failed to reuse the host and resume the same player.'
        }
    }
    Write-Host "MUD_ALL_PASSED: localhost $port, cold launch, shared inventory, resume and host reuse."
} finally {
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
