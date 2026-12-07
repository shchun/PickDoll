param(
    [Parameter(Mandatory)]
    [string]$Player
)

$ErrorActionPreference = 'Stop'
$exe = Get-Item -LiteralPath $Player
if ($exe.PSIsContainer -or $exe.Name -ne 'PickDoll-Week21.exe') {
    throw 'Select the PickDoll-Week21.exe produced by WeekTwentyOneBuilder.BuildManualWindows.'
}

# Unity opens its native log before managed startup, so supply its location at launch.
$logRoot = Join-Path ([IO.Path]::GetTempPath()) ('PickDoll-Week21-PlayerLog-' + [guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $logRoot | Out-Null
$log = Join-Path $logRoot 'Player.log'
$playerProcess = Start-Process -FilePath $exe.FullName -WorkingDirectory $exe.DirectoryName -ArgumentList @(
    '--pickdoll-week21-manual-play'
    '-logFile'
    ('"{0}"' -f $log)
) -PassThru

[pscustomobject]@{ PlayerId = $playerProcess.Id; Log = $log }
