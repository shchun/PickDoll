param([int]$Width=540,[int]$Height=960,[switch]$Visible)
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
$windowStyle=if($Visible){'Normal'}else{'Hidden'}
$player=Start-Process -FilePath $game -WorkingDirectory $directory -WindowStyle $windowStyle -ArgumentList @('--pickdoll-week17-check',('--pickdoll-week17-run='+$runId),'-screen-fullscreen','0','-screen-width',$Width,'-screen-height',$Height,'-logFile',('"'+(Join-Path $checks 'game-services-player.log')+'"')) -PassThru
$playerStartedUtc=$player.StartTime.ToUniversalTime()
Write-Output ('Week17 run '+$runId+'; evidence: '+$runRoot+'; log: '+$checks)
$deadline=[DateTime]::UtcNow.AddSeconds(75)
while(-not $player.WaitForExit(1000)){
    if([DateTime]::UtcNow -gt $deadline){
        Stop-Process -Id $player.Id -Force -ErrorAction SilentlyContinue
        [void]$player.WaitForExit(10000)
        $player.Refresh()
        if(-not $player.HasExited){throw "Timed out and child PID $($player.Id) did not exit for run $runId"}
        throw "Week17 UI check timed out; child PID $($player.Id) exited for run $runId"
    }
}
$player.Refresh()
if(-not(Test-Path -LiteralPath $report)){throw "Missing Week17 UI report for run $runId"}
if(-not(Test-Path -LiteralPath $screenshot)){throw "Missing Week17 UI screenshot for run $runId"}
$reportBody=Get-Content -LiteralPath $report -Raw
if($reportBody -notmatch "(?m)^RUN_ID $runId\r?$"){throw "Report run ID mismatch for $runId"}
if((Get-Item -LiteralPath $report).LastWriteTimeUtc -lt $playerStartedUtc){throw "Report predates player run $runId"}
Get-Content -LiteralPath $report
if($player.ExitCode -ne 0 -or (Get-Content -LiteralPath $report -TotalCount 1) -ne 'PASS'){throw "Week17 UI check failed for run $runId"}
Add-Type -AssemblyName System.Drawing
$bitmap=[Drawing.Bitmap]::FromFile($screenshot)
try {
    if($bitmap.Width -ne $Width -or $bitmap.Height -ne $Height){throw "Screenshot dimensions mismatch for run ${runId}: $($bitmap.Width)x$($bitmap.Height)"}
    $samples=[Collections.Generic.HashSet[int]]::new()
    $nonBlack=0
    $stepX=[Math]::Max(1,[int]($bitmap.Width/80)); $stepY=[Math]::Max(1,[int]($bitmap.Height/80))
    for($y=0;$y -lt $bitmap.Height;$y+=$stepY){ for($x=0;$x -lt $bitmap.Width;$x+=$stepX){
        $color=$bitmap.GetPixel($x,$y); $packed=($color.R -shl 16) -bor ($color.G -shl 8) -bor $color.B
        [void]$samples.Add($packed); if($color.R -gt 8 -or $color.G -gt 8 -or $color.B -gt 8){$nonBlack++}
    }}
    if($samples.Count -lt 16 -or $nonBlack -lt 32){throw "Screenshot is blank, black, or single-color for run $runId (sample colors=$($samples.Count), non-black=$nonBlack)"}
    Write-Output "PASS screenshot content run=$runId dimensions=$($bitmap.Width)x$($bitmap.Height) sampledColors=$($samples.Count) nonBlack=$nonBlack window=$windowStyle"
}
finally { $bitmap.Dispose() }
