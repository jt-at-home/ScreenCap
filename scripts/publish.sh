#!/usr/bin/env bash
set -euo pipefail

cd "$(dirname "$0")/.."

dotnet publish src/ScreenCap.App/ScreenCap.App.csproj \
  -c Release \
  -r linux-x64 \
  --self-contained false \
  -o artifacts/publish/linux-x64

echo "Published to artifacts/publish/linux-x64"
