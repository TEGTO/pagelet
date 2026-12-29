#!/usr/bin/env bash
# Tests, publishes the Native AOT exe to artifacts/publish and checks its footprint budgets. Packing comes with the installer (M7).
set -euo pipefail
cd "$(dirname "${BASH_SOURCE[0]}")"

# The AOT linker step finds MSVC through vswhere, which only Visual Studio's own prompt has on PATH.
export PATH="$PATH:$(cygpath -u "$(printenv 'ProgramFiles(x86)')")/Microsoft Visual Studio/Installer"

dotnet build Pagelet.slnx -nologo -v q
dotnet test tests/Pagelet.Tests --no-build -nologo -v q
dotnet test tests/Pagelet.Integration.Tests --no-build -nologo -v q

rm -rf artifacts/publish # a failed publish must not leave an old exe to be measured
dotnet publish src/Pagelet -c Release -r win-x64 -o artifacts/publish -nologo -v q
dotnet test tests/Pagelet.Perf.Tests -c Release -nologo --filter TestCategory=Footprint --logger "console;verbosity=normal"