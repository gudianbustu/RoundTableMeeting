$ErrorActionPreference = 'Stop'

$clientProject = Join-Path $PSScriptRoot 'Client'
if (-not (Test-Path -LiteralPath (Join-Path $clientProject 'package.json'))) {
    throw "Client project was not found: $clientProject"
}

Set-Location -LiteralPath $clientProject
& pnpm --filter roundtablemeeting dev @args
exit $LASTEXITCODE
