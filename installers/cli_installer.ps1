[CmdletBinding()]
param(
 [string]$Version,
 [string]$InstallDir=(Join-Path $env:LOCALAPPDATA "Programs\NetScope"),
 [switch]$Force,
 [switch]$Help
)
$ErrorActionPreference="Stop"
function Show-Usage { @"
NetScope CLI Installer for Windows x64
Usage: .\cli_installer.ps1 [-Version <version>] [-InstallDir <path>] [-Force] [-Help]
-Version     Release version, e.g. 1.0.0 or v1.0.0
-InstallDir  Install directory (default: %LOCALAPPDATA%\Programs\NetScope)
-Force       Reinstall a managed version; unmanaged files are never overwritten
"@ }
if($Help){Show-Usage;exit 0}

function Assert-NoReparsePath([string]$Path,[switch]$AllowMissing) {
 $full=[IO.Path]::GetFullPath($Path)
 $root=[IO.Path]::GetPathRoot($full); $cur=$root
 $rest=$full.Substring($root.Length)
 foreach($part in ($rest -split '[\\/]' | Where-Object {$_})) {
  $cur=Join-Path $cur $part
  if(Test-Path -LiteralPath $cur){
   $it=Get-Item -LiteralPath $cur -Force
   if($it.Attributes -band [IO.FileAttributes]::ReparsePoint){throw "Reparse point is not allowed in managed path: $cur"}
  } elseif(-not $AllowMissing) { break }
 }
 return $full.TrimEnd('\','/')
}
function Test-Manifest($Path,[string]$ExpectedVersion) {
 try {
  $m=Get-Content -LiteralPath $Path -Raw -Encoding UTF8 | ConvertFrom-Json
  if($m.app -ne "NetScope CLI" -or $m.schemaVersion -ne 1 -or $m.version -ne $ExpectedVersion -or
     $m.files -isnot [System.Array] -or $m.files.Count -eq 0){return $null}
  $seen=New-Object 'System.Collections.Generic.HashSet[string]' ([StringComparer]::OrdinalIgnoreCase)
  foreach($r in $m.files){
   if($r -isnot [string] -or [string]::IsNullOrWhiteSpace($r) -or $r.Contains(':') -or [IO.Path]::IsPathRooted($r) -or $r.StartsWith('/') -or $r.StartsWith('\')){return $null}
   $segments=$r -split '[\\/]'
   if($segments -contains '..' -or $segments -contains '.' -or $segments -contains ''){return $null}
   $n=$r.Replace('/','\')
   if($n -ieq '.netscope-manifest.json'){return $null}
   if(-not $seen.Add($n)){return $null}
  }
  return $m
 } catch { return $null }
}
function Get-ExpectedHash([string]$Content,[string]$Asset) {
 foreach($line in ($Content -split "`r?`n")){
  if($line -match '^([A-Fa-f0-9]{64})\s+\*?(.+)$' -and $matches[2].Trim() -eq $Asset){return $matches[1].ToUpperInvariant()}
 }
 return $null
}

# --- User PATH helpers: read/write the raw registry value so %VAR% entries are never expanded and flattened.
function Get-UserPathRaw {
 $key=[Microsoft.Win32.Registry]::CurrentUser.OpenSubKey('Environment',$false)
 if($null -eq $key){return $null}
 try { return $key.GetValue('Path',$null,[Microsoft.Win32.RegistryValueOptions]::DoNotExpandEnvironmentNames) } finally {$key.Dispose()}
}
function Set-UserPathRaw($Value) {
 $key=[Microsoft.Win32.Registry]::CurrentUser.CreateSubKey('Environment')
 try {
  if($null -eq $Value){$key.DeleteValue('Path',$false)}
  else {$key.SetValue('Path',[string]$Value,[Microsoft.Win32.RegistryValueKind]::ExpandString)}
 } finally {$key.Dispose()}
 # Setting/removing any user variable broadcasts WM_SETTINGCHANGE, so new processes see the new PATH.
 try { [Environment]::SetEnvironmentVariable('NETSCOPE_REFRESH','1','User'); [Environment]::SetEnvironmentVariable('NETSCOPE_REFRESH',$null,'User') } catch {}
}
function Test-PathEntryEquals([string]$Entry,[string]$Dir) {
 $e=[Environment]::ExpandEnvironmentVariables($Entry.Trim()).TrimEnd('\','/')
 return $e.Equals($Dir.TrimEnd('\','/'),[StringComparison]::OrdinalIgnoreCase)
}
function Add-UserPathEntry([string]$Dir) {
 $raw=Get-UserPathRaw
 $entries=@(); if($raw){$entries=@($raw -split ';' | Where-Object {$_})}
 foreach($e in $entries){if(Test-PathEntryEquals $e $Dir){return}}
 Set-UserPathRaw ((@($entries)+$Dir) -join ';')
}

# --- Health check with a 20 s limit; never hangs the installer.
function Test-CliHealth([string]$Exe) {
 try {
  $psi=New-Object Diagnostics.ProcessStartInfo
  $psi.FileName=$Exe; $psi.Arguments='--help'; $psi.UseShellExecute=$false
  $psi.RedirectStandardOutput=$true; $psi.RedirectStandardError=$true; $psi.CreateNoWindow=$true
  $p=[Diagnostics.Process]::Start($psi)
  $null=$p.StandardOutput.ReadToEndAsync(); $null=$p.StandardError.ReadToEndAsync()
  if(-not $p.WaitForExit(20000)){try{$p.Kill()}catch{}; return $false}
  return ($p.ExitCode -eq 0)
 } catch { return $false }
}

function Test-SafeZipEntryName([string]$RawName) {
 if([string]::IsNullOrEmpty($RawName)){throw "Empty ZIP entry name."}
 $raw=$RawName.Normalize([Text.NormalizationForm]::FormC)
 $name=$raw.Replace('/','\')
 if([string]::IsNullOrWhiteSpace($name) -or $name.StartsWith('\') -or $name -match '^[A-Za-z]:' -or $name.Contains(':')){
  throw "Unsafe ZIP entry: $RawName"
 }
 $trimmed=$name.TrimEnd('\')
 $parts=@($trimmed -split '\\')
 if($parts -contains '..' -or $parts -contains '.'){throw "Unsafe ZIP entry: $RawName"}
 foreach($seg in $parts){
  if([string]::IsNullOrEmpty($seg) -or $seg.EndsWith('.') -or $seg.EndsWith(' ') -or
     $seg -match '[\x00-\x1F<>"|?*]' -or
     $seg -match '^(?i)(CON|PRN|AUX|NUL|COM[1-9]|LPT[1-9]|(COM|LPT)[\u00B9\u00B2\u00B3])\s*(\..*)?$'){
   throw "Unsafe Windows filename component '$seg' in ZIP entry: $RawName"
  }
 }
 return $trimmed
}

function Expand-ZipSafely([string]$Zip,[string]$Destination) {
 Add-Type -AssemblyName System.IO.Compression
 Add-Type -AssemblyName System.IO.Compression.FileSystem
 $sep=[IO.Path]::DirectorySeparatorChar
 $root=[IO.Path]::GetFullPath($Destination).TrimEnd('\','/')+$sep
 $maxEntries=1000; $maxEntryBytes=100MB; $maxTotalBytes=250MB; $maxPathLength=260
 $seenFiles=[Collections.Generic.HashSet[string]]::new([StringComparer]::OrdinalIgnoreCase)
 $explicitDirs=[Collections.Generic.HashSet[string]]::new([StringComparer]::OrdinalIgnoreCase)
 $allDirs=[Collections.Generic.HashSet[string]]::new([StringComparer]::OrdinalIgnoreCase)
 $totalBytes=[long]0
 $archive=[IO.Compression.ZipFile]::OpenRead($Zip)
 try {
  if($archive.Entries.Count -gt $maxEntries){throw "ZIP exceeds maximum entry count ($maxEntries)."}
  foreach($entry in $archive.Entries){
   $raw=$entry.FullName
   $isDir=$raw.EndsWith('/') -or $raw.EndsWith('\')
   $trimmed=Test-SafeZipEntryName $raw
   $parts=@($trimmed -split '\\')
   # Unix file type bits in external attributes: reject symlinks and special files.
   $unixMode=($entry.ExternalAttributes -shr 16) -band 0xF000
   if($unixMode -ne 0 -and $unixMode -ne 0x8000 -and $unixMode -ne 0x4000){throw "Link or special ZIP entry is forbidden: $($entry.FullName)"}
   $rel=$trimmed.Replace('\',[string]$sep)
   $target=[IO.Path]::GetFullPath((Join-Path $Destination $rel))
   if(-not $target.StartsWith($root,[StringComparison]::OrdinalIgnoreCase)){throw "ZIP entry escapes staging: $($entry.FullName)"}
   if($target.Length -gt $maxPathLength){throw "ZIP entry path exceeds max length ($maxPathLength): $($entry.FullName)"}
   $ancestors=@(); for($i=1;$i -lt $parts.Count;$i++){$ancestors+=(($parts[0..($i-1)]) -join '\')}
   foreach($a in $ancestors){if($seenFiles.Contains($a)){throw "File/directory collision in ZIP: $($entry.FullName)"}}
   if($isDir){
    if(-not $explicitDirs.Add($trimmed)){throw "Duplicate directory entry in ZIP: $($entry.FullName)"}
    if($seenFiles.Contains($trimmed)){throw "File/directory collision in ZIP: $($entry.FullName)"}
    $null=$allDirs.Add($trimmed); foreach($a in $ancestors){$null=$allDirs.Add($a)}
    New-Item -ItemType Directory -Path $target -Force|Out-Null;continue
   }
   if($seenFiles.Contains($trimmed)){throw "Duplicate ZIP entry: $($entry.FullName)"}
   if($allDirs.Contains($trimmed)){throw "File/directory collision in ZIP: $($entry.FullName)"}
   if($entry.Length -gt $maxEntryBytes){throw "ZIP entry too large: $($entry.FullName)"}
   $null=$seenFiles.Add($trimmed); foreach($a in $ancestors){$null=$allDirs.Add($a)}
   New-Item -ItemType Directory -Path (Split-Path -Parent $target) -Force|Out-Null
   $inStream=$entry.Open()
   try {
    $outStream=[IO.File]::Open($target,[IO.FileMode]::CreateNew,[IO.FileAccess]::Write,[IO.FileShare]::None)
    try {
     $buf=New-Object byte[] 81920; $entryBytes=[long]0
     while(($read=$inStream.Read($buf,0,$buf.Length)) -gt 0){
      $entryBytes+=$read; $totalBytes+=$read
      if($entryBytes -gt $maxEntryBytes -or $totalBytes -gt $maxTotalBytes){throw "ZIP uncompressed size exceeds limit."}
      $outStream.Write($buf,0,$read)
     }
    } finally {$outStream.Dispose()}
   } finally {$inStream.Dispose()}
  }
 } finally {$archive.Dispose()}
}

try {
 if(-not [string]::IsNullOrWhiteSpace($Version)){
  if($Version -notmatch '^v?[0-9]+\.[0-9]+\.[0-9]+([.-][A-Za-z0-9.-]+)?$'){throw "Invalid version format: $Version"}
  $tag=if($Version.StartsWith('v')){$Version}else{"v$Version"}
 }
function Resolve-ReleaseTagFromUri {
 param([Uri]$FinalUri)
 if($null -eq $FinalUri -or -not $FinalUri.IsAbsoluteUri -or
    $FinalUri.Scheme -ine 'https' -or $FinalUri.Host -ine 'github.com' -or
    -not $FinalUri.IsDefaultPort -or $FinalUri.UserInfo -ne '' -or
    $FinalUri.Query -ne '' -or $FinalUri.Fragment -ne ''){
  throw "Unexpected release redirect URI: '$FinalUri'."
 }
 if($FinalUri.AbsolutePath -notmatch '^/Vol4ok-69/CourseProject/releases/tag/([^/]+)$'){
  throw "Unexpected release redirect path: '$($FinalUri.AbsolutePath)'."
 }
 $tag=$matches[1]
 if($tag -notmatch '^v[0-9]+\.[0-9]+\.[0-9]+([.-][A-Za-z0-9.-]+)?$'){
  throw "Invalid release tag format: '$tag'."
 }
 return $tag
}

function Get-LatestReleaseTag {
 param([string]$LatestUrl='https://github.com/Vol4ok-69/CourseProject/releases/latest')
 try {
  $req=[System.Net.HttpWebRequest]::Create($LatestUrl)
  $req.Method='HEAD'
  $req.AllowAutoRedirect=$true
  $req.UserAgent='NetScope-CLI-Installer'
  $req.Timeout=15000
  $resp=$req.GetResponse()
  try {
   return (Resolve-ReleaseTagFromUri -FinalUri $resp.ResponseUri)
  } finally {
   $resp.Close()
  }
 } catch {
  throw "Failed to resolve latest NetScope CLI release from '$LatestUrl'. $($_.Exception.Message)"
 }
}

 if($env:OS -ne 'Windows_NT' -or -not [Environment]::Is64BitOperatingSystem -or
    [Runtime.InteropServices.RuntimeInformation]::OSArchitecture -ne [Runtime.InteropServices.Architecture]::X64){throw "Windows x64 is required."}
 if($PSVersionTable.PSVersion.Major -lt 6){[Net.ServicePointManager]::SecurityProtocol=[Net.ServicePointManager]::SecurityProtocol -bor [Net.SecurityProtocolType]::Tls12}
 if([string]::IsNullOrWhiteSpace($Version)){
  $tag=Get-LatestReleaseTag
 }
 if($tag -notmatch '^v[0-9]+\.[0-9]+\.[0-9]+([.-][A-Za-z0-9.-]+)?$'){throw "Invalid release tag returned by GitHub."}
 $installFull=Assert-NoReparsePath $InstallDir -AllowMissing
 $parent=Split-Path -Parent $installFull
 if(-not (Test-Path -LiteralPath $parent)){New-Item -ItemType Directory -Path $parent -Force|Out-Null}
 $null=Assert-NoReparsePath $installFull -AllowMissing
 $manifestPath=Join-Path $installFull '.netscope-manifest.json'
 $old=$null
 if(Test-Path -LiteralPath $installFull){
  $items=@(Get-ChildItem -LiteralPath $installFull -Force)
  if($items.Count -gt 0){
   $treeItems=@(Get-ChildItem -LiteralPath $installFull -Recurse -Force -ErrorAction Stop)
   foreach($node in $treeItems){if($node.Attributes -band [IO.FileAttributes]::ReparsePoint){throw "Existing installation contains a reparse point '$($node.FullName)'; refusing to back up or modify it."}}
   if(-not (Test-Path -LiteralPath $manifestPath)){throw "Install directory contains unmanaged data and no valid NetScope manifest. Refusing to overwrite."}
   try { $oldVersion=[string]((Get-Content -LiteralPath $manifestPath -Raw -Encoding UTF8|ConvertFrom-Json).version) } catch { throw "Existing manifest is unreadable. Refusing to overwrite existing data." }
   $old=Test-Manifest $manifestPath $oldVersion
   if($null -eq $old){throw "Existing manifest is invalid. Refusing to overwrite existing data."}
   foreach($r in $old.files){
    $candidate=[IO.Path]::GetFullPath((Join-Path $installFull $r))
    $prefix=$installFull+[IO.Path]::DirectorySeparatorChar
    if(-not $candidate.StartsWith($prefix,[StringComparison]::OrdinalIgnoreCase) -or
       $candidate.Equals($manifestPath,[StringComparison]::OrdinalIgnoreCase)){throw "Unsafe old manifest entry: $r"}
    $null=Assert-NoReparsePath $candidate -AllowMissing
    if(Test-Path -LiteralPath $candidate){
     $item=Get-Item -LiteralPath $candidate -Force
     if($item.PSIsContainer -or ($item.Attributes -band [IO.FileAttributes]::ReparsePoint)){throw "Old manifest target is not a regular file: $r"}
    }
   }
   if(-not $Force -and $old.version -eq $tag){
    $exe=Join-Path $installFull 'NetScope.Cli.exe'
    if((Test-Path -LiteralPath $exe) -and (Test-CliHealth $exe)){
     Add-UserPathEntry $installFull
     Write-Host "NetScope CLI $tag is already installed and healthy.";exit 0
    }
   }
  }
 }
 $temp=Join-Path ([IO.Path]::GetTempPath()) ("netscope-"+[guid]::NewGuid().ToString('N'))
 New-Item -ItemType Directory -Path $temp|Out-Null
 $backup=Join-Path $temp 'backup'; $stage=Join-Path $temp 'stage'
 $asset='NetScope-win-x64.zip'
 $txActive=$false; $rollbackFailed=$false; $existed=$false; $pathTouched=$false; $pathBefore=$null; $files=@()
 try {
  $base="https://github.com/Vol4ok-69/CourseProject/releases/download/$tag"
  $hdr=@{'User-Agent'='NetScope-CLI-Installer'}
  Invoke-WebRequest "$base/SHA256SUMS.txt" -OutFile (Join-Path $temp 'SHA256SUMS.txt') -UseBasicParsing -Headers $hdr -TimeoutSec 60
  Invoke-WebRequest "$base/$asset" -OutFile (Join-Path $temp $asset) -UseBasicParsing -Headers $hdr -TimeoutSec 600
  $expected=Get-ExpectedHash (Get-Content -LiteralPath (Join-Path $temp 'SHA256SUMS.txt') -Raw) $asset
  if(-not $expected){throw "Checksum entry not found."}
  $actual=(Get-FileHash -LiteralPath (Join-Path $temp $asset) -Algorithm SHA256).Hash.ToUpperInvariant()
  if($actual -ne $expected){throw "SHA256 mismatch."}
  New-Item -ItemType Directory -Path $stage|Out-Null
  Expand-ZipSafely (Join-Path $temp $asset) $stage
  if(-not (Test-Path -LiteralPath (Join-Path $stage 'NetScope.Cli.exe') -PathType Leaf)){throw "Archive does not contain NetScope.Cli.exe"}
  if(-not (Test-Path -LiteralPath (Join-Path $stage 'netscope.exe') -PathType Leaf)){
   [IO.File]::WriteAllText((Join-Path $stage 'netscope.cmd'),"@echo off`r`n`"%~dp0NetScope.Cli.exe`" %*`r`n",[Text.Encoding]::ASCII)
  }
  $files=@(Get-ChildItem -LiteralPath $stage -Recurse -File -Force | ForEach-Object {$_.FullName.Substring($stage.Length).TrimStart('\','/')})
  $obj=[ordered]@{schemaVersion=1;app='NetScope CLI';version=$tag;asset=$asset;sha256=$actual;files=$files}
  [IO.File]::WriteAllText((Join-Path $stage '.netscope-manifest.json'),($obj|ConvertTo-Json -Depth 4),[Text.UTF8Encoding]::new($false))
  $pathBefore=Get-UserPathRaw
  $existed=Test-Path -LiteralPath $installFull
  if($existed){New-Item -ItemType Directory -Path $backup|Out-Null; Get-ChildItem -LiteralPath $installFull -Force | ForEach-Object { Copy-Item -LiteralPath $_.FullName -Destination $backup -Recurse -Force }}
  # From here on every failure or interruption (including Ctrl+C) is rolled back in 'finally'.
  $txActive=$true
  if(-not $existed){New-Item -ItemType Directory -Path $installFull|Out-Null}
  # Remove only validated old managed files and the old manifest. Never recursively clear user data.
  if($existed -and $null -ne $old){
   foreach($r in $old.files){$p=Join-Path $installFull $r; if(Test-Path -LiteralPath $p -PathType Leaf){Remove-Item -LiteralPath $p -Force}}
   Remove-Item -LiteralPath $manifestPath -Force
  }
  Get-ChildItem -LiteralPath $stage -Force | ForEach-Object {Copy-Item -LiteralPath $_.FullName -Destination $installFull -Recurse -Force}
  if(-not (Test-CliHealth (Join-Path $installFull 'NetScope.Cli.exe'))){throw "Installed executable health check failed."}
  $pathTouched=$true
  Add-UserPathEntry $installFull
  $txActive=$false
  Write-Host "NetScope CLI $tag successfully installed to '$installFull'."
 } finally {
  if($txActive){
   [Console]::Error.WriteLine("Installation failed or was interrupted - rolling back...")
   try {
    if($pathTouched){Set-UserPathRaw $pathBefore}
    foreach($r in $files){$p=Join-Path $installFull $r; if(Test-Path -LiteralPath $p -PathType Leaf){Remove-Item -LiteralPath $p -Force}}
    if(Test-Path -LiteralPath $manifestPath){Remove-Item -LiteralPath $manifestPath -Force}
    if($existed){
     # Drop directories the new version created, then put the previous contents back.
     @(Get-ChildItem -LiteralPath $installFull -Directory -Recurse -Force | Sort-Object {$_.FullName.Length} -Descending) | ForEach-Object {
      if(@(Get-ChildItem -LiteralPath $_.FullName -Force).Count -eq 0){Remove-Item -LiteralPath $_.FullName -Force}
     }
     if(Test-Path -LiteralPath $backup){Get-ChildItem -LiteralPath $backup -Force | ForEach-Object {Copy-Item -LiteralPath $_.FullName -Destination $installFull -Recurse -Force}}
    } elseif(Test-Path -LiteralPath $installFull){
     Remove-Item -LiteralPath $installFull -Recurse -Force
    }
   } catch {
    $rollbackFailed=$true
    [Console]::Error.WriteLine("CRITICAL: rollback incomplete ($($_.Exception.Message)). Backup of the previous installation is kept in: $backup")
   }
  }
  if(-not $rollbackFailed -and (Test-Path -LiteralPath $temp)){Remove-Item -LiteralPath $temp -Recurse -Force -ErrorAction SilentlyContinue}
 }
} catch {[Console]::Error.WriteLine("Error: "+$_.Exception.Message);exit 1}
