#!/bin/bash
# SPDX-License-Identifier: AGPL-3.0-only
# Run only against trusted local installations and staged plug-ins.
set -euo pipefail
exec bash "$(dirname "$0")/check-managed-fixture.sh" jump "$@"
