#!/usr/bin/env bash
# backup.sh - daily backup of the database and uploaded images. Runs from cron at 03:00.
# Keeps the last 14 days in /opt/quizin/backups. IMPORTANT: also copy that folder to another place
# (see DEPLOY.md "Off-server backup"), because a backup on the same server is lost if the server is lost.
set -euo pipefail
BASE=/opt/quizin
STAMP=$(date +%F)
# sqlite3 ".backup" makes a safe copy even while the app is running
sqlite3 $BASE/data/quizin.db ".backup '$BASE/backups/quizin-$STAMP.db'"
tar -czf $BASE/backups/uploads-$STAMP.tar.gz -C $BASE uploads
# Delete backups older than 14 days
find $BASE/backups -type f -mtime +14 -delete
# Optional off-server copy: if rclone is set up with a remote named "backup", upload there too
if command -v rclone >/dev/null && rclone listremotes | grep -q '^backup:'; then
  rclone copy $BASE/backups backup:quizin-backups --max-age 2d
fi
echo "$(date) backup ok: $STAMP"
