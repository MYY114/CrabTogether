param([string]$GameDir=$env:CRAB_GAME_DIR)
if (-not $GameDir) { throw "Specify -GameDir or set CRAB_GAME_DIR." }
$stage=Split-Path $PSScriptRoot -Parent
$managed="$GameDir\AnotherCrabsTreasure_Data\Managed"
$csc="$env:windir\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
$ErrorActionPreference='Stop'
$testDir=Join-Path $PSScriptRoot ('run-'+[guid]::NewGuid().ToString('N').Substring(0,8))
New-Item -ItemType Directory -Path $testDir | Out-Null
Copy-Item -LiteralPath "$managed\com.rlabrecque.steamworks.net.dll","$managed\UnityEngine.CoreModule.dll" -Destination $testDir
$netFiles=(Get-ChildItem -LiteralPath "$stage\src\Net" -Filter '*.cs').FullName
& $csc /nologo /nowarn:0414 /platform:x64 "/r:$env:windir\Microsoft.NET\Framework64\v4.0.30319\netstandard.dll" "/r:$testDir\com.rlabrecque.steamworks.net.dll" "/out:$testDir\Loopback.exe" $netFiles "$stage\tests\World.cs" "$stage\tests\Loopback.cs"
if ($LASTEXITCODE -ne 0){throw 'compile failed'}
$server=Start-Process -FilePath "$testDir\Loopback.exe" -ArgumentList 'host' -WindowStyle Hidden -WorkingDirectory $testDir -RedirectStandardOutput "$testDir\host.txt" -RedirectStandardError "$testDir\host.err" -PassThru
for ($i=0; $i -lt 70 -and -not $server.HasExited -and -not (Test-Path -LiteralPath "$testDir\test-key.tmp");$i++){Start-Sleep -Milliseconds 80}
if (Test-Path -LiteralPath "$testDir\test-key.tmp"){
$guest=Start-Process -FilePath "$testDir\Loopback.exe" -ArgumentList 'client' -WindowStyle Hidden -WorkingDirectory $testDir -RedirectStandardOutput "$testDir\client.txt" -RedirectStandardError "$testDir\client.err" -PassThru
$guest.WaitForExit(18000)
}
$server.WaitForExit(18000)
$testDir
Get-ChildItem -LiteralPath $testDir -File | Where-Object Extension -in '.txt','.err' | ForEach-Object {Get-Content -LiteralPath $_.FullName -Encoding UTF8}
if ($server.ExitCode -ne 0 -or $null -eq $guest -or $guest.ExitCode -ne 0 -or (Select-String -LiteralPath "$testDir\host.txt","$testDir\client.txt" -Pattern '^PASS').Count -ne 25){throw 'Loopback test failed'}
