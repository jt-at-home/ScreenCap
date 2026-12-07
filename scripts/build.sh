#!/usr/bin/env bash
set -euo pipefail

cd "$(dirname "$0")/.."

dotnet restore ScreenCap.sln
dotnet build ScreenCap.sln -c Release --no-restore
dotnet test tests/ScreenCap.Tests/ScreenCap.Tests.csproj -c Release --no-build
