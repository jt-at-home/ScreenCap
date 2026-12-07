#!/usr/bin/env bash
set -euo pipefail

cd "$(dirname "$0")/.."

exec dotnet run --project src/ScreenCap.App/ScreenCap.App.csproj "$@"
