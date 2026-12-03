param([int]$Width=540,[int]$Height=960)
$ErrorActionPreference='Stop'
$directory=[IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..\Builds\Week17\Windows'))
$game=Join-Path $directory 'PickDoll.exe'
if(-not(Test-Path -LiteralPath $game)){throw 'Build Week17 Windows first'}
$runId=[Guid]::NewGuid().ToString('N')
$checks=Join-Path $directory ('Checks/'+$runId)
New-Item -ItemType Directory -Path $checks -Force | Out-Null
$runRoot=Join-Path ([IO.Path]::GetTempPath()) ('PickDoll-Week17-'+$runId)
$report=Join-Path $runRoot 'game-services-ui.txt'
$screenshot=Join-Path $runRoot 'game-services-ui.png'
$player=Start-Process -FilePath $game -WorkingDirectory $directory -WindowStyle Hidden -ArgumentList @('--pickdoll-week17-check',('--pickdoll-week17-run='+$runId),'-screen-fullscreen','0','-screen-width',$Width,'-screen-height',$Height,'-logFile',('"'+(Join-Path $checks 'game-services-player.log')+'"')) -PassThru
Write-Output ('Week17 run '+$runId+'; evidence: '+$runRoot+'; log: '+$checks)
$deadline=[DateTime]::UtcNow.AddSeconds(75)
while(-not $player.WaitForExit(1000)){
    if([DateTime]::UtcNow -gt $deadline){Stop-Process -Id $player.Id;throw 'Week17 UI check timed out'}
}
$player.Refresh()
if(-not(Test-Path -LiteralPath $report)){throw "Missing Week17 UI report for run $runId"}
if(-not(Test-Path -LiteralPath $screenshot)){throw "Missing Week17 UI screenshot for run $runId"}
Get-Content -LiteralPath $report
if($player.ExitCode -ne 0 -or (Get-Content -LiteralPath $report -TotalCount 1) -ne 'PASS'){throw 'Week17 UI check failed'}
