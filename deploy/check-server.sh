#!/bin/sh
# Checks a running demo server. Needs curl and jq.
#   deploy/check-server.sh http://localhost:5080          /health answers
#   deploy/check-server.sh http://localhost:5080 change   also starts the laser on demo job 1018
#   deploy/check-server.sh http://localhost:5080 kept     also checks that job 1018 is still In Progress, for
#                                                         example after the container was replaced
set -eu
url=${1:?Give the server address, for example http://localhost:5080}
step=${2:-health}

tries=0
until curl -fsS "$url/health" >/dev/null 2>&1; do
    tries=$((tries + 1))
    if [ "$tries" -ge 60 ]; then echo "No answer from $url/health after 60 s." >&2; exit 1; fi
    sleep 1
done
echo "health: $(curl -fsS "$url/health")"

job() { curl -fsS "$url/api/v1/jobs/1018" | jq -r "$1"; }
case $step in
    health) ;;
    change)
        curl -fsS -X POST -H 'Content-Type: application/json' \
            -d "{\"version\": $(job .version), \"operator_id\": 1}" "$url/api/v1/jobs/1018/laser/start" >/dev/null
        echo "job 1018: $(job .job_status_id), laser started"
        ;;
    kept)
        status=$(job .job_status_id)
        echo "job 1018: $status"
        if [ "$status" != "In Progress" ]; then echo "The data was not kept: job 1018 is $status." >&2; exit 1; fi
        ;;
    *) echo "Unknown step $step: use health, change or kept." >&2; exit 2 ;;
esac
