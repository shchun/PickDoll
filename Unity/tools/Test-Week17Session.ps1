param([string]$Editor='C:\Program Files\Unity\Hub\Editor\6000.5.5f1\Editor\Unity.exe')
$ErrorActionPreference='Stop'
$project=[IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..'))
$data=Join-Path (Split-Path $Editor) 'Data'
$mono=Join-Path $data 'MonoBleedingEdge/bin/mono.exe'
$compiler=Join-Path $data 'MonoBleedingEdge/lib/mono/msbuild/Current/bin/Roslyn/csc.exe'
$references=Join-Path $data 'UnityReferenceAssemblies/unity-4.8-api'
$output=Join-Path $project 'Builds/Week17/Checks'
New-Item -ItemType Directory -Path $output -Force | Out-Null
$executable=Join-Path $output 'SessionChecks.exe'
& $mono $compiler -nologo -noconfig -nostdlib+ -target:exe -langversion:latest "-out:$executable" "-r:$references/mscorlib.dll" "-r:$references/System.dll" "-r:$references/System.Core.dll" (Join-Path $project 'Assets/PickDoll/Scripts/Runtime/GameServicesSession.cs') (Join-Path $project 'Assets/PickDoll/Scripts/Editor/WeekSeventeenServiceChecks.cs')
if($LASTEXITCODE -ne 0){throw 'Session logic checks compilation failed'}
& $mono $executable (Join-Path $output 'session-logic-standalone.txt')
if($LASTEXITCODE -ne 0){throw 'Session logic checks failed'}
