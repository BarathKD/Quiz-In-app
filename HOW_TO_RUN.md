# How to run and check Quiz-IN (GitHub Codespaces)

## 1. Get the latest code
```bash
cd /workspaces/Quiz-In-app
git checkout ui-redesign
git pull
```

## 2. Backend (Terminal 1)
```bash
cd backend/QuizIn.Api
rm -f quizin.db*
dotnet run --urls http://0.0.0.0:5080
```
- `rm -f quizin.db*` is needed after any schema change (SQLite uses EnsureCreated, no migrations).
- In the Codespaces **Ports** tab, set port **5080** to **Public** (Private gives HTTP 401 in the app).

## 3. Admin web check
Open `https://<codespace-name>-5080.app.github.dev/admin`
- Login: `admin@quizin.local` / `Admin@12345`
- **Settings**: Levels, Exam mode, Ads, Daily reminder.
- **Packs**: create a paid pack (Free levels = 1).
- **Bulk import**: import questions.

## 4. App (Terminal 2)
```bash
cd /workspaces/Quiz-In-app
npm install
EXPO_PUBLIC_API_URL=https://<codespace-name>-5080.app.github.dev npx expo start --tunnel
```
Scan the QR code with Expo Go on the phone.

## 5. What to check in the app
- Sign up / log in / Forgot password (dev returns the code on screen/log).
- Categories > Levels: a paid pack makes Level 2+ show a lock; tap > Paywall > Buy (test mode) > unlocked.
- Mock test (Difficulty screen), Daily challenge, Challenge mode (revive).
- Ads: after every N finished quizzes the log shows `[ads] interstitial would show now`; a grey "Ad banner (placeholder)" box shows in dev only. Turning Ads off in admin hides it (restart the app).

## 6. Automatic checks (CI)
Every push runs: backend build + smoke test (SQLite), the same smoke test on SQL Server, and the Expo bundle check.
Locally the smoke test is: `bash backend/smoke-test.sh` while the API is running (needs curl and jq).

## 7. After changing database classes
Actions > **Add EF migration** > Run workflow (give a name), then `git pull`. See QUIZ_IN_PROJECT_PLAN.md > Database migrations.
