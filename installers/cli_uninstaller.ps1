[CmdletBinding()]
param([string]$InstallDir=(Join-Path $env:LOCALAPPDATA "Programs\NetScope"),[switch]$Help)
$ErrorActionPreference='Stop'
if($Help){Write-Output "Usage: .\cli_uninstaller.ps1 [-InstallDir <path>] [-Help]";exit 0}
function Assert-SafePath([string]$Path,[switch]$AllowMissing){
 $full=[IO.Path]::GetFullPath($Path);$root=[IO.Path]::GetPathRoot($full);$cur=$root
 foreach($part in ($full.Substring($root.Length) -split '[\\/]'|Where-Object {$_})){
  $cur=Join-Path $cur $part
  if(Test-Path -LiteralPath $cur){
   $i=Get-Item -LiteralPath $cur -Force
   if($i.Attributes -band [IO.FileAttributes]::ReparsePoint){throw "Reparse point detected in path '$cur'. No files were removed."}
  } elseif(-not $AllowMissing){break}
 }
 return $full.TrimEnd('\','/')
}
# --- User PATH helpers: raw registry access so %VAR% entries survive untouched.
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
 try { [Environment]::SetEnvironmentVariable('NETSCOPE_REFRESH','1','User'); [Environment]::SetEnvironmentVariable('NETSCOPE_REFRESH',$null,'User') } catch {}
}
function Test-PathEntryEquals([string]$Entry,[string]$Dir) {
 $e=[Environment]::ExpandEnvironmentVariables($Entry.Trim()).TrimEnd('\','/')
 return $e.Equals($Dir.TrimEnd('\','/'),[StringComparison]::OrdinalIgnoreCase)
}
try {
 $root=Assert-SafePath $InstallDir -AllowMissing
 if(-not (Test-Path -LiteralPath $root -PathType Container)){throw "Installation directory not found: $root"}
 $manifest=Join-Path $root '.netscope-manifest.json'
 $targets=New-Object 'System.Collections.Generic.List[string]'
 if(-not (Test-Path -LiteralPath $manifest)){throw "Installation manifest is missing. Ownership cannot be verified; no files were removed."}
 $mi=Get-Item -LiteralPath $manifest -Force
 if($mi.Attributes -band [IO.FileAttributes]::ReparsePoint -or $mi.PSIsContainer){throw "Manifest is a link or not a regular file. Aborting."}
 try{$m=Get-Content -LiteralPath $manifest -Raw -Encoding UTF8|ConvertFrom-Json}catch{throw "Manifest is corrupted. Aborting without deleting files."}
 if($m.app -ne 'NetScope CLI' -or $m.schemaVersion -ne 1 -or $m.files -isnot [Array] -or $m.files.Count -eq 0){throw "Manifest schema is invalid. Aborting."}
 $seen=New-Object 'System.Collections.Generic.HashSet[string]' ([StringComparer]::OrdinalIgnoreCase)
 $prefix=$root+[IO.Path]::DirectorySeparatorChar
 foreach($r in $m.files){
  if($r -isnot [string] -or [string]::IsNullOrWhiteSpace($r) -or $r.Contains(':') -or [IO.Path]::IsPathRooted($r) -or $r.StartsWith('/') -or $r.StartsWith('\')){throw "Unsafe manifest entry. Aborting."}
  $segs=$r -split '[\\/]'
  if($segs -contains '..' -or $segs -contains '.' -or $segs -contains ''){throw "Unsafe manifest entry '$r'. Aborting."}
  $normalized=$r.Replace('/','\')
  if($normalized -ieq '.netscope-manifest.json'){throw "Manifest must not list itself."}
  if(-not $seen.Add($normalized)){throw "Duplicate manifest entry '$r'. Aborting."}
  $p=[IO.Path]::GetFullPath((Join-Path $root $r))
  if(-not $p.StartsWith($prefix,[StringComparison]::OrdinalIgnoreCase)){throw "Manifest entry escapes install directory: $r"}
  $null=Assert-SafePath $p -AllowMissing
  if(Test-Path -LiteralPath $p){
   $it=Get-Item -LiteralPath $p -Force
   if($it.PSIsContainer -or ($it.Attributes -band [IO.FileAttributes]::ReparsePoint)){throw "Manifest target is not a regular file: $r"}
  }
  $targets.Add($p)
 }
 # All paths have been validated before the first deletion.
 foreach($p in $targets){if(Test-Path -LiteralPath $p -PathType Leaf){Remove-Item -LiteralPath $p -Force}}
 Remove-Item -LiteralPath $manifest -Force
 # Remove only the (now empty) directories that held managed files, deepest first. Other empty folders are left alone.
 $dirs=New-Object 'System.Collections.Generic.HashSet[string]' ([StringComparer]::OrdinalIgnoreCase)
 foreach($p in $targets){
  $d=Split-Path -Parent $p
  while($d -and $d.Length -gt $root.Length -and $d.StartsWith($prefix,[StringComparison]::OrdinalIgnoreCase)){$null=$dirs.Add($d);$d=Split-Path -Parent $d}
 }
 foreach($d in @($dirs | Sort-Object {$_.Length} -Descending)){
  if((Test-Path -LiteralPath $d -PathType Container) -and -not ((Get-Item -LiteralPath $d -Force).Attributes -band [IO.FileAttributes]::ReparsePoint) -and @(Get-ChildItem -LiteralPath $d -Force).Count -eq 0){Remove-Item -LiteralPath $d -Force}
 }
 if(@(Get-ChildItem -LiteralPath $root -Force).Count -eq 0){Remove-Item -LiteralPath $root -Force}else{Write-Warning "Unrecognized files remain in '$root'; directory was preserved."}
 # Remove only the exact install path from the User PATH (raw value: no %VAR% expansion).
 $raw=Get-UserPathRaw
 if($raw){
  $entries=@($raw -split ';'|Where-Object {$_})
  $remain=@($entries|Where-Object {-not (Test-PathEntryEquals $_ $root)})
  if($remain.Count -ne $entries.Count){Set-UserPathRaw ($remain -join ';')}
 }
 Write-Host "NetScope CLI managed files were removed from '$root'. User data and credentials were preserved."
} catch {[Console]::Error.WriteLine("Error: "+$_.Exception.Message);exit 1}
