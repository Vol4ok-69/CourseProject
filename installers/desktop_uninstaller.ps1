[CmdletBinding(SupportsShouldProcess)]
param(
    [string]$InstallDir = (Join-Path $env:LOCALAPPDATA "Programs\NetScope Desktop"),

    [switch]$RemoveUserData
)

$ErrorActionPreference = "Stop"

# Remove Start Menu and Desktop shortcuts if present
$shortcuts = @(
    (Join-Path $env:APPDATA "Microsoft\Windows\Start Menu\Programs\NetScope Desktop.lnk"),
    (Join-Path ([Environment]::GetFolderPath("Desktop")) "NetScope Desktop.lnk")
)

foreach ($lnk in $shortcuts) {
    if (Test-Path -LiteralPath $lnk -PathType Leaf) {
        if ($PSCmdlet.ShouldProcess($lnk, "Remove shortcut")) {
            Remove-Item -LiteralPath $lnk -Force
        }
    }
}

# Run NSIS uninstaller if installed via NSIS
$nsisUninstaller = Join-Path $InstallDir "uninstall.exe"
if (Test-Path -LiteralPath $nsisUninstaller -PathType Leaf) {
    if ($PSCmdlet.ShouldProcess($nsisUninstaller, "Run NSIS uninstaller")) {
        $proc = Start-Process -FilePath $nsisUninstaller -ArgumentList @("/S") -Wait -PassThru
        if ($proc.ExitCode -ne 0) {
            throw "NSIS uninstaller failed with exit code $($proc.ExitCode)."
        }
    }
}
elseif (Test-Path -LiteralPath $InstallDir -PathType Container) {
    if ($PSCmdlet.ShouldProcess($InstallDir, "Remove portable installation directory")) {
        Remove-Item -LiteralPath $InstallDir -Recurse -Force
    }
}

if ($RemoveUserData) {
    $appDataDir = Join-Path $env:LOCALAPPDATA "dev.netscope.desktop"
    if (Test-Path -LiteralPath $appDataDir -PathType Container) {
        if ($PSCmdlet.ShouldProcess($appDataDir, "Remove NetScope Desktop local user data")) {
            Remove-Item -LiteralPath $appDataDir -Recurse -Force
        }
    }
}

Write-Host "NetScope Desktop uninstalled." -ForegroundColor Green
