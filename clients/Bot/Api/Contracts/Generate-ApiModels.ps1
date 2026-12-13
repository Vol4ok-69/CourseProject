[CmdletBinding()]
param(
    [string]$OpenApiFile,
    [string]$ApiUrl,
    [switch]$Check
)

$ErrorActionPreference = "Stop"

$contractsDirectory = $PSScriptRoot
$generatedDirectory = Join-Path $contractsDirectory "Generated"
$outputFile = Join-Path $generatedDirectory "NetScopeApiModels.g.cs"
$defaultOpenApiFile = [System.IO.Path]::GetFullPath((Join-Path $contractsDirectory "..\..\..\..\swagger.json"))

$tempDirectory = Join-Path ([System.IO.Path]::GetTempPath()) (
    "netscope-bot-openapi-" + [guid]::NewGuid().ToString("N")
)

$tempOpenApiFile = Join-Path $tempDirectory "openapi.json"
$tempOutputFile = Join-Path $tempDirectory "NetScopeApiModels.g.cs"

try {
    if (-not (Get-Command npx -ErrorAction SilentlyContinue)) {
        throw "npx was not found. Install Node.js and ensure npx is available in PATH."
    }

    New-Item -ItemType Directory -Path $tempDirectory -Force | Out-Null
    if (-not $Check) {
        New-Item -ItemType Directory -Path $generatedDirectory -Force | Out-Null
    }

    if (-not [string]::IsNullOrWhiteSpace($OpenApiFile)) {
        $resolvedOpenApi = Resolve-Path -LiteralPath $OpenApiFile -ErrorAction Stop
        Copy-Item -LiteralPath $resolvedOpenApi.Path -Destination $tempOpenApiFile -Force
        Write-Host "Using local OpenAPI specification: $($resolvedOpenApi.Path)"
    }
    elseif (-not [string]::IsNullOrWhiteSpace($ApiUrl)) {
        $ApiUrl = $ApiUrl.TrimEnd("/")
        $openApiUrl = "$ApiUrl/swagger/v1/swagger.json"

        Write-Host "Downloading OpenAPI specification: $openApiUrl"

        Invoke-WebRequest `
            -Uri $openApiUrl `
            -OutFile $tempOpenApiFile `
            -UseBasicParsing
    }
    else {
        $resolvedDefaultOpenApi = Resolve-Path -LiteralPath $defaultOpenApiFile -ErrorAction Stop
        Copy-Item -LiteralPath $resolvedDefaultOpenApi.Path -Destination $tempOpenApiFile -Force
        Write-Host "Using root OpenAPI specification: $($resolvedDefaultOpenApi.Path)"
    }

    $specification = Get-Content $tempOpenApiFile -Raw | ConvertFrom-Json

    if (-not $specification.openapi -and -not $specification.swagger) {
        throw "Specified document is not a valid OpenAPI/Swagger specification."
    }

    Write-Host "Generating Bot API models with NSwag..."

    & npx --yes nswag@14.8.0 openapi2csclient `
        "/Input:$tempOpenApiFile" `
        "/Output:$tempOutputFile" `
        "/Namespace:NetScope.Bot.Api.Contracts" `
        /GenerateClientClasses:false `
        /GenerateExceptionClasses:false `
        /GenerateClientInterfaces:false `
        /GenerateDtoTypes:true `
        /JsonLibrary:SystemTextJson `
        /GenerateNullableReferenceTypes:true `
        /GenerateOptionalPropertiesAsNullable:true `
        /GenerateJsonMethods:false `
        /GenerateDataAnnotations:true `
        /NewLineBehavior:CRLF

    if ($LASTEXITCODE -ne 0) {
        throw "NSwag failed with exit code $LASTEXITCODE."
    }

    if (-not (Test-Path $tempOutputFile)) {
        throw "NSwag did not produce the output file."
    }

    $generatedFile = Get-Item $tempOutputFile

    if ($generatedFile.Length -eq 0) {
        throw "NSwag generated an empty file."
    }

    if ($Check) {
        if (-not (Test-Path -LiteralPath $outputFile -PathType Leaf)) {
            throw "Generated models file not found: $outputFile"
        }

        $expectedContent = ([System.IO.File]::ReadAllText($tempOutputFile)).Replace("`r`n", "`n")
        $actualContent = ([System.IO.File]::ReadAllText($outputFile)).Replace("`r`n", "`n")

        if ($expectedContent -ceq $actualContent) {
            Write-Host "Bot API models are up to date (no contract drift)."
            exit 0
        }

        Write-Error "Contract drift detected between OpenAPI specification and $outputFile. Run Generate-ApiModels.ps1 to regenerate."
        exit 1
    }

    Move-Item -Path $tempOutputFile -Destination $outputFile -Force

    Write-Host "Bot API models generated successfully:"
    Write-Host $outputFile
    Write-Host "Size: $($generatedFile.Length) bytes"
}
catch {
    Write-Error $_
    exit 1
}
finally {
    if (Test-Path $tempDirectory) {
        Remove-Item $tempDirectory -Recurse -Force -ErrorAction SilentlyContinue
    }
}
