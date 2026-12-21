[CmdletBinding()]
param(
    [string]$ApiUrl = "http://localhost:5000",
    [switch]$NoBuild,
    [switch]$SkipLive
)

$ErrorActionPreference = "Stop"

[Console]::OutputEncoding = [System.Text.UTF8Encoding]::new($false)
$OutputEncoding = [System.Text.UTF8Encoding]::new($false)

$script:Passed = 0
$script:Failed = 0
$script:Skipped = 0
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

function Write-TestSkipped {
    param(
        [Parameter(Mandatory)]
        [string]$Name,

        [string]$Reason
    )

    $script:Skipped++
    Write-Host "[SKIP] $Name" -ForegroundColor Yellow

    if (-not [string]::IsNullOrWhiteSpace($Reason)) {
        Write-Host "       $Reason" -ForegroundColor DarkYellow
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
        $details = "Expected exit code $ExpectedExitCode, received $($result.ExitCode).`nOutput:`n$($result.Output)"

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

function Import-DotEnv {
    param(
        [Parameter(Mandatory)]
        [string]$Path
    )

    $values = @{}

    if (-not (Test-Path -LiteralPath $Path -PathType Leaf)) {
        return $values
    }

    foreach ($rawLine in [System.IO.File]::ReadAllLines($Path)) {
        $line = $rawLine.Trim()

        if ([string]::IsNullOrWhiteSpace($line) -or $line.StartsWith("#")) {
            continue
        }

        $separatorIndex = $line.IndexOf("=")
        if ($separatorIndex -le 0) {
            continue
        }

        $key = $line.Substring(0, $separatorIndex).Trim()
        $value = $line.Substring($separatorIndex + 1).Trim()

        if (($value.StartsWith('"') -and $value.EndsWith('"')) -or
            ($value.StartsWith("'") -and $value.EndsWith("'"))) {
            if ($value.Length -ge 2) {
                $value = $value.Substring(1, $value.Length - 2)
            }
        }

        $values[$key] = $value
    }

    return $values
}

# Expected location: <repository-root>/tests/test_cli.ps1.
$repositoryRoot = Split-Path -Parent $PSScriptRoot
$cliProject = Join-Path $repositoryRoot "clients/Cli/NetScope.Cli.csproj"
$dotEnvPath = Join-Path $repositoryRoot ".env"
$dotEnvConfig = Import-DotEnv -Path $dotEnvPath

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

Assert-Command `
    -Name "Analyses compare command help" `
    -Arguments @("analyses", "compare", "--help") `
    -ExpectedExitCode 0 `
    -ExpectedText "--base-commit"

Assert-Command `
    -Name "Analyses compare without parameters returns exit code 2" `
    -Arguments @("analyses", "compare", "1") `
    -ExpectedExitCode 2

# Configuration validation.
Assert-Command `
    -Name "Unsupported output format is rejected" `
    -Arguments @("system", "health", "--api-url", $ApiUrl, "--output", "xml") `
    -ExpectedExitCode 2

# API availability and output formats.
if ($SkipLive) {
    Write-TestSkipped -Name "Health check succeeds" -Reason "Skipped due to -SkipLive."
    Write-TestSkipped -Name "Health check returns JSON" -Reason "Skipped due to -SkipLive."
}
else {
    Assert-Command `
        -Name "Health check succeeds" `
        -Arguments @("system", "health", "--api-url", $ApiUrl, "--output", "table") `
        -ExpectedExitCode 0 `
        -ExpectedText "API работает штатно"

    Assert-Command `
        -Name "Health check returns JSON" `
        -Arguments @("system", "health", "--api-url", $ApiUrl, "--output", "json") `
        -ExpectedExitCode 0 `
        -ExpectedJson
}

Assert-Command `
    -Name "Unavailable API returns exit code 7" `
    -Arguments @("system", "health", "--api-url", "http://127.0.0.1:1", "--output", "table") `
    -ExpectedExitCode 7

# Build freshness: direct DLL vs PATH wrapper.
$cliDll = Join-Path $repositoryRoot "clients/Cli/bin/Debug/net10.0/NetScope.Cli.dll"
if (Test-Path -LiteralPath $cliDll -PathType Leaf) {
    $dllOutput = & dotnet $cliDll auth login --help 2>&1
    $dllSuccess = ($LASTEXITCODE -eq 0) -and (($dllOutput | Out-String) -match "--password-stdin")
    Write-TestResult -Name "Fresh DLL resolves auth login ($cliDll)" -Success $dllSuccess -Details "ExitCode: $LASTEXITCODE"
}
else {
    Write-TestResult -Name "Fresh DLL exists ($cliDll)" -Success $false -Details "File not found."
}

Assert-Command `
    -Name "PATH wrapper resolves auth login ($($script:NetscopeCommand.Source))" `
    -Arguments @("auth", "login", "--help") `
    -ExpectedExitCode 0 `
    -ExpectedText "--password-stdin"

# Auth help checks.
Assert-Command -Name "Auth help" -Arguments @("auth", "--help") -ExpectedExitCode 0 -ExpectedText "login"
Assert-Command -Name "Auth register help" -Arguments @("auth", "register", "--help") -ExpectedExitCode 0 -ExpectedText "--password-stdin"
Assert-Command -Name "Auth login help" -Arguments @("auth", "login", "--help") -ExpectedExitCode 0 -ExpectedText "--password-stdin"
Assert-Command -Name "Auth logout help" -Arguments @("auth", "logout", "--help") -ExpectedExitCode 0 -ExpectedText "--api-url"
Assert-Command -Name "Auth status help" -Arguments @("auth", "status", "--help") -ExpectedExitCode 0 -ExpectedText "--api-url"
Assert-Command -Name "Auth me help" -Arguments @("auth", "me", "--help") -ExpectedExitCode 0 -ExpectedText "--output"
Assert-Command -Name "Auth username update help" -Arguments @("auth", "username", "update", "--help") -ExpectedExitCode 0 -ExpectedText "<USERNAME>"
Assert-Command -Name "Auth password change help" -Arguments @("auth", "password", "change", "--help") -ExpectedExitCode 0 -ExpectedText "--password-stdin"

# GitHub help checks.
Assert-Command -Name "GitHub help" -Arguments @("github", "--help") -ExpectedExitCode 0 -ExpectedText "status"
Assert-Command -Name "GitHub help lists connect" -Arguments @("github", "--help") -ExpectedExitCode 0 -ExpectedText "connect"
Assert-Command -Name "GitHub help lists disconnect" -Arguments @("github", "--help") -ExpectedExitCode 0 -ExpectedText "disconnect"
Assert-Command -Name "GitHub status help" -Arguments @("github", "status", "--help") -ExpectedExitCode 0 -ExpectedText "--output"
Assert-Command -Name "GitHub connect help" -Arguments @("github", "connect", "--help") -ExpectedExitCode 0 -ExpectedText "https://github.com/settings/personal-access-tokens/new"
Assert-Command -Name "GitHub connect help mentions Resource owner" -Arguments @("github", "connect", "--help") -ExpectedExitCode 0 -ExpectedText "Resource owner"
Assert-Command -Name "GitHub connect help mentions Only select repositories" -Arguments @("github", "connect", "--help") -ExpectedExitCode 0 -ExpectedText "Only select repositories"
Assert-Command -Name "GitHub connect help mentions Contents (Read-only)" -Arguments @("github", "connect", "--help") -ExpectedExitCode 0 -ExpectedText "Contents (Read-only)"
Assert-Command -Name "GitHub connect help mentions Metadata (Read-only)" -Arguments @("github", "connect", "--help") -ExpectedExitCode 0 -ExpectedText "Metadata (Read-only)"
Assert-Command -Name "GitHub disconnect help" -Arguments @("github", "disconnect", "--help") -ExpectedExitCode 0 -ExpectedText "--yes"

# Bot help checks.
Assert-Command -Name "Bot help lists link" -Arguments @("bot", "--help") -ExpectedExitCode 0 -ExpectedText "link"
Assert-Command -Name "Bot help lists status" -Arguments @("bot", "--help") -ExpectedExitCode 0 -ExpectedText "status"
Assert-Command -Name "Bot help lists notifications" -Arguments @("bot", "--help") -ExpectedExitCode 0 -ExpectedText "notifications"
Assert-Command -Name "Bot help lists unlink" -Arguments @("bot", "--help") -ExpectedExitCode 0 -ExpectedText "unlink"
Assert-Command -Name "Bot link help" -Arguments @("bot", "link", "--help") -ExpectedExitCode 0 -ExpectedText "--output"
Assert-Command -Name "Bot status help" -Arguments @("bot", "status", "--help") -ExpectedExitCode 0 -ExpectedText "--output"
Assert-Command -Name "Bot notifications help lists enable" -Arguments @("bot", "notifications", "--help") -ExpectedExitCode 0 -ExpectedText "enable"
Assert-Command -Name "Bot notifications help lists disable" -Arguments @("bot", "notifications", "--help") -ExpectedExitCode 0 -ExpectedText "disable"
Assert-Command -Name "Bot notifications enable help" -Arguments @("bot", "notifications", "enable", "--help") -ExpectedExitCode 0 -ExpectedText "--output"
Assert-Command -Name "Bot notifications disable help" -Arguments @("bot", "notifications", "disable", "--help") -ExpectedExitCode 0 -ExpectedText "--output"
Assert-Command -Name "Bot unlink help" -Arguments @("bot", "unlink", "--help") -ExpectedExitCode 0 -ExpectedText "--yes"

# Projects help checks.
Assert-Command -Name "Projects help" -Arguments @("projects", "--help") -ExpectedExitCode 0 -ExpectedText "list"
Assert-Command -Name "Projects list help" -Arguments @("projects", "list", "--help") -ExpectedExitCode 0 -ExpectedText "--output"
Assert-Command -Name "Projects get help" -Arguments @("projects", "get", "--help") -ExpectedExitCode 0 -ExpectedText "<PROJECT_SELECTOR>"
Assert-Command -Name "Projects create help" -Arguments @("projects", "create", "--help") -ExpectedExitCode 0 -ExpectedText "--repo-url"
Assert-Command -Name "Projects update help" -Arguments @("projects", "update", "--help") -ExpectedExitCode 0 -ExpectedText "--repo-url"
Assert-Command -Name "Projects delete help" -Arguments @("projects", "delete", "--help") -ExpectedExitCode 0 -ExpectedText "--yes"
Assert-Command -Name "Projects sync help" -Arguments @("projects", "sync", "--help") -ExpectedExitCode 0 -ExpectedText "<PROJECT_SELECTOR>"

# Commits help checks.
Assert-Command -Name "Commits help" -Arguments @("commits", "--help") -ExpectedExitCode 0 -ExpectedText "list"
Assert-Command -Name "Commits list help" -Arguments @("commits", "list", "--help") -ExpectedExitCode 0 -ExpectedText "--page-size"
Assert-Command -Name "Commits get help (project selector)" -Arguments @("commits", "get", "--help") -ExpectedExitCode 0 -ExpectedText "<PROJECT_SELECTOR>"
Assert-Command -Name "Commits get help (commit selector)" -Arguments @("commits", "get", "--help") -ExpectedExitCode 0 -ExpectedText "<COMMIT_SELECTOR>"
Assert-Command -Name "Commits create help" -Arguments @("commits", "create", "--help") -ExpectedExitCode 0 -ExpectedText "--url"

# Analyses help checks.
Assert-Command -Name "Analyses help" -Arguments @("analyses", "--help") -ExpectedExitCode 0 -ExpectedText "run"
Assert-Command -Name "Analyses run help" -Arguments @("analyses", "run", "--help") -ExpectedExitCode 0 -ExpectedText "--commit"
Assert-Command -Name "Analyses list help" -Arguments @("analyses", "list", "--help") -ExpectedExitCode 0 -ExpectedText "--commit"
Assert-Command -Name "Analyses get help" -Arguments @("analyses", "get", "--help") -ExpectedExitCode 0 -ExpectedText "--commit"
Assert-Command -Name "Analyses latest help" -Arguments @("analyses", "latest", "--help") -ExpectedExitCode 0 -ExpectedText "<PROJECT_SELECTOR>"
Assert-Command -Name "Analyses get-by-id help" -Arguments @("analyses", "get-by-id", "--help") -ExpectedExitCode 0 -ExpectedText "<ANALYSIS_ID>"
Assert-Command -Name "Analyses results help" -Arguments @("analyses", "results", "--help") -ExpectedExitCode 0 -ExpectedText "query"
Assert-Command -Name "Analyses results get help" -Arguments @("analyses", "results", "get", "--help") -ExpectedExitCode 0 -ExpectedText "<RESULT_ID>"
Assert-Command -Name "Analyses results query help" -Arguments @("analyses", "results", "query", "--help") -ExpectedExitCode 0 -ExpectedText "--severity"
Assert-Command -Name "Projects rules help" -Arguments @("projects", "rules", "--help") -ExpectedExitCode 0 -ExpectedText "enable"
Assert-Command -Name "Projects rules list help" -Arguments @("projects", "rules", "list", "--help") -ExpectedExitCode 0 -ExpectedText "<PROJECT_SELECTOR>"
Assert-Command -Name "Projects rules get help" -Arguments @("projects", "rules", "get", "--help") -ExpectedExitCode 0 -ExpectedText "<RULE_ID>"
Assert-Command -Name "Projects rules enable help" -Arguments @("projects", "rules", "enable", "--help") -ExpectedExitCode 0 -ExpectedText "<RULE_ID>"
Assert-Command -Name "Projects rules disable help" -Arguments @("projects", "rules", "disable", "--help") -ExpectedExitCode 0 -ExpectedText "<RULE_ID>"
Assert-Command -Name "Rules help" -Arguments @("rules", "--help") -ExpectedExitCode 0 -ExpectedText "get"
Assert-Command -Name "Rules get help" -Arguments @("rules", "get", "--help") -ExpectedExitCode 0 -ExpectedText "<RULE_ID>"

# Local validation checks for new commands (exit code 2)
Assert-Command -Name "Rules get rejects RuleId <= 0" -Arguments @("rules", "get", "0", "--api-url", $ApiUrl) -ExpectedExitCode 2 -ExpectedText "ID правила должен быть положительным целым числом."
Assert-Command -Name "Projects rules get rejects RuleId <= 0" -Arguments @("projects", "rules", "get", "1", "0", "--api-url", $ApiUrl) -ExpectedExitCode 2 -ExpectedText "ID правила должен быть положительным целым числом."
Assert-Command -Name "Projects rules enable rejects RuleId <= 0" -Arguments @("projects", "rules", "enable", "1", "0", "--api-url", $ApiUrl) -ExpectedExitCode 2 -ExpectedText "ID правила должен быть положительным целым числом."
Assert-Command -Name "Projects rules disable rejects RuleId <= 0" -Arguments @("projects", "rules", "disable", "1", "0", "--api-url", $ApiUrl) -ExpectedExitCode 2 -ExpectedText "ID правила должен быть положительным целым числом."
Assert-Command -Name "Analyses results get rejects ResultId <= 0" -Arguments @("analyses", "results", "get", "0", "--api-url", $ApiUrl) -ExpectedExitCode 2
Assert-Command -Name "Analyses results query rejects AnalysisId <= 0" -Arguments @("analyses", "results", "query", "0", "--api-url", $ApiUrl) -ExpectedExitCode 2
Assert-Command -Name "Analyses results query rejects unknown Severity" -Arguments @("analyses", "results", "query", "1", "--severity", "UnknownValue", "--api-url", $ApiUrl) -ExpectedExitCode 2 -ExpectedText "Значение --severity должно быть одним из: Info, Warning, Error, Critical."
Assert-Command -Name "Analyses results query rejects numeric Severity 999" -Arguments @("analyses", "results", "query", "1", "--severity", "999", "--api-url", $ApiUrl) -ExpectedExitCode 2 -ExpectedText "Значение --severity должно быть одним из: Info, Warning, Error, Critical."
Assert-Command -Name "Projects list rejects Page <= 0" -Arguments @("projects", "list", "--page", "0", "--api-url", $ApiUrl) -ExpectedExitCode 2 -ExpectedText "Номер страницы должен быть больше или равен 1."
Assert-Command -Name "Projects list rejects PageSize <= 0" -Arguments @("projects", "list", "--page-size", "0", "--api-url", $ApiUrl) -ExpectedExitCode 2 -ExpectedText "Размер страницы должен быть больше или равен 1."
Assert-Command -Name "Admin projects list rejects Page <= 0" -Arguments @("admin", "projects", "list", "--page", "0", "--api-url", $ApiUrl) -ExpectedExitCode 2 -ExpectedText "Номер страницы должен быть больше или равен 1."
Assert-Command -Name "Admin projects list rejects PageSize <= 0" -Arguments @("admin", "projects", "list", "--page-size", "0", "--api-url", $ApiUrl) -ExpectedExitCode 2 -ExpectedText "Размер страницы должен быть больше или равен 1."
$analysesCommitRemoved = Invoke-Netscope -Arguments @("analyses", "commit", "--help")
Write-TestResult -Name "Analyses commit branch removed" -Success ($analysesCommitRemoved.ExitCode -ne 0) -Details "ExitCode: $($analysesCommitRemoved.ExitCode)"

# Admin help checks.
Assert-Command -Name "Admin help" -Arguments @("admin", "--help") -ExpectedExitCode 0 -ExpectedText "users"
Assert-Command -Name "Admin users help" -Arguments @("admin", "users", "--help") -ExpectedExitCode 0 -ExpectedText "list"
Assert-Command -Name "Admin users list help" -Arguments @("admin", "users", "list", "--help") -ExpectedExitCode 0 -ExpectedText "--page-size"
Assert-Command -Name "Admin users role help" -Arguments @("admin", "users", "role", "--help") -ExpectedExitCode 0 -ExpectedText "set"
Assert-Command -Name "Admin users role set help" -Arguments @("admin", "users", "role", "set", "--help") -ExpectedExitCode 0 -ExpectedText "--role-id"
Assert-Command -Name "Admin projects help" -Arguments @("admin", "projects", "--help") -ExpectedExitCode 0 -ExpectedText "list"
Assert-Command -Name "Admin projects list help" -Arguments @("admin", "projects", "list", "--help") -ExpectedExitCode 0 -ExpectedText "--owner"

# GitHub unavailable API check (if authenticated or unauthenticated, should not succeed).
$ghUnavail = Invoke-Netscope -Arguments @("github", "status", "--api-url", "http://127.0.0.1:1")
Write-TestResult -Name "GitHub status unavailable API fails safely" -Success ($ghUnavail.ExitCode -ne 0) -Details "ExitCode: $($ghUnavail.ExitCode)"

# Bot unavailable API check (if authenticated or unauthenticated, should not succeed).
$botUnavail = Invoke-Netscope -Arguments @("bot", "status", "--api-url", "http://127.0.0.1:1")
Write-TestResult -Name "Bot status unavailable API fails safely" -Success ($botUnavail.ExitCode -ne 0) -Details "ExitCode: $($botUnavail.ExitCode)"

# Authentication integration checks (from .env).
$adminUser = $dotEnvConfig["API_ADMIN_USERNAME"]
$adminPass = $dotEnvConfig["API_ADMIN_PASSWORD"]
$gitHubPat = $dotEnvConfig["GITHUB_TEST_PAT"]

# Stage 5 commands --help and argument validation (offline)
Assert-Command -Name "Dashboard help" -Arguments @("dashboard", "--help") -ExpectedExitCode 0
Assert-Command -Name "Analyses list-all help" -Arguments @("analyses", "list-all", "--help") -ExpectedExitCode 0
Assert-Command -Name "Analyses delete help" -Arguments @("analyses", "delete", "--help") -ExpectedExitCode 0
Assert-Command -Name "Analyses delete-by-id help" -Arguments @("analyses", "delete-by-id", "--help") -ExpectedExitCode 0
Assert-Command -Name "Analyses clear-failed help" -Arguments @("analyses", "clear-failed", "--help") -ExpectedExitCode 0
Assert-Command -Name "Analyses export help" -Arguments @("analyses", "export", "--help") -ExpectedExitCode 0

if ($SkipLive) {
    Write-TestSkipped -Name "Live API integration checks" -Reason "Skipped due to -SkipLive."
}
else {
    $healthCheck = Invoke-Netscope -Arguments @("system", "health", "--api-url", $ApiUrl, "--output", "json")
    $apiAvailable = $healthCheck.ExitCode -eq 0
    $authSucceeded = $false

    if (-not $apiAvailable) {
    Write-TestSkipped -Name "Authentication integration checks" -Reason "API is not available at $ApiUrl."
    Write-TestSkipped -Name "GitHub read-only integration checks" -Reason "API is not available at $ApiUrl."
}
elseif ([string]::IsNullOrWhiteSpace($adminUser) -or [string]::IsNullOrWhiteSpace($adminPass)) {
    Write-TestSkipped -Name "Authentication integration checks" -Reason "API_ADMIN_USERNAME or API_ADMIN_PASSWORD is not set in .env."
    Write-TestSkipped -Name "GitHub read-only integration checks" -Reason "Authentication credentials are not configured."
}
else {
    $prevPref = $ErrorActionPreference
    $ErrorActionPreference = "Continue"
    try {
        $loginOut = $adminPass | & $script:NetscopeCommand.Source auth login $adminUser --password-stdin --api-url $ApiUrl 2>&1
        $loginExit = $LASTEXITCODE
    }
    finally {
        $ErrorActionPreference = $prevPref
    }
    $loginText = ($loginOut | Out-String)
    $sanitizedLoginText = if ([string]::IsNullOrWhiteSpace($adminPass)) { $loginText } else { $loginText.Replace($adminPass, "***") }
    $authSucceeded = ($loginExit -eq 0) -and (-not $loginText.Contains($adminPass))
    Write-TestResult -Name "Auth login with --password-stdin" -Success $authSucceeded -Details "ExitCode: $loginExit`n$($sanitizedLoginText.Trim())"

    $prevPref = $ErrorActionPreference
    $ErrorActionPreference = "Continue"
    try {
        $badLoginOut = "invalid-password-marker" | & $script:NetscopeCommand.Source auth login $adminUser --password-stdin --api-url $ApiUrl 2>&1
        $badLoginExit = $LASTEXITCODE
    }
    finally {
        $ErrorActionPreference = $prevPref
    }
    Write-TestResult -Name "Auth login rejects invalid credentials" -Success ($badLoginExit -eq 3 -and -not ($badLoginOut | Out-String).Contains("invalid-password-marker")) -Details "ExitCode: $badLoginExit"

    if ($authSucceeded) {
        Assert-Command -Name "Auth status succeeds" -Arguments @("auth", "status", "--api-url", $ApiUrl) -ExpectedExitCode 0 -ExpectedText "Вы авторизованы как"
        Assert-Command -Name "Auth me returns JSON" -Arguments @("auth", "me", "--api-url", $ApiUrl, "--output", "json") -ExpectedExitCode 0 -ExpectedText $adminUser

        Assert-Command -Name "GitHub status table succeeds" -Arguments @("github", "status", "--api-url", $ApiUrl, "--output", "table") -ExpectedExitCode 0 -ExpectedText "Интеграция с GitHub"

        $ghJsonRes = Invoke-Netscope -Arguments @("github", "status", "--api-url", $ApiUrl, "--output", "json")
        $ghJsonOk = $false
        if ($ghJsonRes.ExitCode -eq 0) {
            try {
                $ghObj = $ghJsonRes.StdOut | ConvertFrom-Json -ErrorAction Stop
                $ghJsonOk = ($null -ne $ghObj.PSObject.Properties["isConnected"]) -and
                            ($null -ne $ghObj.PSObject.Properties["gitHubUsername"]) -and
                            ($null -ne $ghObj.PSObject.Properties["connectedAt"])
            }
            catch { $ghJsonOk = $false }
        }
        Write-TestResult -Name "GitHub status JSON structure" -Success $ghJsonOk -Details "ExitCode: $($ghJsonRes.ExitCode)"

        # Isolated Projects CRUD integration check.
        $createdProjectId = $null
        try {
            $uniqueName = "cli_test_" + ([guid]::NewGuid().ToString("N").Substring(0, 8))
            $repoUrl = "https://github.com/octocat/Hello-World"
            $createRes = Invoke-Netscope -Arguments @("projects", "create", "--name", $uniqueName, "--repo-url", $repoUrl, "--api-url", $ApiUrl, "--output", "json")
            $createOk = $false
            if ($createRes.ExitCode -eq 0) {
                try {
                    $createdObj = $createRes.StdOut | ConvertFrom-Json -ErrorAction Stop
                    $createdProjectId = $createdObj.id
                    $createOk = ($null -ne $createdProjectId) -and ($createdObj.name -eq $uniqueName)
                }
                catch { $createOk = $false }
            }
            Write-TestResult -Name "Projects create (isolated)" -Success $createOk -Details "ExitCode: $($createRes.ExitCode)"

            if ($null -ne $createdProjectId) {
                Assert-Command -Name "Projects get created" -Arguments @("projects", "get", "$createdProjectId", "--api-url", $ApiUrl, "--output", "json") -ExpectedExitCode 0 -ExpectedText $uniqueName
                $updatedName = "${uniqueName}_v2"
                Assert-Command -Name "Projects update created" -Arguments @("projects", "update", "$createdProjectId", "--name", $updatedName, "--repo-url", $repoUrl, "--api-url", $ApiUrl, "--output", "json") -ExpectedExitCode 0 -ExpectedText $updatedName
                Assert-Command -Name "Projects get updated" -Arguments @("projects", "get", "$createdProjectId", "--api-url", $ApiUrl, "--output", "json") -ExpectedExitCode 0 -ExpectedText $updatedName
                $rulesListInitialRes = Invoke-Netscope -Arguments @("projects", "rules", "list", "$createdProjectId", "--api-url", $ApiUrl)
                $rulesListInitialOk = ($rulesListInitialRes.ExitCode -eq 0) -and ($rulesListInitialRes.Output -match "Включ") -and ($rulesListInitialRes.Output -match "\bДа\b") -and ($rulesListInitialRes.Output -notmatch "\b(True|False)\b")
                Write-TestResult -Name "Projects rules list (localized table without True/False)" -Success $rulesListInitialOk -Details "ExitCode: $($rulesListInitialRes.ExitCode)"

                Assert-Command -Name "Projects rules get (localized card)" -Arguments @("projects", "rules", "get", "$createdProjectId", "1", "--api-url", $ApiUrl) -ExpectedExitCode 0 -ExpectedText "Включено в проекте:"

                Assert-Command -Name "Projects rules disable" -Arguments @("projects", "rules", "disable", "$createdProjectId", "1", "--api-url", $ApiUrl) -ExpectedExitCode 0 -ExpectedText "Включено в проекте: Нет"
                $rulesListDisabledRes = Invoke-Netscope -Arguments @("projects", "rules", "list", "$createdProjectId", "--api-url", $ApiUrl)
                $rulesListDisabledOk = ($rulesListDisabledRes.ExitCode -eq 0) -and ($rulesListDisabledRes.Output -match "(?m)\b1\b.*\bНет\b")
                Write-TestResult -Name "Projects rules list shows Нет for disabled rule 1" -Success $rulesListDisabledOk -Details "ExitCode: $($rulesListDisabledRes.ExitCode)"
                Assert-Command -Name "Projects rules get shows Нет after disable" -Arguments @("projects", "rules", "get", "$createdProjectId", "1", "--api-url", $ApiUrl) -ExpectedExitCode 0 -ExpectedText "Включено в проекте: Нет"

                Assert-Command -Name "Projects rules enable" -Arguments @("projects", "rules", "enable", "$createdProjectId", "1", "--api-url", $ApiUrl) -ExpectedExitCode 0 -ExpectedText "Включено в проекте: Да"
                $rulesListEnabledRes = Invoke-Netscope -Arguments @("projects", "rules", "list", "$createdProjectId", "--api-url", $ApiUrl)
                $rulesListEnabledOk = ($rulesListEnabledRes.ExitCode -eq 0) -and ($rulesListEnabledRes.Output -match "(?m)\b1\b.*\bДа\b")
                Write-TestResult -Name "Projects rules list shows Да for enabled rule 1" -Success $rulesListEnabledOk -Details "ExitCode: $($rulesListEnabledRes.ExitCode)"
                Assert-Command -Name "Projects rules get shows Да after enable" -Arguments @("projects", "rules", "get", "$createdProjectId", "1", "--api-url", $ApiUrl) -ExpectedExitCode 0 -ExpectedText "Включено в проекте: Да"

                $globalRuleRes = Invoke-Netscope -Arguments @("rules", "get", "1", "--api-url", $ApiUrl)
                $globalRuleOk = ($globalRuleRes.ExitCode -eq 0) -and ($globalRuleRes.Output -match "Активно глобально:") -and ($globalRuleRes.Output -notmatch "Включено в проекте:")
                Write-TestResult -Name "Global rules get (localized card without IsEnabled)" -Success $globalRuleOk -Details "ExitCode: $($globalRuleRes.ExitCode)"
                Assert-Command -Name "Projects delete --yes" -Arguments @("projects", "delete", "$createdProjectId", "--yes", "--api-url", $ApiUrl) -ExpectedExitCode 0 -ExpectedText "удалён"
                $deletedId = $createdProjectId
                $createdProjectId = $null
                Assert-Command -Name "Projects get deleted returns 404 (exit 5)" -Arguments @("projects", "get", "$deletedId", "--api-url", $ApiUrl) -ExpectedExitCode 5
            }
        }
        finally {
            if ($null -ne $createdProjectId) {
                $null = Invoke-Netscope -Arguments @("projects", "delete", "$createdProjectId", "--yes", "--api-url", $ApiUrl)
            }
        }
    }
    else {
        Write-TestSkipped -Name "Auth status succeeds" -Reason "Authentication failed."
        Write-TestSkipped -Name "Auth me returns JSON" -Reason "Authentication failed."
        Write-TestSkipped -Name "GitHub read-only integration checks" -Reason "Authentication failed."
    }
    }
}

Write-Host ""
Write-Host "----------------------------------------"
Write-Host "Passed:  $script:Passed" -ForegroundColor Green
Write-Host "Failed:  $script:Failed" -ForegroundColor $(if ($script:Failed -eq 0) { "Green" } else { "Red" })
Write-Host "Skipped: $script:Skipped" -ForegroundColor Yellow
Write-Host "----------------------------------------"

if ($script:Failed -gt 0) {
    exit 1
}

exit 0
