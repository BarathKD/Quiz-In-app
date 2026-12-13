# Deploy Quiz-IN on a cheap VPS (about Rs 500-800 per month)

Goal: set it up once, then check it about 15 minutes a month.

## What you need
1. A VPS with Ubuntu 22.04 or 24.04, at least 1 GB RAM (2 GB is more comfortable). Any provider with an India/Singapore region.
2. A domain name (about Rs 700-1000 per year). Point an **A record** to the VPS IP address. Wait a few minutes.
3. A free Brevo account for the forgot-password emails (300 emails per day free).

## One-time setup (about 10 minutes)
```bash
ssh root@YOUR_SERVER_IP
curl -fsSL https://raw.githubusercontent.com/BarathKD/Quiz-In-app/main/deploy/setup.sh -o setup.sh
bash setup.sh your-domain.com
```
At the end it prints your admin email and password. Save them. Then:
- open `https://your-domain.com/health` (should say ok) and `https://your-domain.com/admin`
- put the Brevo details in `nano /opt/quizin/quizin.env` (Email__User, Email__Password, Email__From), then `systemctl restart quizin`
- in the app, set the server address (EXPO_PUBLIC_API_URL) to `https://your-domain.com`

## Updating the app server later
```bash
ssh root@YOUR_SERVER_IP
bash /opt/quizin/update.sh
```
If the build fails the old version keeps running.

## Your monthly 15-minute check
- UptimeRobot (free): add a monitor for `https://your-domain.com/health`, alert to your email/phone. This tells you if the server is down.
- Run `ls -lh /opt/quizin/backups` and see new files every day.
- Run `df -h /` and make sure the disk is not nearly full.
- Run `systemctl status quizin` (should say active (running)).

## Off-server backup (do this once, important)
A backup on the same server is lost if the server is lost. Easiest free way: install rclone and connect Google Drive.
```bash
apt-get install -y rclone
rclone config      # new remote, name it exactly: backup , type: drive, follow the steps
```
After that the daily backup also uploads to a `quizin-backups` folder in your Drive automatically.

## Restore from a backup
```bash
systemctl stop quizin
cp /opt/quizin/backups/quizin-YYYY-MM-DD.db /opt/quizin/data/quizin.db
chown quizin:quizin /opt/quizin/data/quizin.db
systemctl start quizin
```

## Troubleshooting
- App will not start: `journalctl -u quizin -n 50`
- HTTPS not working: the domain A record is not pointing to the server yet, or ports 80/443 are blocked. `journalctl -u caddy -n 50`
- Forgot-password email not arriving: check the Email__ values in `/opt/quizin/quizin.env`.

## Important limits (honest notes)
- **Paid packs:** real Google Play verification is not built yet, so the server refuses test purchases in production. Buying works only after the Play billing step is done.
- **Database changes after launch:** this setup uses SQLite. SQLite is created from the code on the first start and is NOT updated by migrations. Before launch you can delete the database and start again. After real users exist, a schema change needs a proper SQLite migration - ask Claude to add it before making the change.
- **One server only:** SQLite means one server. That is fine for thousands of daily users. When you outgrow it, move to Azure SQL (SQL Server migrations are ready).
