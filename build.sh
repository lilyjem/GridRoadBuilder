#!/usr/bin/env bash
set -euo pipefail

ROOT_DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"

if [[ -z "${DOTNET_ROOT:-}" && -d "/opt/homebrew/opt/dotnet/libexec" ]]; then
  export DOTNET_ROOT="/opt/homebrew/opt/dotnet/libexec"
fi

echo "==> Running unit tests..."
dotnet test "${ROOT_DIR}/tests/GridRoadBuilder.Tests/GridRoadBuilder.Tests.csproj" -c Release

echo "==> Building GridRoadBuilder (Release)..."
dotnet build "${ROOT_DIR}/src/GridRoadBuilder/GridRoadBuilder.csproj" -c Release

BUILD_OUT="${ROOT_DIR}/src/GridRoadBuilder/bin/Release"
DIST_DIR="${ROOT_DIR}/dist/GridRoadBuilder"

rm -rf "${DIST_DIR}"
mkdir -p "${DIST_DIR}"

cp "${BUILD_OUT}/GridRoadBuilder.dll" "${DIST_DIR}/"
if [[ -f "${BUILD_OUT}/UnifiedUILib.dll" ]]; then
  cp "${BUILD_OUT}/UnifiedUILib.dll" "${DIST_DIR}/"
fi

echo ""
echo "==> Build succeeded! Output directory:"
echo "    ${DIST_DIR}"
ls -lh "${DIST_DIR}"
echo ""
echo "Deploy the 'GridRoadBuilder' folder to your Cities: Skylines Mods directory:"
echo "  - Windows: %LOCALAPPDATA%\\Colossal Order\\Cities_Skylines\\Addons\\Mods\\GridRoadBuilder\\"
echo "  - macOS:   ~/Library/Application Support/Colossal Order/Cities_Skylines/Addons/Mods/GridRoadBuilder/"
