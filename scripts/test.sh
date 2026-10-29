#!/usr/bin/env bash
set -euo pipefail
export DOTNET_GENERATE_ASPNET_CERTIFICATE=false
export DOTNET_ADD_GLOBAL_TOOLS_TO_PATH=false
cd "$(dirname "$0")/.."
dotnet build OFDRW.NET.sln --configuration Release --nologo
dotnet run --project tests/Ofdrw.Tests --configuration Release --no-build -- artifacts/test-results.xml
