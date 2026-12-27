#!/usr/bin/env bash
# PP15 intentionally replaces radial coverage; retain the old command as a test alias.
set -euo pipefail
exec bash "$(dirname "$0")/test-square-boundary.sh"
