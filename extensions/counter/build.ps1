[CmdletBinding()]
param(
    [string]$Configuration = 'Debug',
    [string]$Destination,
    [string]$SdkPackages
)

$ErrorActionPreference = 'Stop'
$PSNativeCommandUseErrorActionPreference = $true
$repo = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../..'))
if (!$Destination) { $Destination = Join-Path $repo "Server/RoundTableMeeting/bin/$Configuration/net10.0/extensions/counter" }
if (!$SdkPackages) { $SdkPackages = Join-Path $repo '.local/scene-packages' }
$Destination = [IO.Path]::GetFullPath($Destination)
$SdkPackages = [IO.Path]::GetFullPath($SdkPackages)
New-Item -ItemType Directory -Force $SdkPackages | Out-Null
if (Test-Path (Join-Path $repo 'Server/RoundTableMeeting.Scene.Sdk/RoundTableMeeting.Scene.Sdk.csproj')) {
    dotnet pack (Join-Path $repo 'Server/RoundTableMeeting.Scene.Sdk') -c Release -o $SdkPackages
    npm pack (Join-Path $repo 'Client/roundtable-scene-sdk') --pack-destination $SdkPackages --silent
}
$client = Join-Path $PSScriptRoot 'client'
$local = New-Item -ItemType Directory -Force (Join-Path $client '.local')
Copy-Item (Join-Path $SdkPackages 'roundtable-scene-sdk-0.0.10.tgz') $local -Force
Push-Location $client
try {
    npm ci --no-audit --no-fund
    npm run build
} finally { Pop-Location }
$server = Join-Path $PSScriptRoot 'server/Counter.Extension/Counter.Extension.csproj'
# During local development 0.0.1 may be repacked. Isolate restore by actual SDK content.
$sdkHash = (Get-FileHash (Join-Path $SdkPackages 'RoundTableMeeting.Scene.Sdk.0.0.1.nupkg')).Hash
$restore = Join-Path $SdkPackages "restore/$sdkHash"
dotnet publish $server -p:RestorePackagesPath=$restore -c $Configuration "-p:RestoreAdditionalProjectSources=$SdkPackages" -o (Join-Path $Destination 'server')
$ui = New-Item -ItemType Directory -Force (Join-Path $Destination 'client')
Copy-Item (Join-Path $client 'dist/*') $ui -Recurse -Force
Copy-Item (Join-Path $PSScriptRoot 'extension.json') $Destination -Force
