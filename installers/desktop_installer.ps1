[CmdletBinding(SupportsShouldProcess)]
param(
    [Parameter(Mandatory)]
    [string]$ArtifactPath,

    [string]$InstallDir = (Join-Path $env:LOCALAPPDATA "Programs\NetScope Desktop"),

    [switch]$CreateDesktopShortcut
)

$ErrorActionPreference = "Stop"

if (-not (Test-Path -LiteralPath $ArtifactPath -PathType Leaf)) {
    throw "Artifact not found: $ArtifactPath"
}

$resolvedArtifact = (Resolve-Path -LiteralPath $ArtifactPath).Path
$ext = [System.IO.Path]::GetExtension($resolvedArtifact).ToLowerInvariant()

switch ($ext) {
    ".msi" {
        if ($PSCmdlet.ShouldProcess($resolvedArtifact, "Install MSI package via msiexec")) {
            $proc = Start-Process -FilePath "msiexec.exe" -ArgumentList @("/i", "`"$resolvedArtifact`"", "/passive") -Wait -PassThru
            if ($proc.ExitCode -ne 0) {
                throw "msiexec failed with exit code $($proc.ExitCode)."
            }
        }
    }
    ".exe" {
        if ($PSCmdlet.ShouldProcess($resolvedArtifact, "Run NSIS setup executable")) {
            $proc = Start-Process -FilePath $resolvedArtifact -ArgumentList @("/S") -Wait -PassThru
            if ($proc.ExitCode -ne 0) {
                throw "Setup executable failed with exit code $($proc.ExitCode)."
            }
        }
    }
    ".zip" {
        if ($PSCmdlet.ShouldProcess($InstallDir, "Extract portable NetScope Desktop archive")) {
            New-Item -ItemType Directory -Force -Path $InstallDir | Out-Null
            Expand-Archive -LiteralPath $resolvedArtifact -DestinationPath $InstallDir -Force

            $exePath = Join-Path $InstallDir "netscope-desktop.exe"
            if (-not (Test-Path -LiteralPath $exePath -PathType Leaf)) {
                throw "Extracted archive does not contain netscope-desktop.exe in $InstallDir."
            }

            $startMenuDir = Join-Path $env:APPDATA "Microsoft\Windows\Start Menu\Programs"
            $shortcutPath = Join-Path $startMenuDir "NetScope Desktop.lnk"
            $shell = New-Object -ComObject WScript.Shell
            $shortcut = $shell.CreateShortcut($shortcutPath)
            $shortcut.TargetPath = $exePath
            $shortcut.WorkingDirectory = $InstallDir
            $shortcut.Save()

            if ($CreateDesktopShortcut) {
                $desktopShortcutPath = Join-Path ([Environment]::GetFolderPath("Desktop")) "NetScope Desktop.lnk"
                $desktopShortcut = $shell.CreateShortcut($desktopShortcutPath)
                $desktopShortcut.TargetPath = $exePath
                $desktopShortcut.WorkingDirectory = $InstallDir
                $desktopShortcut.Save()
            }
        }
    }
    default {
        throw "Unsupported artifact extension '$ext'. Expected .msi, .exe, or .zip."
    }
}

Write-Host "NetScope Desktop installed successfully." -ForegroundColor Green
