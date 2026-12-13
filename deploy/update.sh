#!/usr/bin/env bash
# update.sh - get the newest code from GitHub, build it and restart the app. Run as root: sudo bash /opt/quizin/update.sh
# Also called once by setup.sh. If the build fails the OLD version keeps running.
set -euo pipefail
BASE=/opt/quizin
cd $BASE/src
git pull --ff-only
# Build into a new folder first, so a failed build never breaks the running app
rm -rf $BASE/app.new
dotnet publish backend/QuizIn.Api/QuizIn.Api.csproj -c Release -o $BASE/app.new
# Swap the folders and restart
systemctl stop quizin 2>/dev/null || true
rm -rf $BASE/app.old
[ -d $BASE/app ] && mv $BASE/app $BASE/app.old
mv $BASE/app.new $BASE/app
chown -R quizin:quizin $BASE/app $BASE/data $BASE/uploads
systemctl start quizin
sleep 4
curl -sf http://127.0.0.1:5000/health && echo " <- app is healthy" || { echo "APP DID NOT START. See: journalctl -u quizin -n 50"; exit 1; }
