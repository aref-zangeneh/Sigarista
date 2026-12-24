#!/usr/bin/env bash
# Safe periodic disk cleanup for Sugarista production server.
# NEVER touches Docker volumes, running containers, or database backups.
#
# Usage:
#   ./scripts/cleanup-disk.sh            # run cleanup
#   ./scripts/cleanup-disk.sh --dry-run  # preview disk usage only
#
# Recommended cron (every 2 days at 04:00):
#   0 4 */2 * * /path/to/Sugarista-Project/scripts/cleanup-disk.sh >> /var/log/sugarista-cleanup.log 2>&1

set -euo pipefail

DRY_RUN=0
if [ "${1:-}" = "--dry-run" ]; then
  DRY_RUN=1
fi

BUILD_CACHE_UNTIL="${BUILD_CACHE_UNTIL:-48h}"
JOURNAL_MAX_SIZE="${JOURNAL_MAX_SIZE:-200M}"
JOURNAL_MAX_AGE="${JOURNAL_MAX_AGE:-7d}"

ts() { date '+%Y-%m-%d %H:%M:%S'; }
log() { printf '[%s] %s\n' "$(ts)" "$*"; }

log "=== Sugarista disk cleanup started (dry_run=${DRY_RUN}) ==="
df -h / | tail -n 1 || true

if command -v docker >/dev/null 2>&1; then
  docker system df || true

  if [ "$DRY_RUN" -eq 0 ]; then
    log "Removing dangling unused Docker images (volumes untouched)..."
    docker image prune -f || true

    log "Removing stopped Docker containers older than ${BUILD_CACHE_UNTIL}..."
    docker container prune --filter "until=${BUILD_CACHE_UNTIL}" -f || true

    log "Pruning Docker build cache older than ${BUILD_CACHE_UNTIL}..."
    docker builder prune --filter "until=${BUILD_CACHE_UNTIL}" -f || true
    # Cap remaining unused build cache to 2GB on Docker versions supporting --reserved-space/--keep-storage
    docker builder prune --keep-storage=2GB -f >/dev/null 2>&1 || true
  fi
fi

if [ "$DRY_RUN" -eq 0 ]; then
  if command -v journalctl >/dev/null 2>&1; then
    log "Vacuuming systemd journal logs (max ${JOURNAL_MAX_SIZE}, ${JOURNAL_MAX_AGE})..."
    journalctl --vacuum-time="${JOURNAL_MAX_AGE}" --vacuum-size="${JOURNAL_MAX_SIZE}" || true
  fi

  if command -v apt-get >/dev/null 2>&1; then
    log "Cleaning apt package cache..."
    apt-get clean || true
  fi
fi

log "Disk usage after cleanup:"
df -h / | tail -n 1 || true
if command -v docker >/dev/null 2>&1; then
  docker system df || true
fi
log "=== Sugarista disk cleanup finished ==="
