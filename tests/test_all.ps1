[CmdletBinding()]
param(
    [switch]$SkipLive,
    [switch]$IncludeApiSmoke,
    [string]$Configuration = "Release"
)

$ErrorActionPreference = "Stop"

[Console]::OutputEncoding = [System.Text.UTF8Encoding]::new($false)
$OutputEncoding = [System.Text.UTF8Encoding]::new($false)
$env:NO_PROXY = "127.0.0.1,localhost"

$scriptDir = if ($PSScriptRoot) { $PSScriptRoot } else { Split-Path -Parent $MyInvocation.MyCommand.Path }
$repoRoot = Split-Path -Parent $scriptDir

$results = [System.Collections.Generic.List[PSCustomObject]]::new()

function Invoke-Stage {
    param(
        [Parameter(Mandatory)][string]$Name,
        [Parameter(Mandatory)][scriptblock]$Action,
        [switch]$Skip,
        [string]$SkipReason = ""
    )

    Write-Host ""
    Write-Host "=== $Name ===" -ForegroundColor Cyan

    if ($Skip) {
        Write-Host "[SKIP] $Name ($SkipReason)" -ForegroundColor Yellow
        $results.Add([PSCustomObject]@{
            Stage    = $Name
            Status   = "SKIP"
            Duration = "0.0s"
            Details  = $SkipReason
        })
        return
    }

    $sw = [System.Diagnostics.Stopwatch]::StartNew()
    try {
        Push-Location $repoRoot
        & $Action
        $sw.Stop()
        $dur = "{0:N1}s" -f $sw.Elapsed.TotalSeconds
        Write-Host "[PASS] $Name ($dur)" -ForegroundColor Green
        $results.Add([PSCustomObject]@{
            Stage    = $Name
            Status   = "PASS"
            Duration = $dur
            Details  = ""
        })
    }
    catch {
        $sw.Stop()
        $dur = "{0:N1}s" -f $sw.Elapsed.TotalSeconds
        Write-Host "[FAIL] $Name ($dur): $($_.Exception.Message)" -ForegroundColor Red
        $results.Add([PSCustomObject]@{
            Stage    = $Name
            Status   = "FAIL"
            Duration = $dur
            Details  = $_.Exception.Message
        })
    }
    finally {
        Pop-Location
    }
}

function Assert-LastExitCode {
    param([string]$Context)
    if ($LASTEXITCODE -ne 0) {
        throw "$Context failed with exit code $LASTEXITCODE."
    }
}

# 1. Build solution
Invoke-Stage -Name "1. Build CourseProject.slnx ($Configuration)" -Action {
    dotnet build CourseProject.slnx -c $Configuration -p:AnalysisLevel=latest-recommended --nologo
    Assert-LastExitCode "dotnet build"
}

# 2. Test solution
Invoke-Stage -Name "2. Test CourseProject.slnx ($Configuration)" -Action {
    dotnet test CourseProject.slnx -c $Configuration --no-build --nologo -v minimal
    Assert-LastExitCode "dotnet test CourseProject.slnx"
}

# 3. Test NetScope.Cli.Tests
Invoke-Stage -Name "3. Test NetScope.Cli.Tests ($Configuration)" -Action {
    dotnet test tests/NetScope.Cli.Tests/NetScope.Cli.Tests.csproj -c $Configuration --no-build --nologo -v minimal
    Assert-LastExitCode "dotnet test NetScope.Cli.Tests"
}

# 4. Test NetScope.Bot.Tests
Invoke-Stage -Name "4. Test NetScope.Bot.Tests ($Configuration)" -Action {
    dotnet test tests/NetScope.Bot.Tests/NetScope.Bot.Tests.csproj -c $Configuration --no-build --nologo -v minimal
    Assert-LastExitCode "dotnet test NetScope.Bot.Tests"
}

# 5. Desktop tests and build
Invoke-Stage -Name "5. Desktop (npm test & npm run build)" -Action {
    Push-Location (Join-Path $repoRoot "clients/Desktop")
    try {
        npm test
        Assert-LastExitCode "npm test"
        npm run build
        Assert-LastExitCode "npm run build"
    }
    finally {
        Pop-Location
    }
}

# 6. OpenAPI contract drift check
Invoke-Stage -Name "6. OpenAPI Contract Drift Check (CLI, Bot, Desktop)" -Action {
    powershell -NoProfile -ExecutionPolicy Bypass -File clients/Cli/Api/Contracts/Generate-ApiModels.ps1 -OpenApiFile swagger.json -Check
    Assert-LastExitCode "CLI OpenAPI check"
    powershell -NoProfile -ExecutionPolicy Bypass -File clients/Bot/Api/Contracts/Generate-ApiModels.ps1 -OpenApiFile swagger.json -Check
    Assert-LastExitCode "Bot OpenAPI check"
    Push-Location (Join-Path $repoRoot "clients/Desktop")
    try {
        npm run api:check
        Assert-LastExitCode "Desktop OpenAPI check"
    }
    finally {
        Pop-Location
    }
}

# 7. CLI smoke checks
Invoke-Stage -Name "7. CLI Smoke Checks (test_cli.ps1)" -Action {
    $cliArgs = @("-NoProfile", "-ExecutionPolicy", "Bypass", "-File", (Join-Path $scriptDir "test_cli.ps1"))
    if ($SkipLive) {
        $cliArgs += "-SkipLive"
    }
    powershell @cliArgs
    Assert-LastExitCode "test_cli.ps1"
}

# 8. HTTP API smoke checks
Invoke-Stage -Name "8. HTTP API Smoke Checks (test_api_smoke.ps1)" -Skip:(-not $IncludeApiSmoke) -SkipReason "Use -IncludeApiSmoke to run against live Backend." -Action {
    powershell -NoProfile -ExecutionPolicy Bypass -File (Join-Path $scriptDir "test_api_smoke.ps1")
    Assert-LastExitCode "test_api_smoke.ps1"
}

Write-Host ""
Write-Host "========================================" -ForegroundColor Cyan
Write-Host "           TEST SUITE SUMMARY" -ForegroundColor Cyan
Write-Host "========================================" -ForegroundColor Cyan
$results | Format-Table -AutoSize

$failedCount = @($results | Where-Object { $_.Status -eq "FAIL" }).Count
$passedCount = @($results | Where-Object { $_.Status -eq "PASS" }).Count
$skippedCount = @($results | Where-Object { $_.Status -eq "SKIP" }).Count

Write-Host "Passed: $passedCount | Failed: $failedCount | Skipped: $skippedCount" -ForegroundColor $(if ($failedCount -eq 0) { "Green" } else { "Red" })

if ($failedCount -gt 0) {
    exit 1
}

exit 0
