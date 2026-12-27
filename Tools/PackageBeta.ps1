# BuildApp/BuildPlayer must have produced a non-development Windows x64 player.
[CmdletBinding()]
param(
    [string]$BuildDir,
    [string]$OfficeNotice,
    [Parameter(Mandatory=$true)][ValidateNotNullOrEmpty()][string]$OpenCodeBinary,
    [Parameter(Mandatory=$true)][string]$WorkDirectory,
    [Parameter(Mandatory=$true)][string]$OutputDirectory
)
$ErrorActionPreference='Stop'
$repo=Split-Path -Parent $PSScriptRoot
if(!$BuildDir){$BuildDir=Join-Path $repo 'Build'}
$BuildDir=(Resolve-Path -LiteralPath $BuildDir).Path
$prefix='WH-OP-v1.0'
$name="$prefix-Windows-x64.zip"
$job=New-Item -ItemType Directory -Path (Join-Path $WorkDirectory ('distribution-'+[guid]::NewGuid().ToString('N')))
$stage=(New-Item -ItemType Directory -Path (Join-Path $job.FullName $prefix)).FullName
$verify=(New-Item -ItemType Directory -Path (Join-Path $job.FullName ('Extracted '+[char]0x9CB8+[char]0x9C7C))).FullName
$out=(New-Item -ItemType Directory -Path $OutputDirectory -Force).FullName
$zip=Join-Path $job.FullName $name
$utf8=New-Object System.Text.UTF8Encoding($true)

foreach($entry in 'WhaleFocus.exe','UnityPlayer.dll','UnityCrashHandler64.exe','dstorage.dll','dstoragecore.dll','D3D12','MonoBleedingEdge','WhaleFocus_Data'){
    Copy-Item -LiteralPath (Join-Path $BuildDir $entry) -Destination $stage -Recurse
}
& "$PSScriptRoot\BuildVoice.ps1" -OutputDirectory $stage
& "$PSScriptRoot\BuildMusic.ps1" -OutputDirectory $stage
foreach($doc in 'CREDITS','README'){
    $body=[IO.File]::ReadAllText("$repo\docs\BETA-$doc.txt")
    [IO.File]::WriteAllText("$stage\$doc.txt",($body -replace '\r?\n',[Environment]::NewLine),$utf8)
}
$notices=(New-Item -ItemType Directory -Path "$stage\Notices").FullName
Copy-Item -LiteralPath "$repo\LICENSE" -Destination $stage
Copy-Item -LiteralPath "$repo\UnityApp\Assets\Animations\UAL1_LICENSE_CC0.txt" -Destination $notices
if(!$OfficeNotice){$OfficeNotice=Join-Path $repo 'UnityApp\Assets\Modern Office\Readme.txt'}
Copy-Item -LiteralPath $OfficeNotice -Destination "$notices\Modern-Office.txt"
$root="$stage\WhaleFocus_Data"
$assets="$root\StreamingAssets"
$expected=@('ds','claude','qwen','gemini','gpt','grok','kimi','glm')|ForEach-Object{"Cast\$_.bytes"}
$expected+='Displays\Codex.png'
$actual=@(Get-ChildItem -LiteralPath $assets -Recurse -File -Force|ForEach-Object{$_.FullName.Substring($assets.Length+1)})
if(Compare-Object $expected $actual){throw 'Unexpected streaming assets'}
if(!(Test-Path "$root\Managed\Assembly-CSharp.dll")){throw 'Missing game assembly'}
if(!(Select-String -Path "$root\boot.config" -SimpleMatch 'single-instance=' -Quiet)){throw 'Wrong build settings'}
# Keep only the PDB filename in the staged assembly's CodeView record.
# Leave the original build, IL, debug identifier and section sizes unchanged.
$assembly=Join-Path $root 'Managed\Assembly-CSharp.dll'
$bytes=[IO.File]::ReadAllBytes($assembly)
$ascii=[Text.Encoding]::ASCII.GetString($bytes)
$record=$ascii.IndexOf('RSDS',[StringComparison]::Ordinal)
if($record -ge 0){
    $start=$record+24
    $end=$ascii.IndexOf([char]0,$start)
    if($end -le $start){throw 'Malformed CodeView path'}
    $path=$ascii.Substring($start,$end-$start)
    $leaf='Assembly-CSharp.pdb'
    if($path.EndsWith($leaf,[StringComparison]::OrdinalIgnoreCase) -and $path.Length -gt $leaf.Length){
        [Array]::Clear($bytes,$start,$end-$start)
        [Text.Encoding]::ASCII.GetBytes($leaf).CopyTo($bytes,$start)
        [IO.File]::WriteAllBytes($assembly,$bytes)
    }
}
if([Text.Encoding]::ASCII.GetString($bytes) -match '(?i)[A-Z]:[\\/]Users[\\/]'){throw 'Local profile path in game assembly'}
# Package only the pinned redistributable, never an installed profile or model cache.
if($OpenCodeBinary){
    $pinned='EEA8F02C886AB2ED94A2B7C67B1BCEE03FB63F813C3BFB8492794A475BE0865F'
    if((Get-FileHash -LiteralPath $OpenCodeBinary -Algorithm SHA256).Hash -ne $pinned){throw 'Unexpected OpenCode binary'}
    if(Test-Path -LiteralPath "$out\$name"){throw 'Release ZIP already exists. Use a fresh output directory.'}
    if(!$ascii.Contains('OpenCodeWire') -or $ascii.Contains('CheckOpenCode') -or [Text.Encoding]::Unicode.GetString($bytes) -match 'local-sample|-wfProbe|WFQA_'){throw 'Wrong release assembly'}
    [void](New-Item -ItemType Directory -Path "$stage\OpenCode")
    Copy-Item -LiteralPath $OpenCodeBinary -Destination "$stage\OpenCode\opencode.exe"
    Copy-Item -LiteralPath "$repo\docs\OpenCode-MIT.txt" -Destination "$stage\OpenCode\LICENSE"
    $guide=[IO.File]::ReadAllText("$repo\docs\OpenCode.txt")
    [IO.File]::WriteAllText("$stage\README.txt",$guide+[Environment]::NewLine+[Environment]::NewLine+[IO.File]::ReadAllText("$stage\README.txt"),$utf8)
    [IO.File]::AppendAllText("$stage\CREDITS.txt",[Environment]::NewLine+'OpenCode 2.6.7 - Copyright (c) 2025 opencode - MIT - see OpenCode/LICENSE and https://github.com/anomalyco/opencode/releases/tag/v2.6.7'+[Environment]::NewLine,$utf8)
}
$files=@(Get-ChildItem -LiteralPath $stage -Recurse -File -Force |Sort-Object FullName)
# Match both UTF-8/ASCII and UTF-16 strings. Never print a hit or a secret.
$pattern='(?:(?:sk-|xai-|AQ\.)[a-zA-Z0-9_.-]{24,}|[a-fA-F0-9]{32}\.[a-zA-Z0-9_-]{16,}|AIza[0-9A-Za-z_-]{35}|-----BEGIN (?:RSA |EC )?PRIVATE KEY-----)'
$secret=[regex]$pattern
$wide=[regex]'(?:s\x00k\x00-\x00|x\x00a\x00i\x00-\x00|A\x00Q\x00\.\x00)(?:[a-zA-Z0-9_.-]\x00){24,}|(?:[a-fA-F0-9]\x00){32}\.\x00(?:[A-Za-z0-9_-]\x00){16,}|A\x00I\x00z\x00a\x00(?:[0-9A-Za-z_-]\x00){35}'
$lines=@(foreach($f in $files){
    $rel=$f.FullName.Substring($stage.Length+1).Replace('\','/')
    if($rel -match '(^|/)(\.git|\.env|\.vs|Logs|Temp|Library|\.DS_Store|WhaleFocus\.(keys|save)|MonoDebugger|PlayerConnection)|\.(pdb|mdb|log|dmp|bak|tmp|meta|user|csproj|pem|pfx|sln)$'){throw "Disallowed file $rel"}
    if($OpenCodeBinary -and $rel -ceq 'OpenCode/opencode.exe'){
        if((Get-FileHash -LiteralPath $f.FullName -Algorithm SHA256).Hash -ne $pinned){throw 'OpenCode copy changed'}
        "$($pinned.ToLowerInvariant())  $rel"
        continue
    }
    $raw=[Text.Encoding]::ASCII.GetString([IO.File]::ReadAllBytes($f.FullName))
    if($secret.IsMatch($raw) -or $wide.IsMatch($raw)){throw "Credential pattern in $rel"}
    $raw=$null
    "$((Get-FileHash -LiteralPath $f.FullName -Algorithm SHA256).Hash.ToLowerInvariant())  $rel"
})
[IO.File]::WriteAllLines("$stage\SHA256SUMS.txt",[string[]]$lines,[Text.Encoding]::ASCII)
tar.exe -a -cf $zip -C $job.FullName $prefix
if($LASTEXITCODE){throw 'Zip failed'}
tar.exe -xf $zip -C $verify
if($LASTEXITCODE){throw 'Extraction failed'}
$extracted="$verify\$prefix"
if(@(Get-ChildItem -LiteralPath $extracted -Recurse -File -Force).Count -ne ($lines.Count+1)){throw 'Wrong file count'}
if((Get-FileHash "$extracted\SHA256SUMS.txt").Hash -ne (Get-FileHash "$stage\SHA256SUMS.txt").Hash){throw 'Manifest mismatch'}
foreach($line in $lines){
    $path=Join-Path $extracted $line.Substring(66)
    if((Get-FileHash -LiteralPath $path -Algorithm SHA256).Hash -ne $line.Substring(0,64)){throw "Checksum mismatch $path"}
}
$hash=(Get-FileHash -LiteralPath $zip -Algorithm SHA256).Hash.ToLowerInvariant()
Copy-Item -LiteralPath $zip -Destination "$out\$name" -Force
if((Get-FileHash -LiteralPath "$out\$name").Hash -ne $hash){throw 'Delivery checksum mismatch'}
[IO.File]::WriteAllText("$out\$name.sha256","$hash  $name"+[Environment]::NewLine,[Text.Encoding]::ASCII)
Copy-Item -LiteralPath "$extracted\CREDITS.txt" -Destination "$out\$prefix-Credits.txt" -Force
"Verified files=$($lines.Count+1) bytes=$((Get-Item $zip).Length) sha256=$hash"
"TestPlayer=$extracted"
