#!/usr/bin/env bash
# Runtime tests for cli_installer.sh / cli_uninstaller.sh (Linux x64, offline: curl is faked).
# Usage: bash tests/test_linux_installers.sh
set -u
HERE="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
INST="$HERE/cli_installer.sh"; UNINST="$HERE/cli_uninstaller.sh"
W=$(mktemp -d); trap 'rm -rf "$W"' EXIT
PASS=0; FAILN=0
pass(){ PASS=$((PASS+1)); echo "PASS: $1"; }
fail(){ FAILN=$((FAILN+1)); echo "FAIL: $1"; }
check(){ local name=$1; shift; if "$@"; then pass "$name"; else fail "$name"; fi; }
nocheck(){ local name=$1; shift; if "$@" >/dev/null 2>&1; then fail "$name"; else pass "$name"; fi; }

# ---- fake curl: URL basename -> $REL/$TAGDIR/<basename>
mkdir -p "$W/bin" "$W/rel"
cat > "$W/bin/curl" <<'EOF'
#!/usr/bin/env bash
out=""; url=""; write_fmt=""
while (($#)); do case "$1" in -o) out=$2; shift 2;; -w) write_fmt=$2; shift 2;; -H|--connect-timeout|--max-time) shift 2;; -*) shift;; *) url=$1; shift;; esac; done
if [[ "$url" == *"/releases/latest" ]]; then
  [[ "${FAKE_LATEST_FAIL:-0}" == "1" ]] && { echo "fake curl: simulated network error" >&2; exit 22; }
  effective="${FAKE_LATEST_URL:-https://github.com/Vol4ok-69/CourseProject/releases/tag/v1.0.0}"
  if [[ "$write_fmt" == *"%{url_effective}"* ]]; then printf '%s' "$effective"; fi
  exit 0
fi
tag=$(echo "$url" | sed -n 's#.*/download/\(v[^/]*\)/.*#\1#p')
src="$REL/$tag/$(basename "$url")"
[[ -f "$src" ]] || { echo "fake curl: missing $src" >&2; exit 22; }
if [[ -n "$out" ]]; then cp "$src" "$out"; else cat "$src"; fi
EOF
chmod +x "$W/bin/curl"
export PATH="$W/bin:$PATH" REL="$W/rel" SHELL=/bin/bash

# make_release <tag> <variant>; variants: plain dotslash badhealth hang
make_release() {
  local tag=$1 variant=${2:-plain} d="$W/rel/$1" s; s=$(mktemp -d); mkdir -p "$d" "$s/sub"
  local hang=""; [[ "$variant" == hang ]] && hang='[ -e "$HANGFILE" ] && sleep 30'
  local rc=0; [[ "$variant" == badhealth ]] && rc=1
  printf '#!/bin/sh\nif [ "$1" = "--help" ]; then %s\n exit %s; fi\necho %s\n' "$hang" "$rc" "$tag" > "$s/NetScope.Cli"
  chmod +x "$s/NetScope.Cli"; echo data > "$s/sub/lib.dat"
  printf '#!/bin/sh\necho helper\n' > "$s/sub/helper"; chmod +x "$s/sub/helper"
  if [[ "$variant" == dotslash ]]; then tar -czf "$d/NetScope-linux-x64.tar.gz" -C "$s" .
  else tar -czf "$d/NetScope-linux-x64.tar.gz" -C "$s" NetScope.Cli sub; fi
  seal "$tag"; rm -rf "$s"
}
seal(){ local d="$W/rel/$1"; echo "$(sha256sum "$d/NetScope-linux-x64.tar.gz" | cut -d' ' -f1)  NetScope-linux-x64.tar.gz" > "$d/SHA256SUMS.txt"; }
# evil_release <tag> <python snippet building the tar with variable tf>
evil_release() {
  local tag=$1 d="$W/rel/$1"; mkdir -p "$d"
  python3 - "$d/NetScope-linux-x64.tar.gz" "$2" <<'PY'
import sys,tarfile,io
path,code=sys.argv[1:]
def add(tf,name,data=b"x",mode=0o755,typ=tarfile.REGTYPE,link=""):
    ti=tarfile.TarInfo(name); ti.size=len(data) if typ==tarfile.REGTYPE else 0; ti.mode=mode; ti.type=typ; ti.linkname=link
    tf.addfile(ti, io.BytesIO(data) if typ==tarfile.REGTYPE else None)
with tarfile.open(path,"w:gz") as tf: exec(code)
PY
  seal "$tag"
}
newhome(){ H="$W/home$1"; rm -rf "$H"; mkdir -p "$H"; echo "# my bashrc" > "$H/.bashrc"; }
inst(){ TAGDIR=$1 HOME="$H" bash "$INST" --version "$2" "${@:3}" >"$W/out.txt" 2>&1; }
inst_latest(){ HOME="$H" bash "$INST" "$@" >"$W/out.txt" 2>&1; }
uninst(){ HOME="$H" bash "$UNINST" "$@" >"$W/out.txt" 2>&1; }
N(){ echo "$H/.local/opt/netscope"; }
cur(){ basename "$(readlink "$(N)/current")"; }
runs(){ HOME="$H" "$H/.local/bin/netscope" 2>/dev/null; }

# ---------------------------------------------------------------- 1. static
check "bash syntax (installer)" bash -n "$INST"
check "bash syntax (uninstaller)" bash -n "$UNINST"
newhome a
nocheck "invalid --version rejected" bash -c "HOME='$H' bash '$INST' --version ../../evil"
nocheck "invalid --version (shell chars) rejected" bash -c "HOME='$H' bash '$INST' --version '1.0.0;id'"
nocheck "bin-dir with \$ rejected" bash -c "HOME='$H' bash '$INST' --version 1.0.0 --bin-dir '$H/a\$b'"

# ---------------------------------------------------------------- 1b. latest-release redirect resolution
make_release v1.0.0
newhome latest
FAKE_LATEST_URL="https://github.com/Vol4ok-69/CourseProject/releases/tag/v1.0.0" inst_latest
check "latest: valid GitHub redirect installs resolved release" test $? -eq 0
check "latest: resolved version is active" test "$(runs)" = v1.0.0

newhome latest_bad
FAKE_LATEST_URL="https://evil.example/Vol4ok-69/CourseProject/releases/tag/v1.0.0" nocheck "latest: rejects foreign redirect host" inst_latest
FAKE_LATEST_URL="https://github.com/Vol4ok-69/CourseProject/releases/v1.0.0" nocheck "latest: rejects unexpected redirect path" inst_latest
FAKE_LATEST_URL="https://github.com/Vol4ok-69/CourseProject/releases/tag/v1.0.0?download=1" nocheck "latest: rejects query string" inst_latest
FAKE_LATEST_URL="https://github.com/Vol4ok-69/CourseProject/releases/tag/not-a-version" nocheck "latest: rejects invalid tag" inst_latest
FAKE_LATEST_FAIL=1 nocheck "latest: reports network failure" inst_latest
unset FAKE_LATEST_FAIL FAKE_LATEST_URL

newhome explicit_bypass
FAKE_LATEST_FAIL=1 inst v1.0.0 1.0.0
check "explicit --version bypasses latest lookup" test $? -eq 0
unset FAKE_LATEST_FAIL

# ---------------------------------------------------------------- 2. fresh install / update / force / switch back
make_release v1.0.0; make_release v1.1.0
newhome 1
inst v1.0.0 1.0.0; check "fresh install exits 0" test $? -eq 0
check "fresh: current -> v1.0.0" test "$(cur)" = v1.0.0
check "fresh: netscope runs" test "$(runs)" = v1.0.0
check "fresh: helper keeps exec bit" test -x "$(N)/versions/v1.0.0/sub/helper"
check "fresh: .bashrc block added once" test "$(grep -c '>>> NetScope CLI' "$H/.bashrc")" = 1
nocheck "fresh: .zshrc NOT created for bash user" test -e "$H/.zshrc"
inst v1.0.0 1.0.0; check "re-run is idempotent (exit 0)" test $? -eq 0
check "re-run says already installed" grep -q "already installed" "$W/out.txt"
check ".bashrc block still single after re-run" test "$(grep -c '>>> NetScope CLI' "$H/.bashrc")" = 1

inst v1.1.0 1.1.0; check "UPDATE to v1.1.0 exits 0" test $? -eq 0
check "update: current -> v1.1.0" test "$(cur)" = v1.1.0
check "update: netscope runs new version" test "$(runs)" = v1.1.0
check "update: no stray link inside old version" test ! -e "$(N)/versions/v1.0.0/v1.1.0"
check "update: old version kept" test -x "$(N)/versions/v1.0.0/NetScope.Cli"
inst v1.1.0 1.1.0 --force; check "--force reinstall exits 0" test $? -eq 0
check "--force: still v1.1.0 and runs" test "$(cur)/$(runs)" = v1.1.0/v1.1.0
inst v1.0.0 1.0.0; check "switch back to installed v1.0.0 (no --force)" test "$(cur)" = v1.0.0
check "switch back: netscope runs v1.0.0" test "$(runs)" = v1.0.0
check "no work dirs left behind" test -z "$(ls -A "$(N)" | grep '^\.tmp\.')"

# ---------------------------------------------------------------- 3. archive hardening
make_release v2.0.0 dotslash
newhome 2; inst v2.0.0 2.0.0
check "tar made with 'tar -C dir .' (./ prefix) installs" test "$(runs)" = v2.0.0
check "dotslash tar: nested exec bit kept" test -x "$(N)/versions/v2.0.0/sub/helper"

evil_release v3.0.0 'add(tf,"NetScope.Cli"); add(tf,"NetScope.Cli")'
newhome 3; nocheck "duplicate file entries rejected" inst v3.0.0 3.0.0
evil_release v3.0.1 'add(tf,"NetScope.Cli"); add(tf,"NETSCOPE.CLI")'
nocheck "case-insensitive duplicates rejected" inst v3.0.1 3.0.1
evil_release v3.0.2 'add(tf,"NetScope.Cli"); add(tf,"d",typ=tarfile.DIRTYPE); add(tf,"d",typ=tarfile.DIRTYPE)'
nocheck "duplicate directory entries rejected" inst v3.0.2 3.0.2
evil_release v3.0.3 'add(tf,"NetScope.Cli"); add(tf,"a/b"); add(tf,"a")'
nocheck "file/dir collision rejected" inst v3.0.3 3.0.3
evil_release v3.0.4 'add(tf,"NetScope.Cli"); add(tf,"../evil")'
nocheck "path traversal rejected" inst v3.0.4 3.0.4
evil_release v3.0.5 'add(tf,"NetScope.Cli"); add(tf,"l",typ=tarfile.SYMTYPE,link="/etc")'
nocheck "symlink entry rejected" inst v3.0.5 3.0.5
evil_release v3.0.6 'add(tf,"NetScope.Cli"); add(tf,"h",typ=tarfile.LNKTYPE,link="NetScope.Cli")'
nocheck "hardlink entry rejected" inst v3.0.6 3.0.6
evil_release v3.0.7 'add(tf,"NetScope.Cli")
for i in range(1001): add(tf,"f%d"%i)'
nocheck "too many entries rejected" inst v3.0.7 3.0.7
evil_release v3.0.8 'add(tf,"x")'
nocheck "archive without NetScope.Cli rejected" inst v3.0.8 3.0.8
check "rejected archives leave no install/links" test ! -e "$(N)/current" -a ! -e "$H/.local/bin/netscope"
mkdir -p "$W/rel/v3.0.9"; cp "$W/rel/v1.0.0/NetScope-linux-x64.tar.gz" "$W/rel/v3.0.9/"; echo "$(printf '0%.0s' {1..64})  NetScope-linux-x64.tar.gz" > "$W/rel/v3.0.9/SHA256SUMS.txt"
nocheck "SHA256 mismatch rejected" inst v3.0.9 3.0.9

# ---------------------------------------------------------------- 4. rollback
make_release v4.0.0 badhealth
newhome 4; inst v1.0.0 1.0.0
nocheck "update with failing health check fails" inst v4.0.0 4.0.0
check "failed update: current still v1.0.0" test "$(cur)" = v1.0.0
check "failed update: old version still runs" test "$(runs)" = v1.0.0
check "failed update: bad version dir removed" test ! -e "$(N)/versions/v4.0.0"
check "failed update: .bashrc untouched block count" test "$(grep -c '>>> NetScope CLI' "$H/.bashrc")" = 1

make_release v5.0.0 hang
newhome 5; inst v1.0.0 1.0.0
before=$(cat "$H/.bashrc")
touch "$W/hang"
( TAGDIR=v5.0.0 HOME="$H" HANGFILE="$W/hang" bash "$INST" --version 5.0.0 >"$W/out.txt" 2>&1 ) &
BG=$!
for _ in 1 2 3 4 5 6 7 8 9 10 11 12 13 14 15 16 17 18 19 20; do sleep 0.3; [[ "$(cur)" == v5.0.0 ]] && break; done
check "(precondition) transaction reached the health check" test "$(cur)" = v5.0.0
INSTPID=$(pgrep -P "$BG" -f "cli_installer.sh" | head -1); INSTPID=${INSTPID:-$BG}
kill -TERM "$INSTPID" 2>/dev/null; wait "$BG" 2>/dev/null
check "SIGTERM: rolled back to v1.0.0" test "$(cur)" = v1.0.0
check "SIGTERM: netscope runs v1.0.0" test "$(runs)" = v1.0.0
check "SIGTERM: half-installed version removed" test ! -e "$(N)/versions/v5.0.0"
check "SIGTERM: work dir cleaned" test -z "$(ls -A "$(N)" | grep '^\.tmp\.')"
check "SIGTERM: shell rc unchanged" test "$(cat "$H/.bashrc")" = "$before"
check "SIGTERM: installer process has exited" bash -c "! kill -0 $INSTPID 2>/dev/null"

# ---------------------------------------------------------------- 5. environment
newhome 6; echo x > "$H/zz"; mkdir -p "$H/.local/bin"; echo "mine" > "$H/.local/bin/netscope"
nocheck "refuses to overwrite unmanaged ~/.local/bin/netscope" inst v1.0.0 1.0.0
check "unmanaged file untouched" test "$(cat "$H/.local/bin/netscope")" = mine

REAL="$W/realhome"; rm -rf "$REAL" "$W/linkhome"; mkdir -p "$REAL"; ln -s "$REAL" "$W/linkhome"; H="$W/linkhome"
inst v1.0.0 1.0.0; check "HOME behind a symlink (e.g. /home -> /var/home) works" test "$(runs)" = v1.0.0
check "SHELL=zsh and no .zshrc: .zshrc created" bash -c "SHELL=/bin/zsh TAGDIR=v1.1.0 HOME='$H' bash '$INST' --version 1.1.0 >/dev/null 2>&1 && test -f '$H/.zshrc'"

# ---------------------------------------------------------------- 6. uninstaller
newhome 7; printf 'line1\n\nline3\n' > "$H/.bashrc"
inst v1.0.0 1.0.0; inst v1.1.0 1.1.0
mkdir -p "$(N)/versions/user-data"; echo keep > "$(N)/versions/user-data/f"
uninst; check "uninstall exits 0" test $? -eq 0
check "uninstall: link removed" test ! -e "$H/.local/bin/netscope" -a ! -L "$H/.local/bin/netscope"
check "uninstall: managed versions removed" test ! -e "$(N)/versions/v1.0.0" -a ! -e "$(N)/versions/v1.1.0"
check "uninstall: foreign data preserved" test "$(cat "$(N)/versions/user-data/f")" = keep
check "uninstall: .bashrc restored byte-for-byte" test "$(cat "$H/.bashrc")" = "$(printf 'line1\n\nline3')"
check "uninstall: no backup dirs left in HOME" test -z "$(ls -A "$H" | grep netscope-uninstall)"

newhome 8; mkdir -p "$H/dot"; printf 'export A=1\n' > "$H/dot/bashrc"; rm -f "$H/.bashrc"; ln -s "$H/dot/bashrc" "$H/.bashrc"
inst v1.0.0 1.0.0
check "install keeps symlinked .bashrc a symlink" test -L "$H/.bashrc"
uninst; check "uninstall keeps symlinked .bashrc a symlink" test -L "$H/.bashrc"
check "uninstall cleans block in symlink target" test "$(cat "$H/dot/bashrc")" = "export A=1"

newhome 9; inst v1.0.0 1.0.0; rm "$H/.local/bin/netscope"; echo mine > "$H/.local/bin/netscope"
uninst; check "uninstall keeps unmanaged bin file" test "$(cat "$H/.local/bin/netscope")" = mine
newhome 10; inst v1.0.0 1.0.0; sed -i 's/^# <<< NetScope CLI <<<$//' "$H/.bashrc"
nocheck "uninstall refuses broken markers" uninst
check "broken markers: nothing was removed" test -e "$(N)/versions/v1.0.0/NetScope.Cli"
newhome 11; inst v1.0.0 1.0.0; uninst --install-dir "$H/other"; check "uninstall of a different dir leaves install alone" test "$(runs)" = v1.0.0

echo; echo "Linux tests: $PASS passed, $FAILN failed"
[[ $FAILN -eq 0 ]]
