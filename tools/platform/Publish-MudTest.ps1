# Repository-only part of Start-InsectSpace.ps1. The standalone client never invokes an editor.
param([ValidateSet('Build','Patch','Package')][string]$Task)
if (!$artifacts -or !$Task) { throw 'Use Start-InsectSpace.ps1 Build, Patch or Package.' }
$data = Join-Path $repository '.artifacts/unity/ValidationClient/HybridCLRData'
$player = Join-Path $data 'ValidationPlayer'
$validation = Join-Path $repository '.artifacts/validation'
$compression = [IO.Compression.CompressionLevel]::Fastest

function New-CoreZip($Build, $Verified, [string]$File) {
    $core = [IO.Path]::GetFullPath($Build.packageDirectory)
    $allowed = [IO.Path]::GetFullPath("$repository/.artifacts/yoo") + [IO.Path]::DirectorySeparatorChar
    if (!$core.StartsWith($allowed,[StringComparison]::OrdinalIgnoreCase) -or
        (Get-Content -Raw -LiteralPath "$core/Core.version").Trim() -cne $Build.version) {
        throw 'Unexpected Core artifact path or version.'
    }
    $metadata = [ordered]@{
        kind = 'LOCAL MUD WindowsPlayer/1'
        version = $Build.version
        nativeLibrarySha256 = $Verified.nativeLibrarySha256
        gameplaySha256 = $Verified.gameplaySha256
        files = [ordered]@{}
    }
    $zip = [IO.Compression.ZipFile]::Open($File, 'Create')
    try {
        foreach ($entry in Get-ChildItem -LiteralPath $core -File) {
            if ($entry.Extension -eq '.report') { continue }
            $metadata.files[$entry.Name] = (Get-FileHash -LiteralPath $entry.FullName).Hash
            [void][IO.Compression.ZipFileExtensions]::CreateEntryFromFile($zip, $entry.FullName, $entry.Name, $compression)
        }
        $writer = [IO.StreamWriter]::new($zip.CreateEntry('patch.json').Open(), $utf8)
        try { $writer.Write(($metadata | ConvertTo-Json -Depth 4)) } finally { $writer.Dispose() }
    } finally { $zip.Dispose() }
}

function Copy-MudPlayer([string]$Folder) {
    if (![IO.Path]::IsPathFullyQualified($Folder)) { throw 'A full client staging path is required.' }
    $dest = "$Folder/Player"
    [void][IO.Directory]::CreateDirectory($dest)
    [void][IO.Directory]::CreateDirectory("$Folder/Patches")
    foreach ($name in 'InsectSpace.Validation.exe','GameAssembly.dll','baselib.dll','TuanjiePlayer.dll',
        'TuanjieCrashHandler64.exe','WinPixEventRuntime.dll') {
        [IO.File]::Copy("$player/$name","$dest/$name")
    }
    # Keep StreamingAssets/yoo, not the validation Player's downloaded Data/yoo cache.
    foreach ($file in Get-ChildItem -LiteralPath "$player/InsectSpace.Validation_Data" -Recurse -File) {
        $relative = [IO.Path]::GetRelativePath($player, $file.FullName).Replace('\','/')
        if ($relative.StartsWith('InsectSpace.Validation_Data/yoo/') -or $file.Extension -eq '.pdb') { continue }
        $target = Join-Path $dest $relative
        [void][IO.Directory]::CreateDirectory([IO.Path]::GetDirectoryName($target))
        if ($file.Name -eq 'boot.config') {
            Get-Content -LiteralPath $file.FullName | Where-Object { $_ -notmatch '^player-connection-ip=' } |
                Set-Content -LiteralPath $target -Encoding utf8NoBOM
        } else { [IO.File]::Copy($file.FullName, $target) }
    }
    Copy-Item -LiteralPath "$repository/tools/Start-InsectSpace.cmd","$repository/tools/Start-InsectSpace.ps1" -Destination $Folder
    @{ kind = 'LOCAL MUD WindowsPlayer/1'; releaseApproved = $false } | ConvertTo-Json |
        Set-Content -LiteralPath "$Folder/local-test-package.json" -Encoding utf8NoBOM
}

function Publish-VerifiedPatch {
    $build = Get-Content -LiteralPath "$data/native-patch-output.json" -Raw | ConvertFrom-Json
    $verified = Get-Content -LiteralPath "$validation/native-patch-result.json" -Raw | ConvertFrom-Json
    $v = $build.version
    if ($v -cnotmatch $versionPattern -or $v -cne $verified.version -or !$verified.passed -or
        !$verified.nativeLibraryUnchanged -or !$verified.coreVersionRequested -or
        $verified.gameplaySha256 -notmatch '^[0-9a-f]{64}$' -or
        $verified.nativeLibrarySha256 -ne (Get-FileHash -LiteralPath "$player/GameAssembly.dll").Hash) {
        throw 'A matching validated native patch is required. Run Build or Patch first.'
    }
    $previousSave = $null
    $hasPreviousSave = $false
    if ($Task -eq 'Package') {
        $previousClient = Get-ClientRoot
        $previousSavePath = Join-Path $previousClient 'UserData/mud-progress.json'
        if ([IO.File]::Exists($previousSavePath)) {
            $previousSave = [IO.File]::ReadAllBytes($previousSavePath)
            $hasPreviousSave = $true
        }
    }
    $output = Join-Path $artifacts $v
    $archive = "$artifacts/InsectSpace-MUD-$v.zip"
    if ($Task -ne 'Patch' -and ((Test-Path -LiteralPath $output) -or (Test-Path -LiteralPath $archive))) {
        throw "Already packaged: $output. Run Patch to create a new version."
    }
    $stage = Join-Path $artifacts ('.stage-' + [Guid]::NewGuid().ToString('N'))
    [void][IO.Directory]::CreateDirectory($stage)
    $zipPath = "$stage/$v.zip"
    New-CoreZip $build $verified $zipPath
    if ($Task -eq 'Patch') {
        $folder = Get-ClientRoot
        $testPlayer = $player
    } else {
        $folder = "$stage/client"
        Copy-MudPlayer $folder
        $testPlayer = "$folder/Player"
    }

    # Test the exact ZIP on a separate Player from any active interactive session.
    $patch = Open-MudPatch $testPlayer $zipPath $v
    try {
        # Dialogue text is editable content, not a release marker.
        $scripted = [Collections.Generic.Queue[string]]::new([string[]]@('1','help','quit'))
        $preflightSave = Join-Path $validation ("mud-preflight-" + [Guid]::NewGuid().ToString('N') + '/mud-progress.json')
        Start-MudSession $testPlayer $patch "$validation/mud" $scripted $preflightSave 6>&1 | Out-Null
        if ($scripted.Count) { throw 'Incomplete MUD terminal smoke run.' }
        Write-Host "MUD_TERMINAL_PASSED version=$v"
    } finally { $patch.Zip.Dispose() }
    Install-MudPatch $folder $zipPath
    if ($Task -eq 'Patch') {
        Write-Host "Patch ZIP: $folder/Patches/$v.zip"
    } else {
        $zip = [IO.Compression.ZipFile]::Open("$stage/full.zip", 'Create')
        try {
            foreach ($file in Get-ChildItem -LiteralPath $folder -File -Recurse) {
                $rel = [IO.Path]::GetRelativePath($folder, $file.FullName).Replace('\','/')
                if ($rel.StartsWith('Player/InsectSpace.Validation_Data/yoo/')) { continue }
                [void][IO.Compression.ZipFileExtensions]::CreateEntryFromFile($zip, $file.FullName, $rel, $compression)
            }
        } finally { $zip.Dispose() }
        [IO.File]::Move("$stage/full.zip", $archive)
        [IO.Directory]::Move($folder, $output)
        if ($hasPreviousSave) {
            $savePath = Join-Path $output 'UserData/mud-progress.json'
            [void][IO.Directory]::CreateDirectory([IO.Path]::GetDirectoryName($savePath))
            [IO.File]::WriteAllBytes($savePath, $previousSave)
        }
        Set-Pointer "$artifacts/latest" $v
        Write-Host "Full client: $archive"
    }
    [IO.File]::Delete($zipPath)
    [IO.Directory]::Delete($stage)
}

[void][IO.Directory]::CreateDirectory($artifacts)
$lock = [IO.File]::Open("$artifacts/publish.lock", 'OpenOrCreate', 'Write', 'None')
try {
    if ($Task -eq 'Patch') {
        $existing = Get-ClientRoot
        if ((Get-FileHash -LiteralPath "$existing/Player/GameAssembly.dll").Hash -ne
            (Get-FileHash -LiteralPath "$player/GameAssembly.dll").Hash) {
            throw 'Different native base. Use Build to create a matching full package.'
        }
    }
    if ($Task -eq 'Build') {
        & "$repository/tools/Invoke-Unity.ps1" -Action Native -Editor $Editor -TimeoutSeconds $TimeoutSeconds
    }
    if ($Task -ne 'Package') {
        & "$repository/tools/Invoke-Unity.ps1" -Action NativePatch -Editor $Editor -TimeoutSeconds $TimeoutSeconds
    }
    Publish-VerifiedPatch
    [IO.File]::WriteAllText("$artifacts/pshome", $PSHOME, $utf8)
} finally { $lock.Dispose() }
