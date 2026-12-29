#!/usr/bin/env bash
# Puts Pagelet's licence and the notices of everything linked into the exe beside it.
# Taken from the sources that were built, so they always belong to the versions in use.
# Usage: tools/collect-licences.sh <folder> <version>
set -euo pipefail

OUT="$1"
VERSION="$2"
MUPDF="$(ls -d artifacts/native/mupdf-*-source | sort -V | tail -1)"
MUPDF_VERSION="$(sed -E 's/.*mupdf-(.*)-source/\1/' <<<"$MUPDF")"
RUNTIME_VERSION="$(sed -nE 's/.*<NativeAotVersion>(.*)<.*/\1/p' Directory.Build.targets)"
RUNTIME="${NUGET_PACKAGES:-$HOME/.nuget/packages}/microsoft.netcore.app.runtime.nativeaot.win-x64/$RUNTIME_VERSION"

cp LICENSE "$OUT/LICENSE.txt"

section() {
  printf '\n\n%s\n%s\n\n' "================================================================================" "$1"
  cat "$2"
}

{
  echo "Pagelet $VERSION, https://github.com/TEGTO/pagelet"
  echo "Source code of this version: https://github.com/TEGTO/pagelet/tree/v$VERSION"
  echo
  echo "Pagelet contains MuPDF $MUPDF_VERSION, Copyright (c) Artifex Software, Inc., under the GNU Affero General Public"
  echo "License version 3 (LICENSE.txt). Its source: https://mupdf.com/downloads/archive/mupdf-$MUPDF_VERSION-source.tar.gz"
  echo "It is used unchanged; the C code around it is in the folder native of Pagelet's source."
  echo
  echo "MuPDF brings the URW++ base 14 fonts, under the same licence, and the libraries below. This software is based in"
  echo "part on the work of the Independent JPEG Group. Portions of this software are copyright (c) The FreeType Project"
  echo "(www.freetype.org). All rights reserved."
  section "FreeType" "$MUPDF/thirdparty/freetype/docs/FTL.TXT"
  section "jbig2dec" "$MUPDF/thirdparty/jbig2dec/LICENSE"
  section "Little CMS (lcms2mt)" "$MUPDF/thirdparty/lcms2/LICENSE"
  section "libjpeg" "$MUPDF/thirdparty/libjpeg/README"
  section "OpenJPEG" "$MUPDF/thirdparty/openjpeg/LICENSE"
  section "zlib" "$MUPDF/thirdparty/zlib/LICENSE"
  section ".NET runtime $RUNTIME_VERSION" "$RUNTIME/LICENSE.TXT"
  section "Third-party notices of the .NET runtime" "$RUNTIME/THIRD-PARTY-NOTICES.TXT"
} > "$OUT/THIRD-PARTY-NOTICES.txt"