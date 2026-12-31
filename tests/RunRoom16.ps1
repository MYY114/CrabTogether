param([string]$GameDir=$env:CRAB_GAME_DIR)
if (-not $GameDir) { throw "Specify -GameDir or set CRAB_GAME_DIR." }
$stage=Split-Path $PSScriptRoot -Parent
$managed="$GameDir\AnotherCrabsTreasure_Data\Managed"
$csc="$env:windir\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
$ErrorActionPreference='Stop'
$testDir="$PSScriptRoot\run-room16";New-Item -ItemType Directory -Force -Path $testDir | Out-Null
Copy-Item -LiteralPath "$managed\com.rlabrecque.steamworks.net.dll","$managed\UnityEngine.CoreModule.dll" -Destination $testDir -Force
$netFiles=(Get-ChildItem -LiteralPath "$stage\src\Net" -Filter '*.cs').FullName
& $csc /nologo /nowarn:0414 /platform:x64 "/r:$env:windir\Microsoft.NET\Framework64\v4.0.30319\netstandard.dll" "/r:$testDir\com.rlabrecque.steamworks.net.dll" "/out:$testDir\Room16.exe" $netFiles "$stage\tests\World.cs" "$stage\tests\Room16.cs"
if ($LASTEXITCODE -ne 0){throw 'compile failed'}
[Console]::OutputEncoding=[Text.Encoding]::UTF8
& "$testDir\Room16.exe" | Tee-Object -FilePath "$testDir\results.txt" | Select-String -Pattern 'PASS|FAIL|Exception'
if ($LASTEXITCODE -ne 0) { throw "Room16 failed" }
