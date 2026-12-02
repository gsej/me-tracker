#!/usr/bin/env bash
# Experiment: fetch today's Withings scale reading the way the Withings web dashboard
# (app.withings.com) does, using a logged-in browser session instead of the official API.
#
# This uses Withings' unofficial internal API, so it may stop working without notice.
#
# Usage:
#   WITHINGS_SESSION_KEY=… WITHINGS_SESSION_TOKEN=… WITHINGS_USER_ID=… ./fetch-today.sh
#
# All three come from the logged-in dashboard. The session_key and session_token cookies are
# under DevTools → Storage/Application → Cookies → scalews.withings.com (or in a HAR export).
# session_token and userid are also in the body of the dashboard's POSTs to
# scalews.withings.com/cgi-bin/measure. The request needs both: the session_key cookie and
# session_token in the body.
#
# Instead of setting them each time, put the three values in session.env next to this script
# (KEY=value lines; gitignored). It's loaded automatically, but variables already set in the
# environment take priority.
#
# Prints today's latest weight (kg), fat (%) and bone (kg), or "No Withings data for today".
set -euo pipefail

session_file="$(dirname "$(readlink -f "$0")")/session.env"
if [[ -f "$session_file" ]]; then
  while IFS='=' read -r name value; do
    [[ "$name" =~ ^WITHINGS_[A-Z_]+$ ]] || continue
    [[ -z "${!name:-}" ]] && export "$name=$value"
  done <"$session_file"
fi

: "${WITHINGS_SESSION_KEY:?Set WITHINGS_SESSION_KEY}"
: "${WITHINGS_SESSION_TOKEN:?Set WITHINGS_SESSION_TOKEN}"
: "${WITHINGS_USER_ID:?Set WITHINGS_USER_ID}"

# The values the dashboard sends to identify itself.
APP_NAME=hmw
APP_PLATFORM=web
APP_VERSION=dc0bdcdf

start=$(date -d 'today 00:00' +%s)
end=$(date +%s)

response=$(curl --silent --show-error --fail \
  --request POST 'https://scalews.withings.com/cgi-bin/measure' \
  --header 'Content-Type: text/plain;charset=UTF-8' \
  --header 'Origin: https://app.withings.com' \
  --header 'Referer: https://app.withings.com/' \
  --header "Cookie: session_key=${WITHINGS_SESSION_KEY}" \
  --data-raw "action=getmeas&userid=${WITHINGS_USER_ID}&startdate=${start}&enddate=${end}&appname=${APP_NAME}&apppfm=${APP_PLATFORM}&appliver=${APP_VERSION}&session_token=${WITHINGS_SESSION_TOKEN}")

status=$(jq -r '.status' <<<"$response")
if [[ "$status" != "0" ]]; then
  echo "Withings returned status ${status}: $(jq -c '.error // .body // .' <<<"$response")" >&2
  exit 1
fi

# Each measure's real value is value × 10^unit. Types: 1 = weight (kg), 6 = fat ratio (%),
# 88 = bone mass (kg). Deleted groups come back with "deleted": 1 and no measures.
jq -r '
  def measure($type):
    [.measures[] | select(.type == $type) | .value * pow(10; .unit)] | first;
  [.body.measuregrps[] | select((.deleted // 0) != 1 and .category == 1)
                       | select(any(.measures[]; .type == 1))]
  | max_by(.date)
  | if . == null then "No Withings data for today"
    else
      "Time:   \(.date | strflocaltime("%Y-%m-%d %H:%M"))\n"
      + "Weight: \(measure(1) | . * 100 | round / 100) kg\n"
      + "Fat:    \(measure(6) // null | if . == null then "–" else (. * 100 | round / 100 | tostring) + " %" end)\n"
      + "Bone:   \(measure(88) // null | if . == null then "–" else (. * 100 | round / 100 | tostring) + " kg" end)"
    end
' <<<"$response"
