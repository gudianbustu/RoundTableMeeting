[CmdletBinding()]
param([string]$Configuration = 'Debug', [string]$Destination, [string]$SdkPackages, [switch]$Test, [string]$Platform = 'all')
$ErrorActionPreference = 'Stop'
$PSNativeCommandUseErrorActionPreference = $true
$repo = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../..'))
if (!$Destination) { $Destination = Join-Path $repo "Server/RoundTableMeeting/bin/$Configuration/net10.0/extensions/doudizhu" }
if (!$SdkPackages) { $SdkPackages = Join-Path $repo '.local/scene-packages' }
$SdkPackages = [IO.Path]::GetFullPath($SdkPackages)
New-Item -ItemType Directory -Force $SdkPackages | Out-Null
$sdk = Join-Path $repo 'Server/RoundTableMeeting.Scene.Sdk'
if (Test-Path $sdk) { dotnet pack $sdk -c Release -o $SdkPackages }
$hash = (Get-FileHash (Join-Path $SdkPackages 'RoundTableMeeting.Scene.Sdk.0.1.0.nupkg')).Hash
$restore = Join-Path $SdkPackages "restore/$hash"
if ($Test) {
    node --test (Join-Path $PSScriptRoot 'tests/hints.test.mjs')
    dotnet test (Join-Path $PSScriptRoot 'server/Doudizhu.Tests') -c $Configuration "-p:RestorePackagesPath=$restore" "-p:RestoreAdditionalProjectSources=$SdkPackages"
}
$runtimeArguments = @()
if ($Platform -ne 'all') {
    $runtimeArguments = @('--runtime', $Platform, '--self-contained', 'false')
}
dotnet publish (Join-Path $PSScriptRoot 'server/Doudizhu.Extension') -c $Configuration "-p:RestorePackagesPath=$restore" "-p:RestoreAdditionalProjectSources=$SdkPackages" -o (Join-Path $Destination 'server') @runtimeArguments
$chat = Join-Path $repo 'sdk/client/room-chat'
Push-Location $chat
try { pnpm install --frozen-lockfile } finally { Pop-Location }
$ui = New-Item -ItemType Directory -Force (Join-Path $Destination 'client')
node (Join-Path $PSScriptRoot 'build-client.mjs') (Join-Path $ui 'index.js')
Copy-Item (Join-Path $PSScriptRoot 'extension.json') $Destination -Force
