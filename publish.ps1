[CmdletBinding()]
param(
    [string]$Configuration = 'Release',
    [string]$OutputRoot = (Join-Path $PSScriptRoot 'publish')
)

$ErrorActionPreference = 'Stop'

function Read-PackageChoice {
    param([string]$Title, [string[]]$Options)

    Write-Host $Title
    for ($i = 0; $i -lt $Options.Count; $i++) {
        Write-Host ('  {0}. {1}' -f ($i + 1), $Options[$i])
    }
    do {
        $answer = Read-Host "请输入选项编号（1-$($Options.Count)）"
        $number = 0
        if ([int]::TryParse($answer, [ref]$number) -and $number -ge 1 -and $number -le $Options.Count) {
            return $number
        }
        Write-Host '选项无效，请重新输入。'
    } while ($true)
}

$platformChoice = Read-PackageChoice '选择部署平台' @('全平台', 'Windows (x64)', 'Linux (x64, glibc)')
$platform = @('all', 'win-x64', 'linux-x64')[$platformChoice - 1]
$pdbChoice = Read-PackageChoice '选择调试符号' @('包含 PDB', '不包含 PDB')
$pdb = @('with-pdb', 'no-pdb')[$pdbChoice - 1]

$project = Join-Path $PSScriptRoot 'Server/RoundTableMeeting/RoundTableMeeting.csproj'
$client = Join-Path $PSScriptRoot 'Client/roundTableMeeting'
$OutputRoot = [IO.Path]::GetFullPath($OutputRoot)
$publishDir = Join-Path $OutputRoot 'RoundTableMeeting'
$zipPath = Join-Path $OutputRoot ('RoundTableMeeting{0}-{1}-{2}.zip' -f (Get-Date -Format 'yyyyMMddHHmmss'), $platform, $pdb)

if (!(Test-Path -LiteralPath $project)) { throw "Server project was not found: $project" }
New-Item -ItemType Directory -Force $OutputRoot | Out-Null
if (Test-Path -LiteralPath $publishDir) {
    $existing = Get-Item -LiteralPath $publishDir -Force
    if ($existing.Parent.FullName -ne (Get-Item -LiteralPath $OutputRoot).FullName -or
        ($existing.Attributes -band [IO.FileAttributes]::ReparsePoint)) {
        throw "Unsafe publish directory: $publishDir"
    }
    Remove-Item -LiteralPath $publishDir -Recurse -Force
}
Push-Location (Split-Path $client)
try { & volta run --node 24.20.0 --pnpm 11.24.0 pnpm install --frozen-lockfile; if($LASTEXITCODE){throw 'Frontend dependency installation failed.'}; & volta run --node 24.20.0 --pnpm 11.24.0 pnpm --filter roundtablemeeting build; if($LASTEXITCODE){throw 'Frontend build failed.'} } finally { Pop-Location }
$publishArguments = @('publish', $project, '--configuration', $Configuration, '--output', $publishDir, '-p:PublishClient=false')
if ($platform -ne 'all') {
    $publishArguments += @('--runtime', $platform, '--self-contained', 'false')
}
& dotnet @publishArguments
if ($LASTEXITCODE -ne 0) { throw "Backend publish failed (exit code $LASTEXITCODE)." }
$sdkPackages = Join-Path $PSScriptRoot '.local/scene-packages'
& (Join-Path $PSScriptRoot 'extensions/gomoku/build.ps1') -Configuration $Configuration -Destination (Join-Path $publishDir 'extensions/gomoku') -SdkPackages $sdkPackages -Platform $platform
& (Join-Path $PSScriptRoot 'extensions/doudizhu/build.ps1') -Configuration $Configuration -Destination (Join-Path $publishDir 'extensions/doudizhu') -SdkPackages $sdkPackages -Platform $platform
& (Join-Path $PSScriptRoot 'extensions/soup/build.ps1') -Configuration $Configuration -Destination (Join-Path $publishDir 'extensions/soup') -SdkPackages $sdkPackages -Platform $platform
& (Join-Path $PSScriptRoot 'extensions/xiangqi/build.ps1') -Configuration $Configuration -Destination (Join-Path $publishDir 'extensions/xiangqi') -SdkPackages $sdkPackages -Platform $platform
& volta run --node 24.20.0 npm pack (Join-Path $PSScriptRoot 'Client/roundtable-scene-sdk') --pack-destination $sdkPackages --silent
if ($LASTEXITCODE -ne 0) { throw "Frontend SDK packaging failed (exit code $LASTEXITCODE)." }
& (Join-Path $PSScriptRoot 'extensions/meeting/build.ps1') -Configuration $Configuration -Destination (Join-Path $publishDir 'extensions/meeting') -SdkPackages $sdkPackages -Platform $platform
$webRoot=Join-Path $publishDir 'wwwroot';New-Item -ItemType Directory -Force $webRoot|Out-Null
Copy-Item (Join-Path $client 'dist\*') $webRoot -Recurse -Force
if(!(Test-Path (Join-Path $webRoot 'index.html'))){throw 'Published frontend index.html is missing.'}
if ($pdb -eq 'no-pdb') {
    Get-ChildItem -LiteralPath $publishDir -File -Recurse -Force -Filter '*.pdb' | Remove-Item -Force
}
Compress-Archive -Path $publishDir -DestinationPath $zipPath -CompressionLevel Optimal
Write-Host "Created archive: $zipPath"
