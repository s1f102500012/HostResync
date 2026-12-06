#!/bin/zsh
set -euo pipefail

SCRIPT_DIR="$(cd "$(dirname "$0")" && pwd)"
ROOT="$(cd "$SCRIPT_DIR/.." && pwd)"
FILE_STEM="HostResync"
TARGET="0.114.0"

MANIFEST_SRC="$ROOT/assets/$FILE_STEM.json"
PROJECT="$ROOT/src/$FILE_STEM.csproj"
BUILD="$ROOT/.build"
DIST="$ROOT/dist"

GAME_APP="${STS2_GAME_APP:-$HOME/Library/Application Support/Steam/steamapps/common/Slay the Spire 2/SlayTheSpire2.app}"
MOD_DIR="$GAME_APP/Contents/MacOS/mods/$FILE_STEM"
DEPLOY="${HOSTRESYNC_DEPLOY:-1}"

VERSIONED_REFS="$ROOT/refs/$TARGET"
if [[ -n "${STS2_DATA_DIR:-}" ]]; then
	REFS="$STS2_DATA_DIR"
elif [[ -d "$VERSIONED_REFS" ]]; then
	REFS="$VERSIONED_REFS"
else
	REFS="$GAME_APP/Contents/Resources/data_sts2_macos_$(uname -m)"
fi

if (( ${+commands[dotnet]} )); then
	DOTNET_BIN="${commands[dotnet]}"
elif [[ -x "/opt/homebrew/bin/dotnet" ]]; then
	DOTNET_BIN="/opt/homebrew/bin/dotnet"
else
	print -u2 "Could not find a usable .NET 9 SDK."
	exit 1
fi

for reference in sts2.dll GodotSharp.dll 0Harmony.dll; do
	[[ -f "$REFS/$reference" ]] || { print -u2 "Missing reference: $REFS/$reference (set STS2_DATA_DIR)"; exit 1; }
done

rm -rf "$BUILD" "$DIST" "$ROOT/src/bin" "$ROOT/src/obj"
mkdir -p "$BUILD" "$DIST"

"$DOTNET_BIN" build "$PROJECT" -c Release \
	-p:HostResyncSts2Target="$TARGET" \
	-p:GameDataDir="$REFS" \
	-o "$BUILD"

cp "$BUILD/$FILE_STEM.dll" "$DIST/$FILE_STEM.dll"
cp "$MANIFEST_SRC" "$DIST/$FILE_STEM.json"
find "$DIST" \( -name ".DS_Store" -o -name "._*" \) -delete

if [[ "$DEPLOY" != "0" ]]; then
	stage="$MOD_DIR.tmp.$$"
	rm -rf "$stage"
	mkdir -p "$stage"
	rsync -a --delete "$DIST/" "$stage/"
	if [[ -f "$MOD_DIR/host_resync.jsonc" ]]; then
		cp "$MOD_DIR/host_resync.jsonc" "$stage/host_resync.jsonc"
	fi
	rm -rf "$MOD_DIR"
	mv "$stage" "$MOD_DIR"
	echo "Deployed to $MOD_DIR"
else
	echo "Built $DIST without deploying."
fi
