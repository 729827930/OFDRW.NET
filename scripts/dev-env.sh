#!/usr/bin/env bash
# Source this file from a fresh clone. No SDK installation, credentials or cert commands.
# Existing explicitly configured CLI Home/XDG directories remain untouched.
if [[ "${BASH_SOURCE[0]}" == "$0" ]]; then
  echo 'Use: source scripts/dev-env.sh' >&2
  exit 2
fi
_ofdrw_dev_root="$(cd -- "$(dirname -- "${BASH_SOURCE[0]}")/.." && pwd -P)" || return 1
export DOTNET_GENERATE_ASPNET_CERTIFICATE=false
export DOTNET_CLI_TELEMETRY_OPTOUT=1
export DOTNET_ADD_GLOBAL_TOOLS_TO_PATH=false
export DOTNET_CLI_HOME="${DOTNET_CLI_HOME:-$_ofdrw_dev_root/artifacts/dotnet-home}"
export XDG_DATA_HOME="${XDG_DATA_HOME:-$_ofdrw_dev_root/artifacts/xdg-data}"
export OFDRW_TEST_ASSET_DIR="${OFDRW_TEST_ASSET_DIR:-$_ofdrw_dev_root/artifacts/test-assets}"
mkdir -p -- "$DOTNET_CLI_HOME" "$XDG_DATA_HOME" "$OFDRW_TEST_ASSET_DIR" || return 1
unset _ofdrw_dev_root
