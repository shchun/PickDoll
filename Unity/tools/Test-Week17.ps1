param([int]$Width=540,[int]$Height=960)
$ErrorActionPreference='Stop'
$directory=[IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..\Builds\Week17\Windows'))
$game=Join-Path $directory 'PickDoll.exe'
if(-not(Test-Path -LiteralPath $game)){throw 'Build Week17 Windows first'}
$checks=Join-Path $directory 'Checks'
New-Item -ItemType Directory -Path $checks -Force | Out-Null
$report=Join-Path ([IO.Path]::GetTempPath()) 'PickDoll-Week17-*\game-services-ui.txt'
$screenshot=Join-Path ([IO.Path]::GetTempPath()) 'PickDoll-Week17-*\game-services-ui.png'
$oldChecks=Get-ChildItem -LiteralPath ([IO.Path]::GetTempPath()) -Directory -Filter 'PickDoll-Week17-*' -ErrorAction SilentlyContinue
foreach($oldCheck in $oldChecks){Remove-Item -LiteralPath (Join-Path $oldCheck.FullName 'game-services-ui.txt') -Force -ErrorAction SilentlyContinue; Remove-Item -LiteralPath (Join-Path $oldCheck.FullName 'game-services-ui.png') -Force -ErrorAction SilentlyContinue}
$player=Start-Process -FilePath $game -WorkingDirectory $directory -ArgumentList @('--pickdoll-week17-check','-screen-fullscreen','0','-screen-width',$Width,'-screen-height',$Height,'-logFile',('"'+(Join-Path $checks 'game-services-player.log')+'"')) -PassThru
$deadline=[DateTime]::UtcNow.AddSeconds(75)
while(-not $player.WaitForExit(1000)){
    if([DateTime]::UtcNow -gt $deadline){Stop-Process -Id $player.Id;throw 'Week17 UI check timed out'}
}
$reportFile=Get-ChildItem -LiteralPath ([IO.Path]::GetTempPath()) -Filter 'game-services-ui.txt' -Recurse -ErrorAction SilentlyContinue | Where-Object { $_.Directory.Name -like 'PickDoll-Week17-*' } | Sort-Object LastWriteTime -Descending | Select-Object -First 1
$screenshotFile=if($reportFile){Join-Path $reportFile.DirectoryName 'game-services-ui.png'}
if(-not $reportFile){throw 'Missing isolated Week17 UI report'}
if(-not(Test-Path -LiteralPath $screenshotFile)){throw 'Missing fresh isolated Week17 UI screenshot'}
Get-Content -LiteralPath $reportFile.FullName
if($player.ExitCode -ne 0 -or (Get-Content -LiteralPath $reportFile.FullName -TotalCount 1) -ne 'PASS'){throw 'Week17 UI check failed'}
