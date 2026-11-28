#!/usr/bin/env bash
# Stop hook: re-export the Windows build (export/windows/ZinderV8.exe) when any game file is newer than the last
# exported .pck. Runs async; a lock dir prevents overlapping exports. Log: export/export.log
set -u
ROOT="$(cd "$(dirname "$0")/../.." && pwd)"
GODOT="C:/YUAN/TOOLS/Godot/Godot_v4.7.2-stable_mono_win64/Godot_v4.7.2-stable_mono_win64_console.exe"
OUT="$ROOT/export/windows"
PCK="$OUT/ZinderV8.pck"
LOCK="$ROOT/export/.export.lock"
LOG="$ROOT/export/export.log"

cd "$ROOT" || exit 0
mkdir -p "$OUT"

# Anything newer than the last export? (no .pck yet = always export)
if [ -f "$PCK" ]; then
  changed=$(find src data assets scenes project.godot export_presets.cfg ZinderV8.csproj \
    -type f -newer "$PCK" ! -name '*.uid' ! -path '*/bin/*' ! -path '*/obj/*' 2>/dev/null | head -1)
  [ -z "$changed" ] && exit 0
fi

# One export at a time; clear a stale lock older than 30 min.
if ! mkdir "$LOCK" 2>/dev/null; then
  if [ -n "$(find "$LOCK" -maxdepth 0 -mmin +30 2>/dev/null)" ]; then rm -rf "$LOCK"; mkdir "$LOCK" || exit 0
  else exit 0; fi
fi
trap 'rm -rf "$LOCK"' EXIT

echo "=== export started $(date) (trigger: ${changed:-no previous build})" > "$LOG"
"$GODOT" --headless --path . --export-release "Windows Desktop" "$OUT/ZinderV8.exe" >> "$LOG" 2>&1
rc=$?
echo "=== export finished $(date) exit $rc" >> "$LOG"

if [ "$rc" -eq 0 ]; then
  echo '{"systemMessage": "Windows build exported to export/windows/ZinderV8.exe"}'
else
  echo '{"systemMessage": "Windows export FAILED - see export/export.log"}'
fi
