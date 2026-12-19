#!/bin/bash
set -euo pipefail

script_dir="$(cd "$(dirname "$0")" && pwd)"
helper="$script_dir/../../Sonatry.Core/crates/audio-macos/build-helper.sh"
if [[ ! -f "$helper" ]]; then
  echo 'Clone Sonatry.Core beside Sonatry.Server before building the macOS helper.' >&2
  exit 1
fi
exec bash "$helper" "${1:-$script_dir/../../.local/native}"
