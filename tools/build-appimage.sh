#!/usr/bin/env bash
# Wave Race 86 — AppImage packaging (OpenSpec task 7.2).
#
# Binding sources:
#   * openspec/changes/build-wave-race-86/tasks.md task 7.2
#   * specs/build-and-release/spec.md "AppImage packaging": the Linux build
#     SHALL be packaged as an AppImage containing an AppRun launcher, a
#     .desktop file and an icon, produced by a script in tools/.
#   * design.md Decision §9: assemble Builds/AppDir/usr/bin/ (player + _Data),
#     AppRun, WaveRace86.desktop, icon PNG and run appimagetool to produce
#     Builds/WaveRace86-x86_64.AppImage.
#
# appimagetool is looked up on PATH, then at /tmp/opencode/appimagetool
# (README.md "Prerequisites"); when neither exists the script prints the
# README install command and fails (design.md Risks: clear install command,
# never a silent skip).
#
# Builds/ and AppDir/ are gitignored (spec "Versioning and git hygiene"), so
# the staged AppDir and the packaged .AppImage stay out of git.
set -euo pipefail

REPO_ROOT="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
BUILD_DIR="$REPO_ROOT/Builds/WaveRace86"
PLAYER="$BUILD_DIR/WaveRace86.x86_64"
DATA_DIR="$BUILD_DIR/WaveRace86_Data"
APPDIR="$REPO_ROOT/Builds/AppDir"
OUT="$REPO_ROOT/Builds/WaveRace86-x86_64.AppImage"
ICON_PNG="$APPDIR/usr/share/icons/hicolor/256x256/apps/WaveRace86.png"
ICON_ROOT="$APPDIR/WaveRace86.png"

# --- 1. The Linux player from task 7.1 must exist --------------------------
if [ ! -x "$PLAYER" ] || [ ! -d "$DATA_DIR" ]; then
    echo "ERROR: Linux player build not found at $BUILD_DIR."
    echo "       Run task 7.1 first:"
    echo "         XDG_CONFIG_HOME=\"\$HOME/.config\" XDG_DATA_HOME=\"\$HOME/.local/share\" XDG_CACHE_HOME=\"\$HOME/.cache\" \\"
    echo "           unity build . --target StandaloneLinux64 -o Builds/WaveRace86/WaveRace86.x86_64 --timeout 1800"
    exit 1
fi

# --- 2. appimagetool: PATH first, then /tmp/opencode/appimagetool ----------
APPIMAGETOOL=""
if command -v appimagetool >/dev/null 2>&1; then
    APPIMAGETOOL="$(command -v appimagetool)"
elif [ -x /tmp/opencode/appimagetool ]; then
    APPIMAGETOOL="/tmp/opencode/appimagetool"
fi
if [ -z "$APPIMAGETOOL" ]; then
    echo "ERROR: appimagetool not found on PATH or at /tmp/opencode/appimagetool."
    echo "       Install it with the command from README.md 'Prerequisites':"
    echo ""
    echo "         curl -L -o /tmp/opencode/appimagetool \\"
    echo "           https://github.com/AppImage/AppImageKit/releases/download/continuous/appimagetool-x86_64.AppImage"
    echo "         chmod +x /tmp/opencode/appimagetool"
    exit 1
fi
echo "Using appimagetool: $APPIMAGETOOL"

# --- 3. Assemble a fresh AppDir --------------------------------------------
# Guardrail: no `rm -rf` — empty the staging dir with anchored find -delete.
if [ -d "$APPDIR" ]; then
    case "$APPDIR" in
        */Builds/AppDir) find "$APPDIR" -mindepth 1 -delete ;;
        *) echo "ERROR: unexpected AppDir path '$APPDIR' — refusing to clean."; exit 1 ;;
    esac
fi

mkdir -p "$APPDIR/usr/bin" "$(dirname "$ICON_PNG")"

# Player + UnityPlayer.so + WaveRace86_Data (+ the libdecor helpers Unity
# ships) go to usr/bin/. Skip the Burst "*DoNotShip*" folders and the
# unity-cli provenance metadata — neither is needed at runtime.
shopt -s nullglob
for item in "$BUILD_DIR"/*; do
    name="$(basename "$item")"
    case "$name" in
        *DoNotShip*|*.provenance.json) continue ;;
    esac
    cp -a "$item" "$APPDIR/usr/bin/"
done
shopt -u nullglob

# --- 4. AppRun launcher -----------------------------------------------------
cat > "$APPDIR/AppRun" <<'APPRUN'
#!/usr/bin/env bash
# Wave Race 86 — AppImage entry point (written by tools/build-appimage.sh).
set -eu
HERE="$(cd "$(dirname "$(readlink -f "$0")")" && pwd)"
export LD_LIBRARY_PATH="$HERE/usr/bin${LD_LIBRARY_PATH:+:$LD_LIBRARY_PATH}"
exec "$HERE/usr/bin/WaveRace86.x86_64" "$@"
APPRUN
chmod +x "$APPDIR/AppRun"

# --- 5. Desktop file ---------------------------------------------------------
cat > "$APPDIR/WaveRace86.desktop" <<'DESKTOP'
[Desktop Entry]
Type=Application
Name=Wave Race 86
GenericName=Jetski Racing
Comment=Low-poly jetski racing inspired by Wave Race 64
Exec=WaveRace86.x86_64
Icon=WaveRace86
Terminal=false
Categories=Game;
DESKTOP

# --- 6. Icon (original low-poly waves/sun, generated — no shipped assets) ----
if ! command -v python3 >/dev/null 2>&1; then
    echo "ERROR: python3 is required to generate the AppImage icon."
    exit 1
fi
python3 - "$ICON_PNG" <<'ICONPY'
import math, struct, sys, zlib

W = H = 256          # icon size
SS = 2               # 2x2 supersampling for smooth edges

def color(x, y):
    """Supersampled coordinates in 0..W*SS-1 -> RGBA triple."""
    t = y / (H * SS - 1)
    # Background: deep navy -> teal vertical gradient (game water palette).
    r = 10 + 8 * t
    g = 34 + 74 * t
    b = 66 + 34 * t
    # Lime sun (menu-style.md accent lime #A8E10C).
    sx, sy, sr = 0.30 * W * SS, 0.30 * H * SS, 0.13 * W * SS
    if (x - sx) ** 2 + (y - sy) ** 2 <= sr * sr:
        r, g, b = 168, 225, 12
    # Three white wave bands across the lower half (1.5 sine periods wide).
    for base, phase, amp, thick in ((0.58, 0.0, 0.055, 0.028),
                                    (0.72, 2.1, 0.048, 0.024),
                                    (0.86, 4.2, 0.040, 0.020)):
        yc = (base + amp * math.sin(x / (W * SS) * 3.0 * math.pi + phase)) * H * SS
        if abs(y - yc) <= thick * H * SS:
            r, g, b = 232, 244, 248
    return (int(r), int(g), int(b))

rows = []
for py in range(H):
    row = bytearray()
    for px in range(W):
        rs = gs = bs = 0
        for oy in range(SS):
            for ox in range(SS):
                r, g, b = color(px * SS + ox, py * SS + oy)
                rs += r; gs += g; bs += b
        n = SS * SS
        row += bytes((rs // n, gs // n, bs // n, 255))
    rows.append(row)

raw = b"".join(b"\x00" + bytes(r) for r in rows)

def chunk(tag, data):
    return (struct.pack(">I", len(data)) + tag + data +
            struct.pack(">I", zlib.crc32(tag + data) & 0xFFFFFFFF))

png = (b"\x89PNG\r\n\x1a\n" +
       chunk(b"IHDR", struct.pack(">IIBBBBB", W, H, 8, 6, 0, 0, 0)) +
       chunk(b"IDAT", zlib.compress(raw, 9)) +
       chunk(b"IEND", b""))

with open(sys.argv[1], "wb") as f:
    f.write(png)
ICONPY
# appimagetool also wants the desktop-file icon at the AppDir root (classic
# AppImage layout); keep the hicolor copy for desktop-environment integration.
cp "$ICON_PNG" "$ICON_ROOT"
echo "Icon written: $ICON_PNG (+ $ICON_ROOT)"

# --- 7. Package --------------------------------------------------------------
"$APPIMAGETOOL" "$APPDIR" "$OUT"

# --- 8. Verify (spec scenario: exists and is executable) ---------------------
if [ ! -f "$OUT" ]; then
    echo "ERROR: appimagetool reported success but $OUT is missing."
    exit 1
fi
if [ ! -x "$OUT" ]; then
    chmod +x "$OUT"
fi
echo "OK: $OUT ($(du -h "$OUT" | cut -f1)) is ready."