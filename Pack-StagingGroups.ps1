[CmdletBinding()]
param(
    [string] $OutputDirectory = (Join-Path $PSScriptRoot 'artifacts/nuget')
)

$ErrorActionPreference = 'Stop'
$OutputDirectory = $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($OutputDirectory)
$projectDirectory = Join-Path $PSScriptRoot 'src/XperienceCommunity.StagingGroups'

Push-Location -LiteralPath (Join-Path $projectDirectory 'Client')
try {
    npm ci --prefer-offline --no-audit --no-fund
    if ($LASTEXITCODE -ne 0) { throw 'Restoring the admin client dependencies failed.' }

    npm run build
    if ($LASTEXITCODE -ne 0) { throw 'Building the admin client failed.' }
} finally {
    Pop-Location
}

dotnet pack (Join-Path $projectDirectory 'XperienceCommunity.StagingGroups.csproj') --configuration Release --output $OutputDirectory
if ($LASTEXITCODE -ne 0) { throw 'Packing Staging Groups failed.' }
