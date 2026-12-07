#!/usr/bin/env bash
# NetScope CLI installer for Linux x64 and macOS arm64.
# Compatible with bash 3.2 (macOS system bash).
set -Eeuo pipefail

REPO="Vol4ok-69/CourseProject"
INSTALL_DIR="${HOME}/.local/opt/netscope"
BIN_DIR="${HOME}/.local/bin"
VERSION=""
FORCE=false
TEMP_DIR=""
TX_ACTIVE=false
RB_FAIL=false
NEW_PLACED=false
OLD_MOVED=false
OLD_VERSION_BACKUP=""
HC_PID=""
PREV_CURRENT_KIND="absent"; PREV_CURRENT_TARGET=""
PREV_BIN_KIND="absent"; PREV_BIN_TARGET=""
RC_FILES=(); RC_PRESENT=(); RC_SNAP=(); RC_TOUCH=()

usage() {
cat <<'EOF'
NetScope CLI Installer for Linux x64 and macOS ARM64
Usage: ./cli_installer.sh [--version <version>] [--install-dir <path>] [--bin-dir <path>] [--force] [-h|--help]
--version      Release version (for example 1.0.0 or v1.0.0)
--install-dir  Application directory (default: ~/.local/opt/netscope)
--bin-dir      Symlink directory (default: ~/.local/bin)
--force        Reinstall a managed version; never overwrite an unmanaged file or link
EOF
}
die(){ printf 'Error: %s\n' "$*" >&2; exit 1; }
while (($#)); do
  case "$1" in
    --version) (($#>=2)) || die "--version requires a value"; VERSION=$2; shift 2;;
    --install-dir) (($#>=2)) || die "--install-dir requires a value"; INSTALL_DIR=$2; shift 2;;
    --bin-dir) (($#>=2)) || die "--bin-dir requires a value"; BIN_DIR=$2; shift 2;;
    --force) FORCE=true; shift;;
    -h|--help) usage; exit 0;;
    *) die "Unknown option '$1'";;
  esac
done

command -v python3 >/dev/null || die "python3 is required for safe archive validation/extraction"
command -v curl >/dev/null || die "curl is required"
[[ -n "${HOME:-}" && -d "$HOME" ]] || die "HOME is not set or is not a directory"

# ---------------------------------------------------------------- path safety
# Every existing component of a managed path must be a real directory (no symlinks).
# $HOME itself may sit behind a symlink (e.g. /home -> /var/home); it is resolved first.
HOME_REAL=$(cd "$HOME" && pwd -P)
canonical_safe_dir() {
  local input=$1 abs part current
  [[ -n "$input" ]] || die "Directory path cannot be empty"
  if [[ "$input" == "~" || "$input" == "~/"* ]]; then input="$HOME${input#\~}"; fi
  [[ "$input" == /* ]] || input="$PWD/$input"
  abs=$(python3 -c 'import os,sys; print(os.path.abspath(sys.argv[1]))' "$input") || die "Cannot normalize path: $input"
  case "$abs" in
    *[\"\$\`\\]*|*$'\n'*) die "Unsupported character in path (quote, \$, backtick, backslash or newline): $abs";;
  esac
  if [[ "$abs" == "$HOME" || "$abs" == "$HOME/"* ]]; then abs="$HOME_REAL${abs#"$HOME"}"; fi
  current=""
  local -a parts
  IFS='/' read -r -a parts <<< "${abs#/}"
  for part in "${parts[@]}"; do
    [[ -n "$part" ]] || continue
    current="$current/$part"
    if [[ -L "$current" ]]; then die "Symlink component is not allowed in managed path: $current"; fi
    if [[ -e "$current" && ! -d "$current" ]]; then die "Path component is not a directory: $current"; fi
  done
  printf '%s\n' "$abs"
}

INSTALL_DIR=$(canonical_safe_dir "$INSTALL_DIR")
BIN_DIR=$(canonical_safe_dir "$BIN_DIR")
case "$(uname -s):$(uname -m)" in
  Linux:x86_64) ASSET=NetScope-linux-x64.tar.gz;;
  Darwin:arm64) ASSET=NetScope-osx-arm64.tar.gz;;
  *) die "Unsupported platform. Supported: Linux x86_64 and macOS arm64";;
esac
resolve_release_tag_from_url() {
  local final_url="$1"
  local tag=""
  if [[ "$final_url" =~ ^https://github\.com/${REPO}/releases/tag/(v[0-9]+\.[0-9]+\.[0-9]+([.-][A-Za-z0-9.-]+)?)$ ]]; then
    tag="${BASH_REMATCH[1]}"
  else
    die "Unexpected or invalid release redirect URL: $final_url"
  fi
  printf '%s\n' "$tag"
}

get_latest_release_tag() {
  local latest_url="https://github.com/${REPO}/releases/latest"
  local final_url
  final_url=$(curl -fsSL -o /dev/null -w '%{url_effective}' --connect-timeout 15 --max-time 60 -H 'User-Agent: NetScope-CLI-Installer' "$latest_url") || die "Could not resolve latest release from $latest_url"
  resolve_release_tag_from_url "$final_url"
}

if [[ -n "$VERSION" ]]; then
  [[ "$VERSION" =~ ^v?[0-9]+\.[0-9]+\.[0-9]+([.-][A-Za-z0-9.-]+)?$ ]] || die "Invalid version format: $VERSION"
  TAG=${VERSION#v}; TAG="v$TAG"
else
  TAG="$(get_latest_release_tag)"
fi
[[ "$TAG" =~ ^v[0-9]+\.[0-9]+\.[0-9]+([.-][A-Za-z0-9.-]+)?$ ]] || die "GitHub returned an invalid release tag"
case "$BIN_DIR/" in "$INSTALL_DIR"/*) die "BIN_DIR must be outside INSTALL_DIR";; esac
case "$INSTALL_DIR/" in "$BIN_DIR"/*) die "INSTALL_DIR must be outside BIN_DIR";; esac

mkdir -p -- "$INSTALL_DIR" "$BIN_DIR" "$INSTALL_DIR/versions"
INSTALL_DIR=$(canonical_safe_dir "$INSTALL_DIR")
BIN_DIR=$(canonical_safe_dir "$BIN_DIR")
VERSION_DIR="$INSTALL_DIR/versions/$TAG"; CURRENT_LINK="$INSTALL_DIR/current"; TARGET_BIN="$BIN_DIR/netscope"
[[ ! -L "$INSTALL_DIR/versions" ]] || die "Symlink detected in installation structure"

# The command link may only be our own managed symlink.
if [[ -e "$TARGET_BIN" && ! -L "$TARGET_BIN" ]]; then die "Refusing to overwrite unmanaged file: $TARGET_BIN"; fi
if [[ -L "$TARGET_BIN" ]]; then
  t=$(readlink "$TARGET_BIN") || die "Cannot read existing netscope symlink"
  case "$t" in
    "$CURRENT_LINK/NetScope.Cli"|"$INSTALL_DIR/versions/"*"/NetScope.Cli") ;;
    *) die "Refusing to replace unmanaged/external symlink: $TARGET_BIN -> $t";;
  esac
fi
# 'current' may only be a symlink that points inside versions/.
CURRENT_REAL=""
if [[ -L "$CURRENT_LINK" ]]; then
  current_target=$(readlink "$CURRENT_LINK") || die "Cannot inspect current symlink"
  CURRENT_REAL=$(python3 - "$CURRENT_LINK" "$current_target" "$INSTALL_DIR/versions" <<'PYLINK'
import os,sys
link,target,versions=sys.argv[1:]
if not os.path.isabs(target): target=os.path.join(os.path.dirname(link),target)
resolved=os.path.realpath(target)
root=os.path.realpath(versions)
if os.path.commonpath([root,resolved]) != root: raise SystemExit(2)
print(resolved)
PYLINK
  ) || die "Refusing to replace unmanaged/external current symlink: $CURRENT_LINK -> $current_target"
elif [[ -e "$CURRENT_LINK" ]]; then
  die "Refusing to replace unmanaged current path: $CURRENT_LINK"
fi
[[ ! -L "$VERSION_DIR" ]] || die "Version directory cannot be a symlink: $VERSION_DIR"

# ---------------------------------------------------------------- helpers
# Atomic symlink replacement (rename over the old link; never writes inside a linked directory).
swap_link() {
  python3 - "$1" "$2" <<'PYSWAP'
import os,sys
target,link=sys.argv[1:]
tmp="%s.tmp-%d" % (link, os.getpid())
try: os.unlink(tmp)
except FileNotFoundError: pass
os.symlink(target,tmp)
os.replace(tmp,link)
PYSWAP
}
# Runs "<exe> --help" with a 20 s limit. Polls so a pending signal trap is never delayed for long.
health_check() {
  local i
  "$1" --help >/dev/null 2>&1 &
  HC_PID=$!
  for ((i=0; i<200; i++)); do kill -0 "$HC_PID" 2>/dev/null || break; sleep 0.1; done
  if kill -0 "$HC_PID" 2>/dev/null; then kill "$HC_PID" 2>/dev/null || true; wait "$HC_PID" 2>/dev/null || true; HC_PID=""; return 1; fi
  local rc=0; wait "$HC_PID" || rc=$?; HC_PID=""; return "$rc"
}

# Idempotence: the version is installed and healthy -> only make sure links point at it.
if [[ -d "$VERSION_DIR" && "$FORCE" == false ]]; then
  if [[ -f "$VERSION_DIR/.netscope-manifest" && -x "$VERSION_DIR/NetScope.Cli" ]] &&
     grep -Fxq 'app=NetScope CLI' "$VERSION_DIR/.netscope-manifest" &&
     grep -Fxq "version=$TAG" "$VERSION_DIR/.netscope-manifest" &&
     health_check "$VERSION_DIR/NetScope.Cli"; then
    VERSION_REAL=$(cd "$VERSION_DIR" && pwd -P)
    if [[ "$CURRENT_REAL" == "$VERSION_REAL" && -L "$TARGET_BIN" && "$(readlink "$TARGET_BIN")" == "$CURRENT_LINK/NetScope.Cli" ]]; then
      printf 'NetScope CLI %s is already installed and healthy.\n' "$TAG"; exit 0
    fi
    # Installed, but not the active version (or a link is missing): switch to it.
    old_cur=""; [[ -L "$CURRENT_LINK" ]] && old_cur=$(readlink "$CURRENT_LINK")
    old_bin=""; [[ -L "$TARGET_BIN" ]] && old_bin=$(readlink "$TARGET_BIN")
    swap_link "$VERSION_DIR" "$CURRENT_LINK"
    swap_link "$CURRENT_LINK/NetScope.Cli" "$TARGET_BIN"
    if ! health_check "$TARGET_BIN"; then
      if [[ -n "$old_cur" ]]; then swap_link "$old_cur" "$CURRENT_LINK"; else rm -f -- "$CURRENT_LINK"; fi
      if [[ -n "$old_bin" ]]; then swap_link "$old_bin" "$TARGET_BIN"; else rm -f -- "$TARGET_BIN"; fi
      die "Health check failed after switching to $TAG; previous links restored"
    fi
    printf 'NetScope CLI %s was already installed; it is now the active version.\n' "$TAG"; exit 0
  fi
  die "Existing version directory is incomplete or unhealthy; use --force to replace it"
fi

# ---------------------------------------------------------------- cleanup / rollback
snapshot_link(){ local p=$1 kindvar=$2 targetvar=$3; if [[ -L "$p" ]]; then printf -v "$kindvar" symlink; printf -v "$targetvar" '%s' "$(readlink "$p")"; else printf -v "$kindvar" absent; printf -v "$targetvar" ''; fi; }
restore_link(){ local link=$1 kind=$2 target=$3; if [[ "$kind" == symlink ]]; then swap_link "$target" "$link" || RB_FAIL=true; else rm -f -- "$link" || RB_FAIL=true; fi; }
rollback() {
  set +e
  restore_link "$CURRENT_LINK" "$PREV_CURRENT_KIND" "$PREV_CURRENT_TARGET"
  restore_link "$TARGET_BIN" "$PREV_BIN_KIND" "$PREV_BIN_TARGET"
  if [[ "$NEW_PLACED" == true && -e "$VERSION_DIR" ]]; then rm -rf -- "$VERSION_DIR" || RB_FAIL=true; fi
  if [[ "$OLD_MOVED" == true && -d "$OLD_VERSION_BACKUP" ]]; then mv -- "$OLD_VERSION_BACKUP" "$VERSION_DIR" || RB_FAIL=true; fi
  local i
  for ((i=0; i<${#RC_FILES[@]}; i++)); do
    [[ "${RC_TOUCH[$i]}" == true ]] || continue
    if [[ "${RC_PRESENT[$i]}" == true ]]; then cat -- "${RC_SNAP[$i]}" > "${RC_FILES[$i]}" || RB_FAIL=true; else rm -f -- "${RC_FILES[$i]}"; fi
  done
}
# Single exit path: runs on success, on errors (set -e / die) and on INT/TERM/HUP.
finish() {
  local rc=$?
  trap '' INT TERM HUP
  trap - EXIT
  set +e
  if [[ -n "$HC_PID" ]]; then kill "$HC_PID" 2>/dev/null; fi
  if [[ "$TX_ACTIVE" == true ]]; then
    echo "Installation interrupted or failed - rolling back..." >&2
    rollback
    if [[ "$RB_FAIL" == true ]]; then
      echo "CRITICAL: rollback incomplete. Backup of the previous version is kept in: $TEMP_DIR" >&2
      echo "          Inspect $INSTALL_DIR and $BIN_DIR" >&2
      exit "${rc:-1}"
    fi
  fi
  if [[ -n "$TEMP_DIR" && -d "$TEMP_DIR" ]]; then rm -rf -- "$TEMP_DIR"; fi
  exit "$rc"
}
trap finish EXIT
trap 'exit 130' INT
trap 'exit 143' TERM
trap 'exit 129' HUP

# Work area lives next to the installation so every move below is an atomic same-filesystem rename.
TEMP_DIR=$(mktemp -d "$INSTALL_DIR/.tmp.XXXXXX")
CURL=(curl -fsSL --connect-timeout 15 --max-time 600 -H 'User-Agent: NetScope-CLI-Installer')
"${CURL[@]}" "https://github.com/$REPO/releases/download/$TAG/SHA256SUMS.txt" -o "$TEMP_DIR/SHA256SUMS.txt" || die "Failed to download checksums"
"${CURL[@]}" "https://github.com/$REPO/releases/download/$TAG/$ASSET" -o "$TEMP_DIR/$ASSET" || die "Failed to download archive"
EXPECTED=$(awk -v f="$ASSET" '$2==f || $2=="*"f {print toupper($1); exit}' "$TEMP_DIR/SHA256SUMS.txt")
[[ "$EXPECTED" =~ ^[A-F0-9]{64}$ ]] || die "Missing or invalid SHA256 entry"
if command -v sha256sum >/dev/null; then ACTUAL=$(sha256sum "$TEMP_DIR/$ASSET" | awk '{print toupper($1)}'); else ACTUAL=$(shasum -a 256 "$TEMP_DIR/$ASSET" | awk '{print toupper($1)}'); fi
[[ "$ACTUAL" == "$EXPECTED" ]] || die "SHA256 mismatch"

# Validate and extract in one streaming pass into a private staging directory.
mkdir "$TEMP_DIR/stage"
python3 - "$TEMP_DIR/$ASSET" "$TEMP_DIR/stage" <<'PY' || die "Archive rejected"
import os, sys, tarfile, unicodedata
archive, dest = sys.argv[1:]
MAX_ENTRIES, MAX_ENTRY, MAX_TOTAL = 1000, 100*1024*1024, 250*1024*1024
root = os.path.realpath(dest)
def fail(msg): raise SystemExit("Unsafe archive: " + msg)
def key(p): return unicodedata.normalize("NFC", p).casefold()   # case/normalization-insensitive (macOS APFS)
files, explicit_dirs, all_dirs = set(), set(), set()
count = total = 0
try:
    tf = tarfile.open(archive, "r:gz")
except Exception as e:
    raise SystemExit("Cannot open archive: %s" % e)
with tf:
    try:
        for m in tf:
            count += 1
            if count > MAX_ENTRIES: fail("too many entries (limit %d)" % MAX_ENTRIES)
            name = m.name
            if "\x00" in name or "\\" in name or any(ord(c) < 32 for c in name): fail("control or backslash character in %r" % name)
            if name.startswith("/"): fail("absolute path %r" % name)
            parts = [p for p in name.split("/") if p not in ("", ".")]   # tolerate './x' and a bare '.' root entry
            if any(p == ".." for p in parts): fail("path traversal in %r" % name)
            if not (m.isfile() or m.isdir()): fail("links and special entries are forbidden: %r" % name)
            if not parts:
                if m.isdir(): continue
                fail("empty path")
            rel = "/".join(parts)
            target = os.path.realpath(os.path.join(root, rel))
            if os.path.commonpath([root, target]) != root: fail("path escapes staging: %r" % name)
            k = key(rel)
            ancestors = ["/".join(parts[:i]) for i in range(1, len(parts))]
            for a in ancestors:
                if key(a) in files: fail("file/directory collision at %r" % a)
            if m.isdir():
                if k in explicit_dirs: fail("duplicate directory entry %r" % rel)
                if k in files: fail("file/directory collision at %r" % rel)
                explicit_dirs.add(k); all_dirs.add(k)
                for a in ancestors: all_dirs.add(key(a))
                os.makedirs(target, mode=0o755, exist_ok=True)
                continue
            if k in files: fail("duplicate file entry %r" % rel)
            if k in all_dirs: fail("file/directory collision at %r" % rel)
            files.add(k)
            for a in ancestors: all_dirs.add(key(a))
            if m.size > MAX_ENTRY: fail("entry too large: %r" % rel)
            os.makedirs(os.path.dirname(target), mode=0o755, exist_ok=True)
            mode = 0o755 if (m.mode & 0o111) else 0o644
            src = tf.extractfile(m)
            fd = os.open(target, os.O_WRONLY | os.O_CREAT | os.O_EXCL | getattr(os, "O_NOFOLLOW", 0), mode)
            with os.fdopen(fd, "wb") as out:
                size = 0
                while True:
                    chunk = src.read(65536)
                    if not chunk: break
                    size += len(chunk); total += len(chunk)
                    if size > MAX_ENTRY or total > MAX_TOTAL: fail("uncompressed size exceeds limit")
                    out.write(chunk)
            os.chmod(target, mode)
    except SystemExit: raise
    except Exception as e:
        raise SystemExit("Archive error: %s" % e)
if count == 0: raise SystemExit("Empty archive")
PY
[[ -f "$TEMP_DIR/stage/NetScope.Cli" && ! -L "$TEMP_DIR/stage/NetScope.Cli" ]] || die "Archive does not contain NetScope.Cli"
chmod 0755 "$TEMP_DIR/stage/NetScope.Cli"
printf 'app=NetScope CLI\nversion=%s\nsha256=%s\n' "$TAG" "$ACTUAL" > "$TEMP_DIR/stage/.netscope-manifest"

# ---------------------------------------------------------------- shell startup files
SHELL_NAME=$(basename "${SHELL:-}")
RC_FILES=("$HOME/.bashrc" "$HOME/.zshrc"); RC_CREATE=(false false)
if [[ "$SHELL_NAME" == bash ]]; then RC_CREATE[0]=true; fi
if [[ "$SHELL_NAME" == zsh ]]; then RC_CREATE[1]=true; fi
if [[ "$(uname -s)" == Darwin ]]; then
  RC_FILES+=("$HOME/.bash_profile"); RC_CREATE+=("$([[ "$SHELL_NAME" == bash ]] && echo true || echo false)")
  RC_CREATE[0]=false   # macOS login shells read .bash_profile, not .bashrc
fi
for ((i=0; i<${#RC_FILES[@]}; i++)); do
  f=${RC_FILES[$i]}; RC_TOUCH[$i]=false; RC_PRESENT[$i]=false; RC_SNAP[$i]=""
  if [[ -f "$f" ]]; then
    RC_PRESENT[$i]=true; RC_TOUCH[$i]=true; RC_SNAP[$i]="$TEMP_DIR/rc$i.snapshot"; cp -p -- "$f" "${RC_SNAP[$i]}"
  elif [[ -e "$f" ]]; then
    :   # not a regular file: leave alone
  elif [[ "${RC_CREATE[$i]}" == true ]]; then
    RC_TOUCH[$i]=true
  fi
done
snapshot_link "$CURRENT_LINK" PREV_CURRENT_KIND PREV_CURRENT_TARGET
snapshot_link "$TARGET_BIN" PREV_BIN_KIND PREV_BIN_TARGET

add_path_block(){
  local f=$1 start='# >>> NetScope CLI >>>' end='# <<< NetScope CLI <<<' sc ec sl el tmp body
  [[ -f "$f" ]] || : > "$f"
  sc=$(grep -Fxc "$start" "$f" || true); ec=$(grep -Fxc "$end" "$f" || true)
  if [[ "$sc" == 0 && "$ec" == 0 ]]; then
    printf '\n%s\nexport PATH="%s:$PATH"\n%s\n' "$start" "$BIN_DIR" "$end" >> "$f"; return 0
  fi
  [[ "$sc" == 1 && "$ec" == 1 ]] || { echo "Malformed NetScope markers in $f" >&2; return 1; }
  sl=$(grep -Fxn "$start" "$f" | cut -d: -f1); el=$(grep -Fxn "$end" "$f" | cut -d: -f1)
  (( sl < el )) || { echo "Misordered NetScope markers in $f" >&2; return 1; }
  body=$(awk -v s="$sl" -v e="$el" 'NR>s && NR<e' "$f")
  if [[ "$body" != "export PATH=\"$BIN_DIR:\$PATH\"" ]]; then
    tmp="$TEMP_DIR/rc.edit"
    awk -v s="$start" -v e="$end" -v p="$BIN_DIR" '$0==s{print;print "export PATH=\"" p ":$PATH\"";skip=1;next} $0==e{skip=0;print;next} !skip{print}' "$f" > "$tmp"
    cat "$tmp" > "$f"; rm -f "$tmp"     # write through (keeps symlinked dotfiles intact)
  fi
  return 0
}

# ---------------------------------------------------------------- transaction
TX_ACTIVE=true
if [[ -e "$VERSION_DIR" ]]; then
  [[ -d "$VERSION_DIR" && ! -L "$VERSION_DIR" ]] || die "Version target is not a regular directory"
  OLD_VERSION_BACKUP="$TEMP_DIR/old-version"
  mv -- "$VERSION_DIR" "$OLD_VERSION_BACKUP"
  OLD_MOVED=true
fi
mv -- "$TEMP_DIR/stage" "$VERSION_DIR"
NEW_PLACED=true
swap_link "$VERSION_DIR" "$CURRENT_LINK"
swap_link "$CURRENT_LINK/NetScope.Cli" "$TARGET_BIN"
health_check "$TARGET_BIN" || die "Installed executable failed its health check"
PATH_UPDATED=false
for ((i=0; i<${#RC_FILES[@]}; i++)); do
  [[ "${RC_TOUCH[$i]}" == true ]] || continue
  add_path_block "${RC_FILES[$i]}" || die "Could not update ${RC_FILES[$i]}"
  PATH_UPDATED=true
done
TX_ACTIVE=false
printf 'NetScope CLI %s installed successfully at %s\n' "$TAG" "$VERSION_DIR"
if [[ "$PATH_UPDATED" == true ]]; then
  printf 'Restart your shell or run: export PATH="%s:$PATH"\n' "$BIN_DIR"
else
  printf 'Add %s to your PATH to use the "netscope" command.\n' "$BIN_DIR"
fi
