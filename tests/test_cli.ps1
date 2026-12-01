[CmdletBinding()]
param(
    [string]$ApiUrl = "http://localhost:5000",
    [switch]$NoBuild
)

$ErrorActionPreference = "Stop"

$script:Passed = 0
$script:Failed = 0
$script:NetscopeCommand = $null

function Write-TestResult {
    param(
        [Parameter(Mandatory)]
        [string]$Name,

        [Parameter(Mandatory)]
        [bool]$Success,

        [string]$Details
    )

    if ($Success) {
        $script:Passed++
        Write-Host "[PASS] $Name" -ForegroundColor Green
    }
    else {
        $script:Failed++
        Write-Host "[FAIL] $Name" -ForegroundColor Red

        if (-not [string]::IsNullOrWhiteSpace($Details)) {
            Write-Host "       $Details" -ForegroundColor DarkRed
        }
    }
}

function Invoke-Netscope {
    param(
        [Parameter(Mandatory)]
        [string[]]$Arguments
    )

    $stderrFile = [System.IO.Path]::GetTempFileName()
    $previousErrorActionPreference = $ErrorActionPreference

    try {
        # Windows PowerShell 5.1 can turn native stderr output into PowerShell
        # error records. Keep those records non-terminating so the CLI exit code
        # can still be inspected by the test.
        $ErrorActionPreference = "Continue"

        # Invoke the command exactly as a user does in PowerShell:
        # netscope <arguments>
        # The command may resolve to a .cmd wrapper from PATH.
        $stdoutLines = & $script:NetscopeCommand.Source @Arguments 2> $stderrFile
        $exitCode = $LASTEXITCODE

        $stdout = ($stdoutLines | Out-String).TrimEnd()
        $stderr = if (Test-Path -LiteralPath $stderrFile) {
            [System.IO.File]::ReadAllText($stderrFile).TrimEnd()
        }
        else {
            ""
        }

        $combinedOutput = @($stdout, $stderr) |
            Where-Object { -not [string]::IsNullOrWhiteSpace($_) }

        return [PSCustomObject]@{
            ExitCode = $exitCode
            StdOut   = $stdout
            StdErr   = $stderr
            Output   = ($combinedOutput -join [Environment]::NewLine)
        }
    }
    finally {
        $ErrorActionPreference = $previousErrorActionPreference
        Remove-Item -LiteralPath $stderrFile -Force -ErrorAction SilentlyContinue
    }
}

function Assert-Command {
    param(
        [Parameter(Mandatory)]
        [string]$Name,

        [Parameter(Mandatory)]
        [string[]]$Arguments,

        [Parameter(Mandatory)]
        [int]$ExpectedExitCode,

        [string]$ExpectedText,

        [string]$ExpectedPattern,

        [switch]$ExpectedJson
    )

    try {
        $result = Invoke-Netscope -Arguments $Arguments
        $success = $result.ExitCode -eq $ExpectedExitCode
        $details = "Expected exit code $ExpectedExitCode, received $($result.ExitCode)."

        if ($success -and -not [string]::IsNullOrWhiteSpace($ExpectedText)) {
            $success = $result.Output -match [regex]::Escape($ExpectedText)

            if (-not $success) {
                $details = "Expected output to contain: $ExpectedText`nActual output:`n$($result.Output)"
            }
        }

        if ($success -and -not [string]::IsNullOrWhiteSpace($ExpectedPattern)) {
            $success = $result.Output -match $ExpectedPattern

            if (-not $success) {
                $details = "Expected output to match pattern: $ExpectedPattern`nActual output:`n$($result.Output)"
            }
        }

        if ($success -and $ExpectedJson) {
            try {
                $json = $result.StdOut | ConvertFrom-Json -ErrorAction Stop
                $success = $json.status -eq "healthy"

                if (-not $success) {
                    $details = "JSON response did not contain status='healthy'.`nActual output:`n$($result.StdOut)"
                }
            }
            catch {
                $success = $false
                $details = "Could not parse standard output as JSON: $($_.Exception.Message)`nActual output:`n$($result.StdOut)"
            }
        }

        Write-TestResult -Name $Name -Success $success -Details $details
    }
    catch {
        Write-TestResult -Name $Name -Success $false -Details $_.Exception.Message
    }
}

Write-Host ""
Write-Host "NetScope CLI checks" -ForegroundColor Cyan
Write-Host "API URL: $ApiUrl"
Write-Host ""

# Expected location: <repository-root>/tests/test_cli.ps1.
$repositoryRoot = Split-Path -Parent $PSScriptRoot
$cliProject = Join-Path $repositoryRoot "clients/Cli/NetScope.Cli.csproj"

if (-not (Test-Path -LiteralPath $cliProject -PathType Leaf)) {
    throw "CLI project was not found: $cliProject"
}

if (-not $NoBuild) {
    Write-Host "Building CLI..." -ForegroundColor Cyan
    & dotnet build $cliProject

    if ($LASTEXITCODE -ne 0) {
        throw "CLI build failed with exit code $LASTEXITCODE."
    }
}

# Resolve the same command that the user invokes interactively.
$script:NetscopeCommand = Get-Command netscope -CommandType Application -ErrorAction SilentlyContinue

if ($null -eq $script:NetscopeCommand) {
    throw "Command 'netscope' was not found in PATH. Ensure the directory containing netscope.cmd is in PATH."
}

Write-Host "Using command: $($script:NetscopeCommand.Source)"
Write-Host ""

# Bootstrap and command discovery.
Assert-Command `
    -Name "Version command" `
    -Arguments @("--version") `
    -ExpectedExitCode 0 `
    -ExpectedPattern '^\s*\d+\.\d+\.\d+'

Assert-Command `
    -Name "Root help" `
    -Arguments @("--help") `
    -ExpectedExitCode 0 `
    -ExpectedText "system"

Assert-Command `
    -Name "System help" `
    -Arguments @("system", "--help") `
    -ExpectedExitCode 0 `
    -ExpectedText "health"

Assert-Command `
    -Name "Health command help" `
    -Arguments @("system", "health", "--help") `
    -ExpectedExitCode 0 `
    -ExpectedText "--api-url"

# Configuration validation.
Assert-Command `
    -Name "Unsupported output format is rejected" `
    -Arguments @("system", "health", "--api-url", $ApiUrl, "--output", "xml") `
    -ExpectedExitCode 2

# API availability and output formats.
Assert-Command `
    -Name "Health check succeeds" `
    -Arguments @("system", "health", "--api-url", $ApiUrl, "--output", "table") `
    -ExpectedExitCode 0 `
    -ExpectedText "API is healthy"

Assert-Command `
    -Name "Health check returns JSON" `
    -Arguments @("system", "health", "--api-url", $ApiUrl, "--output", "json") `
    -ExpectedExitCode 0 `
    -ExpectedJson

Assert-Command `
    -Name "Unavailable API returns exit code 7" `
    -Arguments @("system", "health", "--api-url", "http://127.0.0.1:1", "--output", "table") `
    -ExpectedExitCode 7

Write-Host ""
Write-Host "----------------------------------------"
Write-Host "Passed: $script:Passed" -ForegroundColor Green
Write-Host "Failed: $script:Failed" -ForegroundColor $(if ($script:Failed -eq 0) { "Green" } else { "Red" })
Write-Host "----------------------------------------"

if ($script:Failed -gt 0) {
    exit 1
}

exit 0
