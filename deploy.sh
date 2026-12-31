#!/usr/bin/env bash
# Redeploy me-tracker (the API and the frontend) to the M900 Proxmox LXC.
#
# Re-runs the Ansible playbook, which updates the box's clone to origin/master,
# rebuilds both images, restarts the containers, and waits for /api/healthz
# (port 5200) and the frontend (port 5201).
# Idempotent. The SQLite DB is on a separate mount and is not touched.
#
# Prerequisites:
# - The code must already be pushed to origin/master — the box builds from its
#   own clone, not this checkout.
# - KeePassXC unlocked: the API keys, Withings credentials and OIDC client secret
#   come from its Secret Service, and the SSH deploy key from its SSH agent. See "Secrets" in
#   README.md.
set -euo pipefail

KEEPASS_HINT="is KeePassXC unlocked, and is the entry in the homelab group?"

if ! METRACKER_API_KEYS="$(secret-tool lookup Title me-tracker.apikeys)" || [[ -z "$METRACKER_API_KEYS" ]]; then
  echo "Couldn't read me-tracker.apikeys from KeePassXC: $KEEPASS_HINT" >&2
  exit 1
fi
if ! METRACKER_WITHINGS_CLIENT_ID="$(secret-tool lookup Title me-tracker.withings.client-id)" || [[ -z "$METRACKER_WITHINGS_CLIENT_ID" ]]; then
  echo "Couldn't read me-tracker.withings.client-id from KeePassXC: $KEEPASS_HINT" >&2
  exit 1
fi
if ! METRACKER_WITHINGS_CLIENT_SECRET="$(secret-tool lookup Title me-tracker.withings.client-secret)" || [[ -z "$METRACKER_WITHINGS_CLIENT_SECRET" ]]; then
  echo "Couldn't read me-tracker.withings.client-secret from KeePassXC: $KEEPASS_HINT" >&2
  exit 1
fi
if ! METRACKER_OIDC_CLIENT_SECRET="$(secret-tool lookup Title me-tracker.oidc.client-secret)" || [[ -z "$METRACKER_OIDC_CLIENT_SECRET" ]]; then
  echo "Couldn't read me-tracker.oidc.client-secret from KeePassXC: $KEEPASS_HINT" >&2
  exit 1
fi
export METRACKER_API_KEYS METRACKER_WITHINGS_CLIENT_ID METRACKER_WITHINGS_CLIENT_SECRET METRACKER_OIDC_CLIENT_SECRET

cd "$(dirname "$0")/ansible"
ansible-playbook -i m900-inventory.ini site.yml
