# Exercise only a disposable copy of a locally built distribution, never a user's running package.
param([string]$FullZip, [string]$PatchZip, [ValidateRange(1024,65535)][int]$Port = 18090, [switch]$Installed)
$ErrorActionPreference = 'Stop'
if ($Installed -and ($FullZip -or $PatchZip)) { throw 'Installed tests only the current patch, not a distribution ZIP.' }
$root = Split-Path (Split-Path $PSScriptRoot -Parent) -Parent
$out = Join-Path $root ('.artifacts/validation/mud/test-' + [Guid]::NewGuid().ToString('N'))
$activePatch = $null
if (!$FullZip) {
    $latest = (Get-Content "$root/.artifacts/client-test/latest" -Raw).Trim()
    if ($latest -cnotmatch '^native-patch-[a-f0-9]{32}$') { throw 'Invalid local client pointer.' }
    $FullZip = "$root/.artifacts/client-test/InsectSpace-MUD-$latest.zip"
    # Patch updates current, not the original distribution. Exercise it from the first line.
    if (!$PatchZip) {
        $folder = "$root/.artifacts/client-test/$latest"
        $current = (Get-Content "$folder/current" -Raw).Trim()
        if ($current -cnotmatch '^native-patch-[a-f0-9]{32}$') { throw 'Invalid local patch pointer.' }
        $activePatch = "$folder/Patches/$current.zip"
    }
}
$client = "$out/test client"
if ($Installed) {
    # No new distribution. Keep the user's save, logs and patch history outside this run.
    [void][IO.Directory]::CreateDirectory("$client/Patches")
    Copy-Item -LiteralPath "$folder/Player" -Destination "$client/Player" -Recurse
    Copy-Item -LiteralPath "$folder/local-test-package.json","$folder/Start-InsectSpace.ps1","$folder/Start-InsectSpace.cmd","$folder/MudConsole.cs" -Destination $client
} else { Expand-Archive -LiteralPath $FullZip -DestinationPath $client }
$tool = "$client/Start-InsectSpace.ps1"
if ($activePatch) { & $tool Apply $activePatch }
$before = [IO.File]::ReadAllText("$client/current")
if ($activePatch -and $before -cne $current) { throw 'Did not select the active MUD patch.' }
$native = (Get-FileHash -LiteralPath "$client/Player/GameAssembly.dll").Hash
if ((Test-Path "$client/UserData") -or (!$Installed -and (Test-Path "$client/Player/InsectSpace.Validation_Data/yoo")) -or
    (Get-ChildItem -LiteralPath $client -Recurse | Where-Object { $_.Name -match 'DontShip|DoNotShip|\.(log|pdb|report)$' })) {
    throw 'Save data, debug files or an existing download cache were included in the distribution.'
}

foreach ($type in 'wrong-player','damaged') {
    $bad = "$out/$type.zip"
    Copy-Item -LiteralPath "$client/Patches/$before.zip" -Destination $bad
    $zip = [IO.Compression.ZipFile]::Open($bad, 'Update')
    try {
        if ($type -eq 'wrong-player') {
            $item = $zip.GetEntry('patch.json')
            $reader = [IO.StreamReader]::new($item.Open())
            try { $info = $reader.ReadToEnd() | ConvertFrom-Json } finally { $reader.Dispose() }
            $info.nativeLibrarySha256 = '0' * 64
            $item.Delete()
            $writer = [IO.StreamWriter]::new($zip.CreateEntry('patch.json').Open())
            try { $writer.Write(($info | ConvertTo-Json -Depth 4)) } finally { $writer.Dispose() }
            $reason = 'Patch and native Player do not match'
        } else {
            $stream = ($zip.Entries | Where-Object Name -Like '*.rawfile' | Select-Object -First 1).Open()
            try { $stream.SetLength(0) } finally { $stream.Dispose() }
            $reason = 'Damaged patch file'
        }
    } finally { $zip.Dispose() }
    try { & $tool Apply $bad; throw "Accepted $type ZIP" }
    catch { if ($_.Exception.Message -notmatch $reason) { throw } }
    if ([IO.File]::ReadAllText("$client/current") -cne $before) { throw 'Rejected patch moved current.' }
}

$commands = [Collections.Generic.List[string]]::new()
$commands.AddRange([string[]]@('HELP','stats','bag','元石','Gu','pouch','Stones','背包','蛊虫',
    '我想去山里','promise','relations'))
# Explicit upgrade tests still start with the archived, pre-walking client.
if ($activePatch) {
    $commands.AddRange([string[]]@('steady','ford','step','step','step','step',':reload','press','press','focus'))
}
$commands.AddRange([string[]]@('help elder','bag',':reload','stats'))
if ($PatchZip) { $commands.Add(':安装 "' + (Resolve-Path -LiteralPath $PatchZip).ProviderPath + '"') }
else { $commands.Add('：重载') }
$commands.AddRange([string[]]@('存档','关系','跳转 10','月刃',':reload',
    '存档','试招','撤退','回到学堂','存档','进度','下一页','7','1','退出'))
$script = $commands -join ';'
$preview = @{}
if ((Get-Command $tool).Parameters.ContainsKey('Offline')) { $preview.Offline = $true }
$text = & $tool Run @preview -Commands $script -Port $Port 6>&1 | Out-String
$after = [IO.File]::ReadAllText("$client/current")
$text | Set-Content -LiteralPath "$out/transcript.txt" -Encoding utf8NoBOM
foreach ($marker in "LOCAL MUD | $before","LOCAL MUD | $after",'我：我想去山里','已知信息','草人生命','退回木棚',
    '〔指令一览〕','元石 stones','蛊虫 gu',':安装 :apply','〔角色 · 林砚〕','〔行囊 · 本机预览〕',
    '元石 0 枚','背包  空','元石  20 枚','[2] 补过的布袋  /  pouch','我：我等你',
    '背包  小包干粮、入典名牌、补过的布袋 等 4 件','补过的布袋、学堂报到帖',
    '〔地下暗河〕','〔河水到膝〕','〔开窍仪式〕','〔近岸登记〕','[1] 帮忙收齐散页  /  help elder',
    '已载入本机进度 · 桥头赴约','已载入本机进度 · 学堂木棚','上次试招已中断',
    '本机自动存档正常') {
    if (!$text.Contains($marker)) { throw "Missing $marker. See $out/transcript.txt" }
}
$initialJourney = $text.Substring(0, $text.IndexOf("LOCAL MUD | $after", $text.IndexOf('已载入本机进度 · 桥头赴约')))
$panels = [regex]::Matches($initialJourney, '林砚 · 一转初阶  ·  [甲乙丙丁]等资质  ·  空窍容量 [2-9]\d%')
$route = if ($activePatch) {
    '(?s)〔家主阁前〕[^\[]*〔地下暗河〕.*? /  steady.*?〔河水到膝〕.*? /  ford.*?〔青石边〕.*? /  step.*?〔浅水里〕.*?〔岸边〕.*?〔月兰花海〕.*? /  step.*?第一步。.*?已载入本机进度 · 花海深处.*?第一步。.*?〔开窍仪式〕.*? /  focus.*?〔青铜海〕.*?〔近岸登记〕'
} else { '(?s)〔家主阁前〕[^\[]*〔开窍仪式〕[^\[]*〔近岸登记〕' }
if ($panels.Count -lt 3 -or ($panels.Value | Select-Object -Unique).Count -ne 1 -or
    $initialJourney -match '蛊虫 暂无|禾生信任 0|家老信任 0|\[1\] (继续|跟随家老|走到石盘|去木棚)|旁白未完|未识别这条指令' -or
    $initialJourney -notmatch $route) {
    throw "Unexpected decision, supplies or aptitude before/after resume. See $out/transcript.txt"
}
if ($activePatch) {
    $chapter = Get-Content "$root/client/unity/InsectSpaceClient/Assets/InsectSpace/Content/Data/mud_chapter_01.json" -Raw -Encoding UTF8 | ConvertFrom-Json
    foreach ($id in 'c01s01.start','c01s01.awaken','c01s01.wait') {
        $scene = $chapter.Scenes | Where-Object Id -eq $id
        if (!$scene -or !$initialJourney.Contains($scene.Lines[0].Text)) {
            throw "The active patch did not play the current chapter at $id. Run Patch first. See $out/transcript.txt"
        }
    }
}
if (($PatchZip -and $before -ceq $after) -or $text.Contains([char]27) -or
    ([regex]::Matches($text, '〔雨后清晨〕')).Count -ne 1 -or
    $native -ne (Get-FileHash -LiteralPath "$client/Player/GameAssembly.dll").Hash) {
    throw 'Expected saved-story resume, the requested version change and one unchanged native Player.'
}
$save = Get-Content -Raw -LiteralPath "$client/UserData/mud-progress.json" | ConvertFrom-Json
if ($save.schemaVersion -ne 1 -or $save.sceneId -ne 'c01s02.trusted-route' -or
    !$save.relationships -or $save.relationships.Count -lt 1) {
    throw 'The resumed story or NPC relationship was not persisted.'
}
& $tool 安装 "$client/Patches/$before.zip"
if ([IO.File]::ReadAllText("$client/current") -cne $before) { throw 'Rollback did not select the previous version.' }
$training = & $tool 运行 @preview -Commands 'bag;JuMp 10;blade;gu;调息;蛊虫;retreat;return;：重载;bag;退出' -Port $Port 6>&1 | Out-String
$training | Set-Content -LiteralPath "$out/training.txt" -Encoding utf8NoBOM
foreach ($marker in '已载入本机进度 · 禾生邀约','元石 55 枚','月光蛊 ×1（借用）','[2] 月刃  /  blade',
    '状态  冷却 60 帧','状态  冷却 40 帧','已载入本机进度 · 课后复盘','蛊虫  月光蛊 ×1（借用）') {
    if (!$training.Contains($marker)) { throw "Missing $marker. See $out/training.txt" }
}
Write-Host "MUD_PACKAGE_PASSED before=$before after=$after evidence=$out"
