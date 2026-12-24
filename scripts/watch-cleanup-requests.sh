#!/usr/bin/env bash
# Host-side watcher that executes scripts/cleanup-disk.sh whenever the Admin Panel
# queues a safe cleanup request inside the shared api-logs Docker volume.
# Zero Docker socket exposure inside the API container!
#
# Install on server (checks every minute):
#   (crontab -l 2>/dev/null; echo "* * * * * /root/Sugarista-Project/scripts/watch-cleanup-requests.sh >> /var/log/sugarista-cleanup.log 2>&1") | crontab -

set -euo pipefail

export PATH="/usr/local/sbin:/usr/local/bin:/usr/sbin:/usr/bin:/sbin:/bin"

SCRIPT_DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
CLEANUP_SCRIPT="${SCRIPT_DIR}/cleanup-disk.sh"
LOCK_FILE="/tmp/sugarista-cleanup-watcher.lock"

# Prevent overlapping runs
exec 9>"$LOCK_FILE"
if ! flock -n 9; then
  exit 0
fi

# Find the api-logs Docker volume mountpoint dynamically (works with any Compose project prefix).
VOLUME_NAME="$(docker volume ls --format '{{.Name}}' | grep -E '(_|^)api-logs$' | head -n 1 || true)"
if [ -z "$VOLUME_NAME" ]; then
  exit 0
fi

MOUNTPOINT="$(docker volume inspect "$VOLUME_NAME" --format '{{.Mountpoint}}' 2>/dev/null || true)"
if [ -z "$MOUNTPOINT" ] || [ ! -d "$MOUNTPOINT" ]; then
  exit 0
fi

REQUEST_FILE="${MOUNTPOINT}/.cleanup-request"
STATUS_FILE="${MOUNTPOINT}/.cleanup-status.json"

if [ ! -f "$REQUEST_FILE" ]; then
  exit 0
fi

# Remove trigger immediately so a retry won't double-run.
rm -f "$REQUEST_FILE"

DISK_BEFORE="$(df -h / | awk 'NR==2 {print $3 " / " $2 " (" $5 " مصرف، " $4 " آزاد)"}')"
STATUS="ok"
MSG="پاکسازی Docker Build Cache، ایمیج‌های بلااستفاده و لاگ‌های قدیمی با موفقیت انجام شد."

if ! "$CLEANUP_SCRIPT"; then
  STATUS="error"
  MSG="بخشی از پاکسازی با خطا مواجه شد؛ لاگ سرور را بررسی کنید."
fi

DISK_AFTER="$(df -h / | awk 'NR==2 {print $3 " / " $2 " (" $5 " مصرف، " $4 " آزاد)"}')"
COMPLETED_AT="$(date -u '+%Y-%m-%dT%H:%M:%SZ')"

cat >"$STATUS_FILE" <<EOF
{
  "completedAt": "${COMPLETED_AT}",
  "status": "${STATUS}",
  "diskBefore": "${DISK_BEFORE}",
  "diskAfter": "${DISK_AFTER}",
  "message": "${MSG}"
}
EOF
