#!/bin/sh
# Install the mux command-line tool on macOS or Linux, for the current user, with no admin rights.
#
#   curl -fsSL https://usemux.ai/install.sh | sh
#   curl -fsSL https://usemux.ai/install.sh | sh -s -- --version 3.1.0
#
# The script picks the portable archive for this machine from a GitHub release, checks it against the release's
# SHA256SUMS, unpacks it under ~/.mux/cli/<version>, and points ~/.local/bin/mux at it. It never edits shell
# profiles and never needs sudo. The desktop app and the tray agent come from the native installers instead:
# https://github.com/jchristn/Mux/releases/latest
#
# Options (each also has an environment variable):
#   --version <v>    install this version instead of the latest            MUX_VERSION
#   --dir <path>     directory for the mux command (default ~/.local/bin)  MUX_INSTALL_DIR
#   --dry-run        print what would happen and change nothing            MUX_INSTALL_DRY_RUN=1
#   --force          replace a mux in the target directory that this script did not install
#   --allow-root     run as root (refused otherwise)
#   -h, --help       show this help
#
# Other environment variables:
#   MUX_INSTALL_BASE_URL  release base URL (default https://github.com/jchristn/Mux/releases), for mirrors and tests
#   MUX_INSTALL_ROOT      where versions are unpacked (default ~/.mux/cli)

set -eu

DEFAULT_BASE_URL="https://github.com/jchristn/Mux/releases"
BASE_URL="${MUX_INSTALL_BASE_URL:-$DEFAULT_BASE_URL}"
VERSION="${MUX_VERSION:-}"
BIN_DIR="${MUX_INSTALL_DIR:-}"
ROOT_DIR="${MUX_INSTALL_ROOT:-}"
DRY_RUN="${MUX_INSTALL_DRY_RUN:-0}"
FORCE=0
ALLOW_ROOT=0
TMP_DIR=""

say() {
    printf '%s\n' "mux-install: $*"
}

fail() {
    printf '%s\n' "mux-install: error: $*" >&2
    exit 1
}

usage() {
    cat <<'EOF'
Install the mux command-line tool for the current user.

Usage: install.sh [--version <v>] [--dir <path>] [--dry-run] [--force] [--allow-root]
       curl -fsSL https://usemux.ai/install.sh | sh -s -- [options]

Options:
  --version <v>   install this version instead of the latest (MUX_VERSION)
  --dir <path>    directory for the mux command, default ~/.local/bin (MUX_INSTALL_DIR)
  --dry-run       print what would happen and change nothing (MUX_INSTALL_DRY_RUN=1)
  --force         replace a mux in the target directory that this script did not install
  --allow-root    run as root (refused otherwise)
  -h, --help      show this help

Environment:
  MUX_INSTALL_BASE_URL  release base URL, default https://github.com/jchristn/Mux/releases
  MUX_INSTALL_ROOT      where versions are unpacked, default ~/.mux/cli
EOF
}

cleanup() {
    if [ -n "$TMP_DIR" ] && [ -d "$TMP_DIR" ]; then
        rm -rf "$TMP_DIR"
    fi
}

while [ $# -gt 0 ]; do
    case "$1" in
        --version)
            [ $# -ge 2 ] || fail "--version needs a value, for example --version 3.1.0"
            VERSION="$2"
            shift 2
            ;;
        --version=*)
            VERSION="${1#--version=}"
            shift
            ;;
        --dir)
            [ $# -ge 2 ] || fail "--dir needs a path"
            BIN_DIR="$2"
            shift 2
            ;;
        --dir=*)
            BIN_DIR="${1#--dir=}"
            shift
            ;;
        --dry-run)
            DRY_RUN=1
            shift
            ;;
        --force)
            FORCE=1
            shift
            ;;
        --allow-root)
            ALLOW_ROOT=1
            shift
            ;;
        -h|--help)
            usage
            exit 0
            ;;
        *)
            fail "unknown option '$1' (try --help)"
            ;;
    esac
done

[ -n "${HOME:-}" ] || fail "HOME is not set"
[ -n "$BIN_DIR" ] || BIN_DIR="$HOME/.local/bin"
[ -n "$ROOT_DIR" ] || ROOT_DIR="$HOME/.mux/cli"
BASE_URL="${BASE_URL%/}"
VERSION="${VERSION#v}"

case "$DRY_RUN" in
    1|true|yes) DRY_RUN=1 ;;
    *) DRY_RUN=0 ;;
esac

if [ "$(id -u)" = "0" ] && [ "$ALLOW_ROOT" != "1" ]; then
    fail "refusing to run as root. mux installs for one user and needs no sudo. Run it as yourself, or pass --allow-root."
fi

# Platform and architecture -> .NET runtime identifier.
detect_rid() {
    os_name="$(uname -s)"
    arch_name="$(uname -m)"
    case "$os_name" in
        Darwin) os_part="osx" ;;
        Linux) os_part="linux" ;;
        MINGW*|MSYS*|CYGWIN*)
            fail "this is Windows. In PowerShell run: irm https://usemux.ai/install.ps1 | iex"
            ;;
        *) fail "unsupported operating system '$os_name'. mux publishes builds for macOS, Linux, and Windows." ;;
    esac

    case "$arch_name" in
        x86_64|amd64) arch_part="x64" ;;
        arm64|aarch64|armv8*) arch_part="arm64" ;;
        *) fail "unsupported CPU architecture '$arch_name'. mux publishes x64 and arm64 builds." ;;
    esac

    # A shell running under Rosetta reports x86_64 on Apple silicon; prefer the native build.
    if [ "$os_part" = "osx" ] && [ "$arch_part" = "x64" ]; then
        if [ "$(sysctl -n sysctl.proc_translated 2>/dev/null || echo 0)" = "1" ]; then
            arch_part="arm64"
        fi
    fi

    # The Linux builds link against glibc. Alpine and other musl systems cannot run them.
    if [ "$os_part" = "linux" ]; then
        if (ldd --version 2>&1 || true) | grep -qi musl; then
            fail "this Linux uses musl libc (for example Alpine). mux publishes glibc builds only; use a glibc distribution or a container image based on one."
        fi
    fi

    printf '%s-%s' "$os_part" "$arch_part"
}

# fetch <url> <output file>
fetch() {
    if command -v curl >/dev/null 2>&1; then
        curl -fsSL --retry 3 --proto '=https,http' -o "$2" "$1"
    elif command -v wget >/dev/null 2>&1; then
        wget -q -O "$2" "$1"
    else
        fail "neither curl nor wget is installed"
    fi
}

# The URL a request ends up at after redirects, used to find the latest release's tag.
effective_url() {
    if command -v curl >/dev/null 2>&1; then
        curl -fsSL --retry 3 -o /dev/null -w '%{url_effective}' "$1"
    elif command -v wget >/dev/null 2>&1; then
        wget -q -S -O /dev/null "$1" 2>&1 | sed -n 's/^ *[Ll]ocation: *//p' | tail -n 1 | tr -d '\r'
    else
        fail "neither curl nor wget is installed"
    fi
}

sha256_of() {
    if command -v sha256sum >/dev/null 2>&1; then
        sha256sum "$1" | awk '{print $1}'
    elif command -v shasum >/dev/null 2>&1; then
        shasum -a 256 "$1" | awk '{print $1}'
    elif command -v openssl >/dev/null 2>&1; then
        openssl dgst -sha256 "$1" | awk '{print $NF}'
    else
        fail "no SHA-256 tool found (sha256sum, shasum, or openssl)"
    fi
}

resolve_version() {
    if [ -n "$VERSION" ]; then
        return
    fi

    landed="$(effective_url "$BASE_URL/latest" || true)"
    tag="${landed##*/tag/}"
    if [ "$tag" = "$landed" ] || [ -z "$tag" ]; then
        fail "could not find the latest release at $BASE_URL/latest. Pass --version <v> to pick one."
    fi

    case "$tag" in
        v[0-9]*) VERSION="${tag#v}" ;;
        *) fail "the latest release tag '$tag' is not a mux release. Pass --version <v> to pick one." ;;
    esac
}

check_version_text() {
    case "$VERSION" in
        *[!0-9A-Za-z.+-]*|"") fail "'$VERSION' is not a valid version" ;;
    esac
}

path_has_dir() {
    case ":${PATH:-}:" in
        *":$1:"*) return 0 ;;
        *) return 1 ;;
    esac
}

path_guidance() {
    shell_name="$(basename "${SHELL:-sh}")"
    say "$BIN_DIR is not on your PATH. Add it, then open a new terminal:"
    case "$shell_name" in
        zsh) say "  echo 'export PATH=\"$BIN_DIR:\$PATH\"' >> ~/.zshrc" ;;
        bash) say "  echo 'export PATH=\"$BIN_DIR:\$PATH\"' >> ~/.bashrc" ;;
        fish) say "  fish_add_path $BIN_DIR" ;;
        *) say "  export PATH=\"$BIN_DIR:\$PATH\"   (add this line to your shell's startup file)" ;;
    esac
}

RID="$(detect_rid)"
resolve_version
check_version_text

ASSET="mux-$VERSION-$RID.tar.gz"
DOWNLOAD_URL="$BASE_URL/download/v$VERSION/$ASSET"
SUMS_URL="$BASE_URL/download/v$VERSION/SHA256SUMS"
VERSION_DIR="$ROOT_DIR/$VERSION"
LINK="$BIN_DIR/mux"

say "installing mux $VERSION for $RID"
say "  archive:   $DOWNLOAD_URL"
say "  unpack to: $VERSION_DIR"
say "  command:   $LINK"

if [ -e "$LINK" ] && [ ! -L "$LINK" ] && [ "$FORCE" != "1" ]; then
    fail "$LINK exists and was not installed by this script. Remove it, pick another --dir, or pass --force to replace it."
fi

if [ "$DRY_RUN" = "1" ]; then
    say "dry run: nothing was downloaded or changed"
    if ! path_has_dir "$BIN_DIR"; then
        path_guidance
    fi
    exit 0
fi

TMP_DIR="$(mktemp -d 2>/dev/null || mktemp -d -t mux-install)"
trap cleanup EXIT INT TERM

say "downloading $ASSET"
fetch "$DOWNLOAD_URL" "$TMP_DIR/$ASSET" || fail "could not download $DOWNLOAD_URL. Check the version (mux $VERSION may not publish $RID) and your connection."
fetch "$SUMS_URL" "$TMP_DIR/SHA256SUMS" || fail "could not download $SUMS_URL"

expected="$(awk -v name="$ASSET" '{ file = $2; sub(/^\*/, "", file); if (file == name) { print $1; exit } }' "$TMP_DIR/SHA256SUMS")"
[ -n "$expected" ] || fail "SHA256SUMS for $VERSION has no entry for $ASSET; refusing to install an unverified file"
actual="$(sha256_of "$TMP_DIR/$ASSET")"
expected_lower="$(printf '%s' "$expected" | tr 'A-F' 'a-f')"
if [ "$actual" != "$expected_lower" ]; then
    fail "checksum mismatch for $ASSET (expected $expected_lower, got $actual). The download is corrupt or was tampered with; nothing was installed."
fi
say "checksum verified ($actual)"

mkdir -p "$ROOT_DIR" "$BIN_DIR"
STAGING="$ROOT_DIR/.staging-$VERSION-$$"
rm -rf "$STAGING"
mkdir -p "$STAGING"
tar -xzf "$TMP_DIR/$ASSET" -C "$STAGING" || { rm -rf "$STAGING"; fail "could not unpack $ASSET"; }
if [ ! -f "$STAGING/mux" ]; then
    rm -rf "$STAGING"
    fail "$ASSET has no mux binary at its top level"
fi
chmod +x "$STAGING/mux"

PREVIOUS=""
if [ -L "$LINK" ]; then
    PREVIOUS="$(readlink "$LINK" || true)"
fi

rm -rf "$VERSION_DIR"
mv "$STAGING" "$VERSION_DIR"

# Swap the command in one rename so a running shell never sees a missing mux.
NEW_LINK="$BIN_DIR/.mux-link-$$"
rm -f "$NEW_LINK"
ln -s "$VERSION_DIR/mux" "$NEW_LINK"
if [ -e "$LINK" ] && [ ! -L "$LINK" ]; then
    rm -f "$LINK"
fi
mv -f "$NEW_LINK" "$LINK"

# Record how mux was installed, so mux update knows it may replace itself.
cat > "$ROOT_DIR/install.json" <<EOF
{
  "method": "install-script",
  "version": "$VERSION",
  "rid": "$RID",
  "binDir": "$BIN_DIR",
  "versionDir": "$VERSION_DIR",
  "baseUrl": "$BASE_URL"
}
EOF

# Keep the new version and the one it replaced; remove older unpacked versions.
PREVIOUS_DIR=""
if [ -n "$PREVIOUS" ]; then
    PREVIOUS_DIR="$(dirname "$PREVIOUS")"
fi
for d in "$ROOT_DIR"/*; do
    [ -d "$d" ] || continue
    [ "$d" = "$VERSION_DIR" ] && continue
    [ "$d" = "$PREVIOUS_DIR" ] && continue
    rm -rf "$d"
done

say "installed mux $VERSION"
if installed_version="$("$LINK" --version 2>/dev/null)"; then
    say "  $LINK --version: $installed_version"
else
    say "warning: $LINK --version did not run; the binary may not suit this machine"
fi

other="$(command -v mux 2>/dev/null || true)"
if path_has_dir "$BIN_DIR"; then
    if [ -n "$other" ] && [ "$other" != "$LINK" ]; then
        say "note: another mux comes first on your PATH: $other"
    fi
else
    path_guidance
fi

say "next: run 'mux' to start, or 'mux probe' to check your configuration"
