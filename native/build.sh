#!/usr/bin/env bash
# Downloads the pinned MuPDF release and builds it with the C wrapper into artifacts/native/out:
#   pagelet_mupdf_static.lib  linked into the published exe
#   pagelet_mupdf.dll         loaded by debug runs and tests
# Needs the MSVC C++ toolset (also required by Native AOT) and CMake, which Visual Studio installs with it.
set -euo pipefail

MUPDF_VERSION="1.28.7"
MUPDF_SHA256="4052527c5064dc15033f8c2d842665afd409be520c9f52945ef703e5dec9d3ea"

cd "$(dirname "${BASH_SOURCE[0]}")/.."
WORK="artifacts/native"
SOURCE="mupdf-$MUPDF_VERSION-source"
mkdir -p "$WORK"

if [[ ! -f "$WORK/$SOURCE/Makelists" ]]; then
  ARCHIVE="$WORK/$SOURCE.tar.gz"
  [[ -f "$ARCHIVE" ]] || curl -fL -o "$ARCHIVE" "https://mupdf.com/downloads/archive/$SOURCE.tar.gz"
  echo "$MUPDF_SHA256 *$ARCHIVE" | sha256sum -c -
  tar xzf "$ARCHIVE" -C "$WORK"
fi

CMAKE="$(command -v cmake || true)"
if [[ -z "$CMAKE" ]]; then
  VSWHERE="$(cygpath -u "$(printenv 'ProgramFiles(x86)')")/Microsoft Visual Studio/Installer/vswhere.exe"
  CMAKE="$(cygpath -u "$("$VSWHERE" -latest -products '*' -find '**/CMake/bin/cmake.exe' | head -1 | tr -d '\r')")"
fi

"$CMAKE" -S native -B "$WORK/build" -A x64 -DMUPDF_DIR="$(cygpath -m "$PWD/$WORK/$SOURCE")" >/dev/null
"$CMAKE" --build "$WORK/build" --config Release --parallel -- -nologo -v:minimal
"$CMAKE" --install "$WORK/build" --config Release --prefix "$WORK/out" >/dev/null
ls -l "$WORK/out"