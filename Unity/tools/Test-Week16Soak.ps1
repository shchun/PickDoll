param(
    [Parameter(Mandatory=$true)][string]$Serial,
    [ValidateRange(90,3600)][int]$Seconds=1800,
    [switch]$Install,
    [string]$OutputDirectory,
    [string]$Adb='C:\Program Files\Unity\Hub\Editor\6000.5.5f1\Editor\Data\PlaybackEngines\AndroidPlayer\SDK\platform-tools\adb.exe'
)
$ErrorActionPreference='Stop'
$output=if($OutputDirectory){[IO.Path]::GetFullPath($OutputDirectory)}else{[IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..\Builds\Week16\Device\Soak'))}
New-Item -ItemType Directory -Path $output -Force | Out-Null
function Invoke-Adb {
    param([string[]]$Arguments)
    $result=& $Adb -s $Serial @Arguments
    if($LASTEXITCODE -ne 0){throw "ADB failed: $($Arguments -join ' ')"}
    return $result
}
if($Serial.Contains(':')){& $Adb connect $Serial; if($LASTEXITCODE -ne 0){throw 'ADB connect failed'}}
if($Install){Invoke-Adb -Arguments @('install','-r',(Join-Path $PSScriptRoot '..\Builds\Week16\Android\PickDoll-week16.apk'))}
$root='/sdcard/Android/data/com.precipi.pickdoll/files'
$before=Join-Path $output 'collection-before.json'
$after=Join-Path $output 'collection-after.json'
Invoke-Adb -Arguments @('pull',"$root/collection-v1.json",$before)
$started=$false
try {
    Invoke-Adb -Arguments @('shell','rm','-f',"$root/performance/soak.json")
    Invoke-Adb -Arguments @('shell','am','start','-S','-n','com.precipi.pickdoll/com.unity3d.player.UnityPlayerGameActivity','--ez','pickdoll.soak','true','--ei','pickdoll.soak.seconds',"$Seconds")
    $started=$true; $watch=[Diagnostics.Stopwatch]::StartNew(); $resumed=$false; $soakPid=''; $nextSnapshot=300
    do {
        Start-Sleep -Seconds 10
        if(-not $soakPid){$soakPid=(Invoke-Adb -Arguments @('shell','pidof','com.precipi.pickdoll') | Out-String).Trim()}
        if($Seconds -ge 1800 -and -not $resumed -and $watch.Elapsed.TotalSeconds -ge 300){
            Invoke-Adb -Arguments @('shell','input','keyevent','KEYCODE_HOME')
            Start-Sleep -Seconds 3
            Invoke-Adb -Arguments @('shell','am','start','-n','com.precipi.pickdoll/com.unity3d.player.UnityPlayerGameActivity')
            $resumed=$true
        }
        if($watch.Elapsed.TotalSeconds -ge $nextSnapshot){
            foreach($name in @('current','previous')){
                $exists=Invoke-Adb -Arguments @('shell',"if [ -f $root/diagnostics/$name.log ]; then echo ready; fi")
                if(($exists | Out-String).Trim() -eq 'ready'){Invoke-Adb -Arguments @('pull',"$root/diagnostics/$name.log",(Join-Path $output "joints-$nextSnapshot-$name.log"))}
            }
            $nextSnapshot+=300
        }
        $present=Invoke-Adb -Arguments @('shell',"if [ -f $root/performance/soak.json ]; then echo ready; fi")
        if($watch.Elapsed.TotalSeconds -gt $Seconds+120){throw 'Soak timed out'}
    } while(($present | Out-String).Trim() -ne 'ready')
    foreach($name in @('soak.json','summary.json','current.csv')){Invoke-Adb -Arguments @('pull',"$root/performance/$name",(Join-Path $output $name))}
    foreach($name in @('current','previous')){
        $exists=Invoke-Adb -Arguments @('shell',"if [ -f $root/diagnostics/$name.log ]; then echo ready; fi")
        if(($exists | Out-String).Trim() -eq 'ready'){Invoke-Adb -Arguments @('pull',"$root/diagnostics/$name.log",(Join-Path $output "joints-final-$name.log"))}
    }
    if($soakPid){Invoke-Adb -Arguments @('logcat','-d',"--pid=$soakPid") | Out-File (Join-Path $output 'player.log') -Encoding utf8}
} finally {
    if($started){
        Invoke-Adb -Arguments @('shell','am','force-stop','com.precipi.pickdoll')
        Invoke-Adb -Arguments @('shell','monkey','-p','com.precipi.pickdoll','-c','android.intent.category.LAUNCHER','1')
    }
    Invoke-Adb -Arguments @('pull',"$root/collection-v1.json",$after)
    if((Get-FileHash -LiteralPath $before).Hash -ne (Get-FileHash -LiteralPath $after).Hash){throw 'Real collection changed during isolated soak'}
}
$result=Get-Content -LiteralPath (Join-Path $output 'soak.json') -Raw | ConvertFrom-Json
$result | Select-Object status,version,elapsedSeconds,attempts,completedCycles,timeouts,collected
$result.performance | Format-List
if($result.status -ne 'PASS'){throw 'Week16 soak failed; inspect Device/Soak evidence'}
Write-Output 'PICKDOLL_WEEK16_DEVICE_SOAK_AND_SAVE_PASS'
