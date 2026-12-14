[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$Destination,
    [string]$Configuration = 'Debug',
    [string]$SdkPackages = (Join-Path $PSScriptRoot '../../.local/scene-packages'),
    [string]$Platform = 'all'
)

$ErrorActionPreference = 'Stop'
$PSNativeCommandUseErrorActionPreference = $true
$Destination = [IO.Path]::GetFullPath($Destination)
$SdkPackages = (Resolve-Path $SdkPackages).Path
$client = Join-Path $PSScriptRoot '../../sdk/client/room-chat'
Push-Location $client
try {
    volta run --node 24.20.0 corepack pnpm@11.24.0 install --frozen-lockfile
    node (Join-Path $PSScriptRoot 'build-client.mjs')
} finally { Pop-Location }

$sdkHash = (Get-FileHash (Join-Path $SdkPackages 'RoundTableMeeting.Scene.Sdk.0.1.0.nupkg')).Hash
$restore = Join-Path $SdkPackages "restore/$sdkHash"
$runtimeArguments = @()
if ($Platform -ne 'all') {
    $runtimeArguments = @('--runtime', $Platform, '--self-contained', 'false')
}
dotnet publish (Join-Path $PSScriptRoot 'server/Meeting.Scene.Extension') -c $Configuration "-p:RestorePackagesPath=$restore" "-p:RestoreAdditionalProjectSources=$SdkPackages" -o (Join-Path $Destination 'server') @runtimeArguments
$assets = New-Item -ItemType Directory -Force (Join-Path $Destination 'client')
Copy-Item (Join-Path $client 'dist/index.js') $assets -Force
Copy-Item (Join-Path $client 'dist/assets') $assets -Recurse -Force
Copy-Item (Join-Path $PSScriptRoot 'extension.json') $Destination -Force
