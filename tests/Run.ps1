param([string]$GameDir=$env:CRAB_GAME_DIR)
if (-not $GameDir) { throw "Specify -GameDir or set CRAB_GAME_DIR." }
$ErrorActionPreference='Stop'
$stage=Split-Path $PSScriptRoot -Parent
$managed="$GameDir\AnotherCrabsTreasure_Data\Managed"
$csc="$env:windir\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
$tests="$stage\tests"; $dir="$tests\generated"; $source="$stage\src"; New-Item -ItemType Directory -Path $dir -Force | Out-Null; Copy-Item -LiteralPath "$managed\com.rlabrecque.steamworks.net.dll","$managed\UnityEngine.CoreModule.dll" -Destination $dir -Force
$n=Get-Content -LiteralPath "$source\Net\NetSession.cs" -Encoding UTF8 -Raw
$sync=Get-Content -LiteralPath "$source\Net\PlayerSync.cs" -Encoding UTF8 -Raw
$n=$n.Replace('SteamMatchmaking.', 'FakeLobby.').Replace('InitCallbacks();','').Replace('ReceiveAll();','').Replace('private static void HandleMessage','public static void HandleMessage').Replace('private static void OnLobbyCreated','public static void OnLobbyCreated').Replace('private static void OnLobbyEnter','public static void OnLobbyEnter')
$n=$n.Substring(0,$n.IndexOf('public static bool SendTo('))+'public static bool SendTo(CSteamID target,byte[] data,int channel,int flags){return Wire.Send(MyId,target,data,channel);} '+$n.Substring($n.IndexOf('public static void Broadcast('))
$n=$n.Substring(0,$n.IndexOf('private static void ReceiveAll('))+$n.Substring($n.IndexOf('private static RemotePeer GetOrCreatePeer('))
$n+=[Environment]::NewLine+$sync.Substring($sync.IndexOf('namespace CrabTogether'))
foreach($extra in 'DirectLink','LanRooms'){
  $raw=Get-Content -LiteralPath "$source\Net\$extra.cs" -Encoding UTF8 -Raw
  $n+=[Environment]::NewLine+"namespace CrabTogether {"+($raw -replace "namespace CrabTogether\s*\{","")
}
foreach($x in 'Host','Client'){
  $id=if($x -eq 'Host'){10001}else{20002}
  $n.Replace('namespace CrabTogether',"namespace $x").Replace('SteamUser.GetSteamID()', "new CSteamID($id)").Replace('SteamFriends.GetPersonaName()',('"' + $x + '蟹"')) | Set-Content -LiteralPath "$dir\$x.cs" -Encoding UTF8
}
Push-Location $dir; try{ & $csc /nologo /nowarn:0414 /platform:x64 "/r:$env:windir\Microsoft.NET\Framework64\v4.0.30319\netstandard.dll" /r:com.rlabrecque.steamworks.net.dll /out:Pair.exe Host.cs Client.cs "$tests\World.cs" "$tests\Pair.cs"; if($LASTEXITCODE -eq 0){[Console]::OutputEncoding=[Text.Encoding]::UTF8; & .\Pair.exe | Tee-Object -FilePath .\pair.txt | Select-String "PASS|FAIL|失败|超时"}; if($LASTEXITCODE -ne 0){throw "Regression failed"} } finally {Pop-Location}
