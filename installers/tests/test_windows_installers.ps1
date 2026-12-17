# Tests for cli_installer.ps1 / cli_uninstaller.ps1 (pure logic: no network, no registry, no real install).
# Runs on Windows PowerShell 5.1 and PowerShell 7+:   powershell -File tests\test_windows_installers.ps1
$ErrorActionPreference = "Stop"
Add-Type -AssemblyName System.IO.Compression
Add-Type -AssemblyName System.IO.Compression.FileSystem
$sep = [IO.Path]::DirectorySeparatorChar
$installersDir = Split-Path -Parent $PSScriptRoot
$installer = Join-Path $installersDir "cli_installer.ps1"
$uninstaller = Join-Path $installersDir "cli_uninstaller.ps1"
$script:pass = 0; $script:failed = 0
function Ok([string]$m)  { $script:pass++;   Write-Host "PASS: $m" }
function Bad([string]$m) { $script:failed++; Write-Host "FAIL: $m" }
function Expect-Throw([string]$name,[scriptblock]$code) {
    $threw = $false; try { & $code } catch { $threw = $true }
    if ($threw) { Ok $name } else { Bad $name }
}

# 1. Syntax
foreach ($script in @($installer, $uninstaller)) {
    $tokens = $null; $errors = $null
    [void][System.Management.Automation.Language.Parser]::ParseFile($script, [ref]$tokens, [ref]$errors)
    if ($errors.Count -gt 0) { Bad "syntax $script : $($errors[0].Message)" } else { Ok "syntax $(Split-Path -Leaf $script)" }
}

# 2. Invalid -Version is rejected with the right message and exit code 1 (child process, so 'exit' is real)
if (-not $env:LOCALAPPDATA) { $env:LOCALAPPDATA = [IO.Path]::GetTempPath() }
$hostExe = (Get-Process -Id $PID).Path
foreach ($v in @('../../evil', '1.0.0;calc', 'abc')) {
    $prevPref = $ErrorActionPreference
    $ErrorActionPreference = 'Continue'
    $out = & $hostExe -NoProfile -File $installer -Version $v 2>&1 | Out-String
    $code = $LASTEXITCODE
    $ErrorActionPreference = $prevPref
    if ($code -eq 1 -and $out -match 'Invalid version format') { Ok "invalid -Version '$v' rejected" } else { Bad "invalid -Version '$v' (exit $code): $out" }
}

# 3. Load the pure functions from the installer via AST
$ast = [System.Management.Automation.Language.Parser]::ParseFile($installer, [ref]$null, [ref]$null)
foreach ($fn in 'Test-SafeZipEntryName', 'Expand-ZipSafely', 'Test-Manifest', 'Get-ExpectedHash', 'Test-PathEntryEquals', 'Resolve-ReleaseTagFromUri', 'Get-LatestReleaseTag') {
    $def = $ast.Find({ param($n) $n -is [System.Management.Automation.Language.FunctionDefinitionAst] -and $n.Name -eq $fn }, $true)
    if ($null -eq $def) { throw "$fn not found in installer" }
    Invoke-Expression $def.Extent.Text
}

$tempBase = Join-Path ([IO.Path]::GetTempPath()) ("ns-test-" + [guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $tempBase | Out-Null
try {
    function New-TestZip([string]$Path, $Entries) {
        # $Entries: strings, or @{n='name'; attr=<int>} for entries with explicit external attributes
        $fs = [IO.File]::Open($Path, [IO.FileMode]::Create)
        $zip = New-Object System.IO.Compression.ZipArchive($fs, [System.IO.Compression.ZipArchiveMode]::Create)
        try {
            foreach ($item in $Entries) {
                $n = if ($item -is [hashtable]) { $item.n } else { $item }
                $e = $zip.CreateEntry($n)
                if ($item -is [hashtable] -and $item.ContainsKey('attr')) { $e.ExternalAttributes = $item.attr }
                if (-not ($n.EndsWith('/') -or $n.EndsWith('\'))) {
                    $sw = New-Object System.IO.StreamWriter($e.Open()); $sw.Write("test"); $sw.Dispose()
                }
            }
        } finally { $zip.Dispose(); $fs.Dispose() }
    }
    function Attr([int]$v) { $v }   # PowerShell reads 0xA1FF0000 as a signed Int32 already

    $many = 1..1001 | ForEach-Object { "f$_.txt" }
    $bad = @(
        @{ name = "case-duplicate";        entries = @("file.txt", "FILE.TXT") },
        @{ name = "exact-duplicate";       entries = @("file.txt", "file.txt") },
        @{ name = "ads";                   entries = @("file.txt:stream") },
        @{ name = "drive-letter";          entries = @("C:evil.txt") },
        @{ name = "reserved-con";          entries = @("CON") },
        @{ name = "reserved-lowercase";    entries = @("nul.txt") },
        @{ name = "reserved-superscript";  entries = @("COM$([char]0x00B9).txt") },
        @{ name = "trailing-dot";          entries = @("bad.") },
        @{ name = "trailing-space";        entries = @("bad ") },
        @{ name = "invalid-char-star";     entries = @("a*b") },
        @{ name = "traversal";             entries = @("../outside.txt") },
        @{ name = "traversal-backslash";   entries = @("..\outside.txt") },
        @{ name = "absolute";              entries = @("/etc/passwd") },
        @{ name = "dir-then-file";         entries = @("sub/", "sub") },
        @{ name = "file-then-dir";         entries = @("sub", "sub/") },
        @{ name = "duplicate-directory";   entries = @("d/", "d/") },
        @{ name = "duplicate-dir-casing";  entries = @("d/", "D/") },
        @{ name = "file-under-file";       entries = @("a", "a/b") },
        @{ name = "file-after-implicit-dir"; entries = @("a/b", "a") },
        @{ name = "backslash-dir-dup";     entries = @("d\", "d/") },
        @{ name = "too-many-entries";      entries = $many },
        @{ name = "unix-symlink";          entries = @(@{ n = "link"; attr = (Attr 0xA1FF0000) }) },
        @{ name = "unix-fifo";             entries = @(@{ n = "pipe"; attr = (Attr 0x11A40000) }) }
    )
    foreach ($tc in $bad) {
        $zp = Join-Path $tempBase "$($tc.name).zip"; $dest = Join-Path $tempBase "out-$($tc.name)"
        New-Item -ItemType Directory -Path $dest | Out-Null
        New-TestZip $zp $tc.entries
        $threw = $false; try { Expand-ZipSafely -Zip $zp -Destination $dest } catch { $threw = $true }
        if ($threw) { Ok "ZIP rejected ($($tc.name))" } else { Bad "unsafe ZIP '$($tc.name)' was accepted" }
    }
    if (Test-Path (Join-Path $tempBase "outside.txt")) { Bad "traversal wrote outside staging" } else { Ok "nothing written outside staging" }

    $goodZip = Join-Path $tempBase "good.zip"; $goodDest = Join-Path $tempBase "out-good"
    New-Item -ItemType Directory -Path $goodDest | Out-Null
    New-TestZip $goodZip @("NetScope.Cli.exe", "sub/", "sub/data.txt", "sub/deep/x.bin", @{ n = "regular.txt"; attr = (Attr 0x81A40000) }, "Same.txt", "other/same.txt")
    Expand-ZipSafely -Zip $goodZip -Destination $goodDest
    if ((Test-Path (Join-Path $goodDest "sub${sep}data.txt")) -and (Test-Path (Join-Path $goodDest "sub${sep}deep${sep}x.bin")) -and (Test-Path (Join-Path $goodDest "regular.txt"))) { Ok "valid ZIP extracted (nested, explicit dirs, unix regular file)" } else { Bad "valid ZIP extraction failed" }

    # 4. Manifest validation (installer side)
    function Write-Manifest([string]$Json) { $p = Join-Path $tempBase ("m" + [guid]::NewGuid().ToString('N') + ".json"); [IO.File]::WriteAllText($p, $Json); $p }
    $good = '{"schemaVersion":1,"app":"NetScope CLI","version":"v1.0.0","files":["NetScope.Cli.exe","sub/a.dll"]}'
    if ($null -ne (Test-Manifest (Write-Manifest $good) "v1.0.0")) { Ok "valid manifest accepted" } else { Bad "valid manifest rejected" }
    $cases = @{
        "wrong version"       = '{"schemaVersion":1,"app":"NetScope CLI","version":"v9","files":["a.exe"]}'
        "wrong app"           = '{"schemaVersion":1,"app":"Other","version":"v1.0.0","files":["a.exe"]}'
        "wrong schema"        = '{"schemaVersion":2,"app":"NetScope CLI","version":"v1.0.0","files":["a.exe"]}'
        "empty files"         = '{"schemaVersion":1,"app":"NetScope CLI","version":"v1.0.0","files":[]}'
        "traversal entry"     = '{"schemaVersion":1,"app":"NetScope CLI","version":"v1.0.0","files":["../x"]}'
        "absolute entry"      = '{"schemaVersion":1,"app":"NetScope CLI","version":"v1.0.0","files":["C:\\x"]}'
        "drive-relative"      = '{"schemaVersion":1,"app":"NetScope CLI","version":"v1.0.0","files":["a:b"]}'
        "duplicate entries"   = '{"schemaVersion":1,"app":"NetScope CLI","version":"v1.0.0","files":["a.exe","A.EXE"]}'
        "lists itself"        = '{"schemaVersion":1,"app":"NetScope CLI","version":"v1.0.0","files":[".netscope-manifest.json"]}'
        "empty segment"       = '{"schemaVersion":1,"app":"NetScope CLI","version":"v1.0.0","files":["a//b"]}'
    }
    foreach ($k in $cases.Keys) {
        if ($null -eq (Test-Manifest (Write-Manifest $cases[$k]) "v1.0.0")) { Ok "manifest rejected ($k)" } else { Bad "manifest accepted ($k)" }
    }
    if ($null -eq (Test-Manifest (Join-Path $tempBase "does-not-exist.json") "v1.0.0")) { Ok "missing manifest -> null" } else { Bad "missing manifest" }

    # 5. Misc helpers
    $h = ('A' * 64)
    if ((Get-ExpectedHash "$h  NetScope-win-x64.zip`r`n" "NetScope-win-x64.zip") -eq $h) { Ok "checksum line parsed" } else { Bad "checksum parse" }
    if ($null -eq (Get-ExpectedHash "$h  other.zip" "NetScope-win-x64.zip")) { Ok "missing checksum entry -> null" } else { Bad "checksum for wrong file used" }
    if (Test-PathEntryEquals "  C:\Tools\NS\ " "C:\Tools\NS") { Ok "PATH entry compare (trim, trailing slash)" } else { Bad "PATH compare" }
    $env:NS_TEST_DIR = "C:\Tools"
    if (Test-PathEntryEquals '%NS_TEST_DIR%\NS' "C:\Tools\NS") { Ok "PATH entry compare expands %VAR%" } else { Bad "PATH %VAR% compare" }

    # 6. Release tag resolution tests (no network dependency)
    if ((Resolve-ReleaseTagFromUri -FinalUri ([Uri]'https://github.com/Vol4ok-69/CourseProject/releases/tag/v1.0.0')) -eq 'v1.0.0') { Ok "Resolve-ReleaseTagFromUri v1.0.0" } else { Bad "Resolve-ReleaseTagFromUri v1.0.0" }
    if ((Resolve-ReleaseTagFromUri -FinalUri ([Uri]'https://github.com/Vol4ok-69/CourseProject/releases/tag/v1.2.0-rc.1')) -eq 'v1.2.0-rc.1') { Ok "Resolve-ReleaseTagFromUri prerelease" } else { Bad "Resolve-ReleaseTagFromUri prerelease" }
    foreach ($badUri in @(
        'https://evil.example.com/Vol4ok-69/CourseProject/releases/tag/v1.0.0',
        'https://github.com/Vol4ok-69/CourseProject/releases/v1.0.0',
        'https://github.com/Vol4ok-69/CourseProject/releases/tag/invalid_tag!'
    )) {
        $threw = $false
        try { $null = Resolve-ReleaseTagFromUri -FinalUri ([Uri]$badUri) } catch { $threw = $true }
        if ($threw) { Ok "Resolve-ReleaseTagFromUri rejected $badUri" } else { Bad "Resolve-ReleaseTagFromUri accepted $badUri" }
    }
    foreach ($badName in @("a$([char]1)b", "bad`nname", "a`0b")) {
        $threw = $false
        try { $null = Test-SafeZipEntryName $badName } catch { $threw = $true }
        if ($threw) { Ok "ZIP entry-name validator rejects control characters" } else { Bad "ZIP entry-name validator accepted control characters" }
    }
    foreach ($badUri in @(
        'http://github.com/Vol4ok-69/CourseProject/releases/tag/v1.0.0',
        'https://github.com:444/Vol4ok-69/CourseProject/releases/tag/v1.0.0',
        'https://user@github.com/Vol4ok-69/CourseProject/releases/tag/v1.0.0',
        'https://github.com/Vol4ok-69/CourseProject/releases/tag/v1.0.0?x=1',
        'https://github.com/Vol4ok-69/CourseProject/releases/tag/v1.0.0#frag'
    )) {
        $threw = $false
        try { $null = Resolve-ReleaseTagFromUri -FinalUri ([Uri]$badUri) } catch { $threw = $true }
        if ($threw) { Ok "Resolve-ReleaseTagFromUri rejected unsafe URI" } else { Bad "Resolve-ReleaseTagFromUri accepted unsafe URI $badUri" }
    }
    $netThrew = $false
    try { $null = Get-LatestReleaseTag -LatestUrl 'http://127.0.0.1:1/unreachable' } catch { $netThrew = $true }
    if ($netThrew) { Ok "Get-LatestReleaseTag handles network error" } else { Bad "Get-LatestReleaseTag did not throw on network error" }
}
finally { Remove-Item $tempBase -Recurse -Force -ErrorAction SilentlyContinue }

Write-Host ""
Write-Host "Windows tests: $script:pass passed, $script:failed failed"
if ($script:failed -gt 0) { exit 1 }
exit 0
