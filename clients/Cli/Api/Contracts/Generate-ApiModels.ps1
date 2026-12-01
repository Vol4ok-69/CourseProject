[CmdletBinding()]
param(
    [string]$ApiUrl = "http://localhost:5000"
)

$ErrorActionPreference = "Stop"

$contractsDirectory = $PSScriptRoot
$generatedDirectory = Join-Path $contractsDirectory "Generated"
$outputFile = Join-Path $generatedDirectory "NetScopeApiModels.g.cs"

$tempDirectory = Join-Path ([System.IO.Path]::GetTempPath()) (
    "netscope-openapi-" + [guid]::NewGuid().ToString("N")
)

$openApiFile = Join-Path $tempDirectory "openapi.json"
$tempOutputFile = Join-Path $tempDirectory "NetScopeApiModels.g.cs"

try {
    if (-not (Get-Command npx -ErrorAction SilentlyContinue)) {
        throw "npx was not found. Install Node.js and ensure npx is available in PATH."
    }

    $ApiUrl = $ApiUrl.TrimEnd("/")
    $openApiUrl = "$ApiUrl/swagger/v1/swagger.json"

    New-Item -ItemType Directory -Path $tempDirectory -Force | Out-Null
    New-Item -ItemType Directory -Path $generatedDirectory -Force | Out-Null

    Write-Host "Downloading OpenAPI specification: $openApiUrl"

    Invoke-WebRequest `
        -Uri $openApiUrl `
        -OutFile $openApiFile `
        -UseBasicParsing

    $specification = Get-Content $openApiFile -Raw | ConvertFrom-Json

    if (-not $specification.openapi -and -not $specification.swagger) {
        throw "Downloaded document is not a valid OpenAPI/Swagger specification."
    }

    Write-Host "Generating API models with NSwag..."

    & npx --yes nswag openapi2csclient `
        "/Input:$openApiFile" `
        "/Output:$tempOutputFile" `
        "/Namespace:NetScope.Cli.Api.Contracts" `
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

    Move-Item -Path $tempOutputFile -Destination $outputFile -Force

    Write-Host "API models generated successfully:"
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
