param(
    [Parameter(Mandatory)]
    [string]$Player,
    [Parameter(Mandatory)]
    [ValidateSet('540x960', '906x1088')]
    [string]$Size
)

$ErrorActionPreference = 'Stop'
$exe = Get-Item -LiteralPath $Player
if ($exe.PSIsContainer -or $exe.Name -ne 'PickDoll-Week21-Input.exe') {
    throw 'Select the PickDoll-Week21-Input.exe produced by WeekTwentyOneBuilder.BuildInputWindows.'
}

$logRoot = Join-Path ([IO.Path]::GetTempPath()) ('PickDoll-Week21-InputLog-' + [guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $logRoot | Out-Null
$log = Join-Path $logRoot 'Player.log'
$width, $height = $Size.Split('x')
$process = Start-Process -FilePath $exe.FullName -WorkingDirectory $exe.DirectoryName -ArgumentList @(
    "--pickdoll-week21-input-check=$Size"
    '-screen-fullscreen', '0', '-screen-width', $width, '-screen-height', $height
    '-logFile', ('"{0}"' -f $log)
) -PassThru

[pscustomobject]@{ PlayerId = $process.Id; Log = $log }
