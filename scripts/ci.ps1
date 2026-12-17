<#
.SYNOPSIS
  Local CI for Partner OS: golden-set validator, build (analyzer warnings are errors), unit and
  architecture tests, the golden eval suite (ADR-0007), then database integration tests.
  Exits non-zero on the first failure.

.DESCRIPTION
  Integration tests use Testcontainers (pgvector/pgvector:pg17), as in GitHub Actions. On this Windows
  laptop Docker runs inside WSL and is not reachable from Windows (see STATUS.md), so when .env exists
  and no PARTNEROS_TEST_DB / DOCKER_HOST is set, the tests use a throwaway database on the demo server
  (127.0.0.1:5433) that they create and drop themselves. The work instance (5434) is never used.

.PARAMETER SkipIntegration
  Skip the database tests (for example when WSL is not running).

.EXAMPLE
  powershell -File scripts/ci.ps1
#>
param([switch]$SkipIntegration)

$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$integrationProject = 'tests/PartnerOs.IntegrationTests'
$fallbackSet = $false
$exitCode = 0

function Invoke-Step([string]$Name, [scriptblock]$Command) {
    Write-Host "==> $Name" -ForegroundColor Cyan
    & $Command
    if ($LASTEXITCODE -ne 0) { throw "$Name failed (exit code $LASTEXITCODE)" }
}

function Set-DemoServerFallback {
    # Reads only DEMO_DB_PASSWORD from .env; the value is never printed.
    $line = Get-Content (Join-Path $root '.env') | Where-Object { $_ -match '^DEMO_DB_PASSWORD=' } | Select-Object -First 1
    if (-not $line) { throw 'DEMO_DB_PASSWORD is missing from .env' }
    $password = $line.Substring('DEMO_DB_PASSWORD='.Length)
    $env:PARTNEROS_TEST_DB = "Host=127.0.0.1;Port=5433;Username=partneros;Password=$password"
    Write-Host '    Docker is not reachable from Windows: using a throwaway database on the demo server.'
}

function Use-Node {
    # On a dev machine Node may come from fnm (web/.node-version); on the runner setup-node puts it on PATH.
    if (-not (Get-Command fnm -ErrorAction SilentlyContinue)) {
        if (Get-Command npm -ErrorAction SilentlyContinue) { return }
        throw 'npm is not on PATH (install the Node version in web/.node-version, or fnm)'
    }
    fnm env --shell powershell | Out-String | Invoke-Expression
    fnm use --install-if-missing (Get-Content (Join-Path $root 'web/.node-version')).Trim() | Out-Null
}

Push-Location $root
try {
    Invoke-Step 'Golden-set validator' { python -I eval/tools/validate_s1.py }
    Invoke-Step 'Restore local tools' { dotnet tool restore }
    Invoke-Step 'Build (warnings as errors)' { dotnet build PartnerOs.slnx -c Release }

    $unitProjects = Get-ChildItem tests -Directory | Where-Object { $_.Name -like '*.Tests' } | Sort-Object Name
    foreach ($project in $unitProjects) {
        Invoke-Step "Tests: $($project.Name)" { dotnet test --project "tests/$($project.Name)" -c Release --no-build }
    }

    # Fails the build when an enforced gate drops below its pass line; the summary goes to eval/runs/.
    Invoke-Step 'Eval: golden suite s1' { dotnet run --project tools/PartnerOs.Eval -c Release --no-build -- s1 --model fake-classifier-v1 --embedding-model fake-hashing-v1 }

    # The review queue web app (ADR-0019): lint with the size rules, typecheck, tests, production build.
    Use-Node
    Push-Location (Join-Path $root 'web')
    try {
        Invoke-Step 'Web: npm ci' { npm ci --no-fund --no-audit }
        Invoke-Step 'Web: lint' { npm run lint }
        Invoke-Step 'Web: typecheck' { npm run typecheck }
        Invoke-Step 'Web: tests' { npm test }
        Invoke-Step 'Web: build' { npm run build }
    }
    finally { Pop-Location }

    if ($SkipIntegration) {
        Write-Host '==> Integration tests skipped (-SkipIntegration)' -ForegroundColor Yellow
    }
    else {
        $onWindows = $env:OS -eq 'Windows_NT'
        if ($onWindows -and -not $env:PARTNEROS_TEST_DB -and -not $env:DOCKER_HOST -and (Test-Path (Join-Path $root '.env'))) {
            Set-DemoServerFallback
            $fallbackSet = $true
        }
        Invoke-Step 'Integration tests (Postgres)' { dotnet test --project $integrationProject -c Release --no-build }
    }

    Write-Host 'CI passed.' -ForegroundColor Green
}
catch {
    Write-Host "CI FAILED: $($_.Exception.Message)" -ForegroundColor Red
    $exitCode = 1
}
finally {
    if ($fallbackSet) { Remove-Item Env:PARTNEROS_TEST_DB -ErrorAction SilentlyContinue }
    Pop-Location
}
exit $exitCode
