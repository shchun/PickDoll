param([int]$Width=540,[int]$Height=960)
$ErrorActionPreference='Stop'
$directory=[IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..\Builds\Week17\Windows'))
$game=Join-Path $directory 'PickDoll.exe'
if(-not(Test-Path -LiteralPath $game)){throw 'Build Week17 Windows first'}
$checks=Join-Path $directory 'Checks'
New-Item -ItemType Directory -Path $checks -Force | Out-Null
$report=Join-Path $checks 'game-services-ui.txt'
$screenshot=Join-Path $checks 'game-services-ui.png'
if(Test-Path -LiteralPath $report){Remove-Item -LiteralPath $report}
if(Test-Path -LiteralPath $screenshot){Remove-Item -LiteralPath $screenshot}
$player=Start-Process -FilePath $game -WorkingDirectory $directory -ArgumentList @('--pickdoll-week17-check','-screen-fullscreen','0','-screen-width',$Width,'-screen-height',$Height,'-logFile',('"'+(Join-Path $checks 'game-services-player.log')+'"')) -PassThru
$deadline=[DateTime]::UtcNow.AddSeconds(75)
while(-not $player.WaitForExit(1000)){
    if([DateTime]::UtcNow -gt $deadline){Stop-Process -Id $player.Id;throw 'Week17 UI check timed out'}
}
if(-not(Test-Path -LiteralPath $report)){throw 'Missing Week17 UI check report'}
if(-not(Test-Path -LiteralPath $screenshot)){throw 'Missing fresh Week17 UI screenshot'}
Get-Content -LiteralPath $report
if($player.ExitCode -ne 0 -or (Get-Content -LiteralPath $report -TotalCount 1) -ne 'PASS'){throw 'Week17 UI check failed'}
