$ErrorActionPreference = 'Stop'
$toolManifest = Join-Path $PSScriptRoot '.config\dotnet-tools.json'
$testResultsDirectory = Join-Path '.\TestResults' `
    ("coverage-" + [guid]::NewGuid().ToString('N'))

Push-Location $PSScriptRoot
try {
    dotnet tool restore --tool-manifest $toolManifest
    if ($LASTEXITCODE -ne 0) {
        throw 'Failed to restore the local .NET tools.'
    }

    dotnet test .\MatchArena.Tests\MatchArena.Tests.csproj `
        --collect:"XPlat Code Coverage" `
        --results-directory $testResultsDirectory
    if ($LASTEXITCODE -ne 0) {
        throw 'Tests failed; coverage report was not generated.'
    }

    dotnet tool run reportgenerator -- `
        "-reports:$testResultsDirectory\**\coverage.cobertura.xml" `
        "-targetdir:CoverageReport" `
        "-reporttypes:Html" `
        "-assemblyfilters:+MatchArena" `
        "-classfilters:-MatchArena.Tests.*"
    if ($LASTEXITCODE -ne 0) {
        throw 'Failed to generate the coverage report.'
    }

    dotnet tool run reportgenerator -- `
        "-reports:$testResultsDirectory\**\coverage.cobertura.xml" `
        "-targetdir:CoverageReport\CoreLogic" `
        "-reporttypes:Html" `
        "-classfilters:+MatchArena.Services.*;+MatchArena.Strategies.*" `
        "-title:MatchArena Core Logic Coverage (Services and Strategies)"
    if ($LASTEXITCODE -ne 0) {
        throw 'Failed to generate the core logic coverage report.'
    }

    Write-Host "Coverage report: $(Join-Path $PSScriptRoot 'CoverageReport\index.html')"
    Write-Host "Core logic report: $(Join-Path $PSScriptRoot 'CoverageReport\CoreLogic\index.html')"
}
finally {
    Pop-Location
}
