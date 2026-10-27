#!/usr/bin/env bash
set -euo pipefail
cd "$(dirname "$0")/.."
dotnet build OFDRW.NET.sln --configuration Release --nologo
dotnet run --project tests/Ofdrw.Tests --configuration Release --no-build -- artifacts/test-results.xml
