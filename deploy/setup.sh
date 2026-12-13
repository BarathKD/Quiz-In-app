#!/usr/bin/env bash
# setup.sh - ONE-TIME server setup for Quiz-IN on a fresh Ubuntu 22.04 / 24.04 VPS.
# Run as root:   sudo bash setup.sh your-domain.com
# What it does (every step is explained in a comment):
#   1. installs .NET 8, Caddy (automatic HTTPS), sqlite3, git, unattended security updates
#   2. downloads the app from GitHub and builds it into /opt/quizin/app
#   3. creates /opt/quizin/quizin.env (your secrets) with random keys - you only fill in the email part
#   4. starts the app as a service that restarts itself after a crash or reboot
#   5. sets up HTTPS for your domain and a daily database backup
# Safe to run again: it will not overwrite your env file or database.
set -euo pipefail

DOMAIN="${1:-}"
if [ -z "$DOMAIN" ]; then echo "Usage: sudo bash setup.sh your-domain.com"; exit 1; fi
if [ "$(id -u)" != "0" ]; then echo "Run as root (sudo)."; exit 1; fi

REPO="https://github.com/BarathKD/Quiz-In-app.git"
BRANCH="main"
BASE=/opt/quizin

echo "== 1/6 Install packages"
export DEBIAN_FRONTEND=noninteractive
apt-get update -y
apt-get install -y git sqlite3 curl ufw unattended-upgrades debian-keyring debian-archive-keyring apt-transport-https gpg
# .NET 8 SDK (needed to build the app). On Ubuntu 22.04/24.04 it is in the normal package list.
apt-get install -y dotnet-sdk-8.0
# Caddy web server (gives free automatic HTTPS)
if ! command -v caddy >/dev/null; then
  curl -1sLf 'https://dl.cloudsmith.io/public/caddy/stable/gpg.key' | gpg --dearmor -o /usr/share/keyrings/caddy-stable-archive-keyring.gpg
  curl -1sLf 'https://dl.cloudsmith.io/public/caddy/stable/debian.deb.txt' > /etc/apt/sources.list.d/caddy-stable.list
  apt-get update -y && apt-get install -y caddy
fi
# Automatic security updates for the operating system
dpkg-reconfigure -f noninteractive unattended-upgrades || true

echo "== 2/6 Firewall (only SSH, HTTP, HTTPS are open)"
ufw allow OpenSSH && ufw allow 80/tcp && ufw allow 443/tcp
ufw --force enable

echo "== 3/6 Folders and a service user (the app does not run as root)"
id quizin >/dev/null 2>&1 || useradd --system --home $BASE --shell /usr/sbin/nologin quizin
mkdir -p $BASE/data $BASE/uploads $BASE/backups
[ -d $BASE/src/.git ] || git clone --branch $BRANCH $REPO $BASE/src

echo "== 4/6 Secrets file (created once, never overwritten)"
if [ ! -f $BASE/quizin.env ]; then
  JWT=$(openssl rand -hex 32)
  ADMINPW=$(openssl rand -base64 18 | tr -d '/+=' | cut -c1-16)
  cat > $BASE/quizin.env <<ENV
# Quiz-IN settings. Edit with: nano /opt/quizin/quizin.env   then: systemctl restart quizin
ASPNETCORE_ENVIRONMENT=Production
Database__Provider=Sqlite
ConnectionStrings__Default=Data Source=/opt/quizin/data/quizin.db
Uploads__Path=/opt/quizin/uploads
Jwt__Key=$JWT
Admin__Email=admin@$DOMAIN
Admin__Password=${ADMINPW}A1
# Email for forgot-password codes (Brevo: https://www.brevo.com/free-smtp-server/ ). Fill these 5, then restart.
Email__Host=smtp-relay.brevo.com
Email__Port=587
Email__User=
Email__Password=
Email__From=
# Real Google Play verification is not built yet: buying stays OFF until it is. (Test mode is refused in Production.)
Billing__Mode=Play
ENV
  chmod 600 $BASE/quizin.env
  echo ">>> Admin login created: admin@$DOMAIN  password: ${ADMINPW}A1   (saved in $BASE/quizin.env, change it in the admin page)"
fi

echo "== 5/6 Build and start the app"
cp "$BASE/src/deploy/update.sh" $BASE/update.sh
cp "$BASE/src/deploy/backup.sh" $BASE/backup.sh
chmod +x $BASE/update.sh $BASE/backup.sh
cp "$BASE/src/deploy/quizin.service" /etc/systemd/system/quizin.service
systemctl daemon-reload
systemctl enable quizin
bash $BASE/update.sh

echo "== 6/6 HTTPS + daily backup"
sed "s/YOUR_DOMAIN/$DOMAIN/g" "$BASE/src/deploy/Caddyfile" > /etc/caddy/Caddyfile
systemctl restart caddy
# Backup every day at 03:00 server time
( crontab -l 2>/dev/null | grep -v quizin/backup.sh; echo "0 3 * * * $BASE/backup.sh >> $BASE/backup.log 2>&1" ) | crontab -

echo
echo "DONE. Check:  https://$DOMAIN/health   and   https://$DOMAIN/admin"
echo "Point your domain's A record to this server's IP BEFORE running this (HTTPS needs it)."
