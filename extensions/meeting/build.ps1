[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$Destination,
    [string]$Configuration = 'Debug',
    [string]$SdkPackages = (Join-Path $PSScriptRoot '../../.local/scene-packages')
)

$ErrorActionPreference = 'Stop'
$PSNativeCommandUseErrorActionPreference = $true
$Destination = [IO.Path]::GetFullPath($Destination)
$SdkPackages = (Resolve-Path $SdkPackages).Path
$client = Join-Path $PSScriptRoot 'client'
$local = New-Item -ItemType Directory -Force (Join-Path $client '.local')
Copy-Item (Join-Path $SdkPackages 'roundtable-scene-sdk-0.0.10.tgz') $local -Force
Push-Location $client
try {
    pnpm install --frozen-lockfile
    pnpm run build
} finally { Pop-Location }

$sdkHash = (Get-FileHash (Join-Path $SdkPackages 'RoundTableMeeting.Scene.Sdk.0.0.1.nupkg')).Hash
$restore = Join-Path $SdkPackages "restore/$sdkHash"
dotnet publish (Join-Path $PSScriptRoot 'server/Meeting.Scene.Extension') -c $Configuration "-p:RestorePackagesPath=$restore" "-p:RestoreAdditionalProjectSources=$SdkPackages" -o (Join-Path $Destination 'server')
$assets = New-Item -ItemType Directory -Force (Join-Path $Destination 'client')
Copy-Item (Join-Path $client 'dist/index.js'), (Join-Path $client 'dist/reminder.js') $assets -Force
Copy-Item (Join-Path $PSScriptRoot 'extension.json') $Destination -Force
