param(
    [string]$GameDir=$env:CRAB_GAME_DIR,
    [ValidateRange(3,16)][int]$Players=3
)
$ErrorActionPreference='Stop'
if (-not $GameDir) {throw 'Set CRAB_GAME_DIR to your game folder'}
$stage=Split-Path $PSScriptRoot -Parent
$core="$GameDir\BepInEx\core"
$managed="$GameDir\AnotherCrabsTreasure_Data\Managed"
$csc="$env:windir\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
$ErrorActionPreference='Stop'; $ct="$PSScriptRoot\run-build";New-Item -ItemType Directory -Path $ct -Force | Out-Null
Copy-Item -LiteralPath "$managed\com.rlabrecque.steamworks.net.dll","$managed\UnityEngine.CoreModule.dll" -Destination $ct -Force
foreach($lib in "0Harmony","Mono.Cecil","Mono.Cecil.Mdb","Mono.Cecil.Pdb","Mono.Cecil.Rocks","MonoMod.RuntimeDetour","MonoMod.Utils"){Copy-Item -LiteralPath "$core\$lib.dll" -Destination $ct -Force}
$files=(Get-ChildItem -LiteralPath "$stage\src\Net" -Filter '*.cs').FullName+(Get-ChildItem -LiteralPath "$stage\src\Game" -Filter 'World*.cs').FullName
& $csc /nologo /define:COMBAT /nowarn:0414 /platform:x64 "/r:$env:windir\Microsoft.NET\Framework64\v4.0.30319\netstandard.dll" "/r:$ct\com.rlabrecque.steamworks.net.dll" "/r:$ct\0Harmony.dll" "/out:$ct\CombatTest.exe" $files "$stage\tests\World.cs" "$stage\tests\CombatFixture.cs" "$stage\tests\CombatTest.cs"
if($LASTEXITCODE -ne 0){throw 'compile failed'}
$ErrorActionPreference='Stop'; $ct="$PSScriptRoot\run-build";$dest="$PSScriptRoot\run-combat-"+[guid]::NewGuid().ToString('N').Substring(0,8);New-Item -ItemType Directory -Path $dest -Force | Out-Null; $dest
$jobs=@()
for($i=0;$i -lt $players;$i++){
$jobs+=Start-Process -FilePath "$ct\CombatTest.exe" -ArgumentList "$i $players" -WorkingDirectory $dest -WindowStyle Hidden -RedirectStandardOutput "$dest\$i.txt" -RedirectStandardError "$dest\$i.err" -PassThru
if($i -eq 0){for($p=0; $p -lt 70 -and -not $jobs[0].HasExited -and -not (Test-Path -LiteralPath "$dest\ready.tmp"); $p++){Start-Sleep -Milliseconds 100};if($jobs[0].HasExited){break}}
}
foreach($j in $jobs){[void]$j.WaitForExit(60000)}
foreach($n in Get-ChildItem -LiteralPath $dest -Filter '*.txt'){ $n.Name+' '+(Select-String -LiteralPath $n.FullName -Pattern '^PASS').Count; Select-String -LiteralPath $n.FullName -Pattern 'ERROR|FAIL|WARN|Exception' -Context 0,2 -Encoding UTF8 | Select-Object -First 3 | ForEach-Object {$_.ToString()}}
Get-Content -LiteralPath "$dest\0.err" -Tail 10; Get-Content -LiteralPath "$dest\0.txt" -Encoding UTF8 -Tail 15
if ($jobs.Count -ne $Players) {throw 'Players did not start'}
foreach ($job in $jobs) {
    if (-not $job.HasExited -or ($null -ne $job.ExitCode -and $job.ExitCode -ne 0)) {throw "Player failed, see $dest"}
}
for ($i=0;$i -lt $Players;$i++) {
    if (-not (Select-String -LiteralPath "$dest\$i.txt" -SimpleMatch 'PASS reset on leave')) {throw "Incomplete test, see $dest"}
}
if (Select-String -Path "$dest\*.txt" -Pattern '^FAIL|^WARN|^ERROR') {throw "Check logs in $dest"}
Write-Output "All $Players players passed"

