#!/usr/bin/env bash
# SPDX-License-Identifier: MIT-0
set -euo pipefail
ROOT="$(cd "$(dirname "$0")" && pwd)"
swiftc -O "$ROOT/app/ClawdPet.swift" -o "$ROOT/app/ClawdPet" -framework AppKit
echo "Built: $ROOT/app/ClawdPet"
if [[ "${1:-}" == "--launch" ]]; then
  nohup "$ROOT/app/ClawdPet" >/dev/null 2>&1 &
  sleep 0.6
  curl -sf http://127.0.0.1:47831/health && echo ""
fi
