#!/usr/bin/env bash
# NetScope CLI uninstaller for Linux x64 and macOS arm64.
# Compatible with bash 3.2 (macOS system bash).
set -Eeuo pipefail

INSTALL_DIR="${HOME}/.local/opt/netscope"
BIN_DIR="${HOME}/.local/bin"
START_MARK='# >>> NetScope CLI >>>'
END_MARK='# <<< NetScope CLI <<<'
BACKUP_DIR=""
PATH_TX=false

usage(){ cat <<'EOF'
NetScope CLI Uninstaller
Usage: ./cli_uninstaller.sh [--install-dir <path>] [--bin-dir <path>] [-h|--help]
Configuration and system credentials are preserved.
EOF
}
die(){ echo "Error: $*" >&2; exit 1; }
while (($#)); do
  case "$1" in
    --install-dir) (($#>=2)) || die "--install-dir requires a value"; INSTALL_DIR=$2; shift 2;;
    --bin-dir) (($#>=2)) || die "--bin-dir requires a value"; BIN_DIR=$2; shift 2;;
    -h|--help) usage; exit 0;;
    *) die "Unknown option: $1";;
  esac
done
command -v python3 >/dev/null || die "python3 is required"
[[ -n "${HOME:-}" && -d "$HOME" ]] || die "HOME is not set or is not a directory"
HOME_REAL=$(cd "$HOME" && pwd -P)

# Reject symlinks in every existing component ($HOME itself may be behind a symlink).
canonical_safe_dir() {
  local input=$1 abs part current
  [[ -n "$input" ]] || die "Directory path cannot be empty"
  if [[ "$input" == "~" || "$input" == "~/"* ]]; then input="$HOME${input#\~}"; fi
  [[ "$input" == /* ]] || input="$PWD/$input"
  abs=$(python3 -c 'import os,sys; print(os.path.abspath(sys.argv[1]))' "$input") || die "Cannot normalize path: $input"
  if [[ "$abs" == "$HOME" || "$abs" == "$HOME/"* ]]; then abs="$HOME_REAL${abs#"$HOME"}"; fi
  current=""
  local -a parts
  IFS='/' read -r -a parts <<< "${abs#/}"
  for part in "${parts[@]}"; do
    [[ -n "$part" ]] || continue
    current="$current/$part"
    if [[ -L "$current" ]]; then die "Symlink component is not allowed in managed path: $current"; fi
  done
  printf '%s\n' "$abs"
}
INSTALL_DIR=$(canonical_safe_dir "$INSTALL_DIR")
BIN_DIR=$(canonical_safe_dir "$BIN_DIR")
TARGET="$BIN_DIR/netscope"

# ---------------------------------------------------------------- preflight: shell startup files
RC_FILES=("$HOME/.bashrc" "$HOME/.zshrc" "$HOME/.bash_profile")
RC_ACTION=()
for f in "${RC_FILES[@]}"; do
  if [[ ! -f "$f" ]]; then RC_ACTION+=(skip); continue; fi
  sc=$(grep -Fxc "$START_MARK" "$f" || true); ec=$(grep -Fxc "$END_MARK" "$f" || true)
  if [[ "$sc" == 0 && "$ec" == 0 ]]; then RC_ACTION+=(skip); continue; fi
  [[ "$sc" == 1 && "$ec" == 1 ]] || die "Malformed PATH markers in $f; nothing was changed"
  sl=$(grep -Fxn "$START_MARK" "$f" | cut -d: -f1); el=$(grep -Fxn "$END_MARK" "$f" | cut -d: -f1)
  (( sl < el )) || die "Misordered PATH markers in $f; nothing was changed"
  body=$(awk -v s="$sl" -v e="$el" 'NR>s && NR<e' "$f")
  [[ "$body" == "export PATH=\"$BIN_DIR:\$PATH\"" ]] || die "PATH block in $f does not match --bin-dir ($BIN_DIR); nothing was changed"
  RC_ACTION+=(remove)
done

# ---------------------------------------------------------------- preflight: managed version directories
managed=()
if [[ -d "$INSTALL_DIR/versions" && ! -L "$INSTALL_DIR/versions" ]]; then
  for d in "$INSTALL_DIR/versions"/*; do
    [[ -d "$d" && ! -L "$d" ]] || continue
    m="$d/.netscope-manifest"
    [[ -f "$m" && ! -L "$m" && -f "$d/NetScope.Cli" && ! -L "$d/NetScope.Cli" ]] || continue
    app=$(sed -n 's/^app=//p' "$m"); ver=$(sed -n 's/^version=//p' "$m"); hash=$(sed -n 's/^sha256=//p' "$m")
    [[ "$app" == "NetScope CLI" && "$ver" == "$(basename "$d")" && "$hash" =~ ^[A-Fa-f0-9]{64}$ ]] || continue
    managed+=("$d")
  done
fi
is_managed_path() {   # $1: path of a version dir or of its executable
  local p=$1 d
  if [[ ${#managed[@]} -gt 0 ]]; then
    for d in "${managed[@]}"; do
      [[ "$p" == "$d" || "$p" == "$d/NetScope.Cli" ]] && return 0
    done
  fi
  return 1
}

# ---------------------------------------------------------------- PATH files first (reversible), with rollback on failure/interrupt
restore_rc() {
  local i
  for ((i=0; i<${#RC_FILES[@]}; i++)); do
    [[ "${RC_ACTION[$i]}" == remove && -f "$BACKUP_DIR/rc$i" ]] && cat -- "$BACKUP_DIR/rc$i" > "${RC_FILES[$i]}"
  done
  return 0
}
finish() {
  local rc=$?
  trap '' INT TERM HUP; trap - EXIT; set +e
  if [[ "$PATH_TX" == true && $rc -ne 0 ]]; then echo "Interrupted - restoring shell startup files..." >&2; restore_rc; fi
  if [[ -n "$BACKUP_DIR" && -d "$BACKUP_DIR" ]]; then rm -rf -- "$BACKUP_DIR"; fi
  exit "$rc"
}
trap finish EXIT
trap 'exit 130' INT
trap 'exit 143' TERM
trap 'exit 129' HUP

any_remove=false
for a in "${RC_ACTION[@]}"; do [[ "$a" == remove ]] && any_remove=true; done
if [[ "$any_remove" == true ]]; then
  BACKUP_DIR=$(mktemp -d "$HOME/.netscope-uninstall.XXXXXX")
  for ((i=0; i<${#RC_FILES[@]}; i++)); do
    [[ "${RC_ACTION[$i]}" == remove ]] && cp -p -- "${RC_FILES[$i]}" "$BACKUP_DIR/rc$i"
  done
  PATH_TX=true
  for ((i=0; i<${#RC_FILES[@]}; i++)); do
    [[ "${RC_ACTION[$i]}" == remove ]] || continue
    f=${RC_FILES[$i]}
    # Drop the block and the single blank line the installer put in front of it.
    awk -v s="$START_MARK" -v e="$END_MARK" '
      skip { if ($0==e) skip=0; next }
      $0==s { pend=0; skip=1; next }
      { if (pend) print ""; if ($0=="") { pend=1 } else { pend=0; print } }
      END { if (pend) print "" }' "$f" > "$BACKUP_DIR/new$i"
    cat "$BACKUP_DIR/new$i" > "$f"      # write through, so symlinked dotfiles stay symlinks
  done
  PATH_TX=false
fi

# ---------------------------------------------------------------- links and managed files
if [[ -L "$TARGET" ]]; then
  link=$(readlink "$TARGET") || die "Cannot read $TARGET"
  if [[ "$link" == "$INSTALL_DIR/current/NetScope.Cli" ]] || is_managed_path "$link"; then rm -- "$TARGET"; else echo "Keeping unmanaged symlink $TARGET -> $link" >&2; fi
elif [[ -e "$TARGET" ]]; then
  echo "Keeping unmanaged file $TARGET" >&2
fi
if [[ -L "$INSTALL_DIR/current" ]]; then
  cur=$(readlink "$INSTALL_DIR/current") || die "Cannot read current symlink"
  [[ "$cur" == /* ]] || cur="$INSTALL_DIR/$cur"
  if is_managed_path "$cur"; then rm -- "$INSTALL_DIR/current"; fi
fi
if [[ ${#managed[@]} -gt 0 ]]; then
  for d in "${managed[@]}"; do rm -rf -- "$d"; done
fi
# Leftovers of an interrupted installer run (its private work areas).
if [[ -d "$INSTALL_DIR" ]]; then
  for t in "$INSTALL_DIR"/.tmp.*; do
    [[ -d "$t" && ! -L "$t" ]] && rm -rf -- "$t"
  done
fi
if [[ -d "$INSTALL_DIR/versions" ]]; then rmdir "$INSTALL_DIR/versions" 2>/dev/null || true; fi
if [[ -d "$INSTALL_DIR" ]]; then rmdir "$INSTALL_DIR" 2>/dev/null || true; fi
echo "NetScope CLI managed files have been removed from '$INSTALL_DIR'."
echo "Unrecognized files, configuration, and credentials were preserved."
