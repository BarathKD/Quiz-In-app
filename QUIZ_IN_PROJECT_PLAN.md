# Quiz-In: Project Handoff & Roadmap

> Paste this whole file at the start of a new chat and say: "Continue Quiz-In from this plan, start at the first unchecked item."
> Repo: https://github.com/BarathKD/Quiz-In-app (owner: Barath, fresher .NET developer, India)

## Goal
Ship Quiz-In on the Google Play Store with:
- Real backend (user login + data stored on server)
- Ads (AdMob)
- Paid levels / difficulty (Google Play Billing), all controlled from the Admin panel

## Current state (as of 2026-11-18, code review of `main`)
- React Native 0.81 + Expo SDK 54, React Navigation (native-stack). `expo-router` is installed but unused.
- Storage: everything in AsyncStorage (`utils/storage.js`): users, questions, categories, progress, session. No backend.
- Flow: Splash -> Login -> Categories -> Subcategories -> Subjects -> Difficulty -> Levels (50 questions each) -> Quiz -> QuizSummary. Admin screen manages categories, questions (CSV/JSON import), images, timers.
- Android package: `com.barath78.Quizin`. EAS project id already in `app.json`; `eas.json` has `preview` (apk) and `production`.

## Known problems to fix first (Phase 1)
- [x] Remove hardcoded admin (`admin@quiz.com` / `admin123`), the "Login as Admin" and "Login as Student" demo buttons, and mock Google login in `screens/LoginScreen.js` and `utils/storage.js`.
- [x] Levels vs Quiz question-count mismatch: `LevelsScreen` passes `subject || undefined` to `getQuestionsByFilter`, `QuizScreen` filters strictly to no-subject. Make both use the same filter.
- [x] `QuizSummaryScreen` retry / next-difficulty does not pass `levelStart`, `levelEnd`, `levelNumber`; next difficulty skips the Levels screen.
- [x] Progress is stored per difficulty, not per level (`updateUserProgress` key has no level). Passing Level 1 marks the whole difficulty complete.
- [x] Pass rule: a wrong answer restarts the quiz, so the 70% pass logic is dead code; summary tip says "5 minutes per question" but timer is per quiz. Decide the rule and make text match.
- [x] `handleTimeout` is called inside a `setTimeLeft` updater (side effect in updater). Move it to an effect.
- [x] CSV import: naive `split('\n')`, no escaped quotes, no multi-line fields.
- [x] Delete dead code: `LogicScreen.js`, `ClassesScreen.js`, `BoardsScreen.js`, `utils/sampleData.json`, duplicate `eslint.config.mjs` (done). Still open: remove unused `expo-router` dependency (needs `npm uninstall` + lockfile check).

## How to verify Phase 1 is really done (manual test on phone)
Run: `git pull`, `npm install`, `npx expo start -c`, open in Expo Go.
- [ ] Login screen has only Email, Password, Login, Sign up. No Admin / Student / Google buttons.
- [ ] Sign up with a new email (6+ chars password), then Login works. Wrong password is rejected.
- [ ] Dev admin login works in Expo Go: `admin@quiz.com` / `admin123` (dev mode only).
- [ ] As admin, import a CSV with a comma and a quote inside a question; it imports correctly.
- [ ] Add 60+ easy questions to one subcategory. Levels screen shows 2 levels; the count matches the questions that appear in the quiz.
- [ ] As a normal user: Level 2 is locked (lock icon) until Level 1 is passed.
- [ ] Answer every question correctly in Level 1 -> summary shows PASSED + "Next Level (2)". Tap it: Level 2 starts.
- [ ] Answer one wrong -> quiz restarts. Try Again on summary reopens the SAME level.
- [ ] Pass all levels of Easy -> "Try Medium" appears and Medium unlocks. Before that, Medium stays locked.
- [ ] Let the timer reach 0 -> "Time's Up" alert appears once, View Results works.
- [ ] Close and reopen the app: you stay logged in; Logout returns to Login.

## Roadmap

### Phase 1: Clean and stabilise the app (no new features)
- [x] Fix every item in the list above
- [x] Add a single `api` layer (`utils/api.js`) so screens never call AsyncStorage directly (makes Phase 2 a swap, not a rewrite)

### Phase 1B: New look + local-only pages (no backend needed, works now)
- [x] Redesign: "Mayil" peacock palette (no yellow/red brand colors), Tamil-first + English, animations (branch merged to main)
- [x] Leaderboard tab (points = passed levels x 50 x difficulty weight; this device's accounts only)
- [x] Settings page: language, privacy policy link, about/version, logout, delete account (local data wipe now; server delete in Phase 2). Sound toggle dropped: the app has no sounds yet. Privacy URL is set in `utils/config.js`. Play Console target audience: choose 13+ (avoid Families Policy).
- [x] Wrong-answers review + Bookmarks (star in quiz, lists under Profile): save missed/starred questions per user, "practice my mistakes" quiz
- [x] Daily Challenge (same 10 questions for everyone each day, 10 min timer, streak counts only if all answered): 10 random questions per day, streak counter, "done today" state (streak stored locally for now)
- [x] Achievements / Badges (8 badges): first level, 7-day streak, category master, 100 correct. Computed from progress, shown on Profile
- [x] Restyle AdminScreen + components/admin to the Mayil theme

### Phase 2: Backend (ASP.NET Core Web API + EF Core + PostgreSQL or SQL Server)
- [x] Create `QuizIn.Api` project in `/backend/QuizIn.Api` (written, NOT yet compiled: no .NET SDK in Claude's sandbox; build it in Codespaces with `dotnet build` and report errors)
- [x] Entities (written): User, Category, Subcategory, Subject, Question, Level/Difficulty, Progress, Purchase, AdConfig
- [~] Auth: register/login/me/delete-account done (BCrypt, JWT 7 days, Admin role, first admin from config). Forgot password DONE (6-digit e-mailed code, 15 min, 5 tries, rate limited; needs `Email__*` SMTP settings in production). Refresh token / token revoke after reset still TODO
- [x] Endpoints DONE and CI-tested: categories, questions (filters), admin CRUD, CSV/JSON/Excel import, levels, answers, daily, bookmarks, mistakes, reports, leaderboard, settings. TODO: category/subject images (file storage decision)
- [ ] Deploy to a free/cheap host (Azure App Service, Render or Railway) + managed DB; HTTPS only
- [~] Global leaderboard on the server: all-time DONE (server computes points). TODO: weekly tab
- [x] Move Daily Challenge streak, bookmarks and wrong-answers to the server (sync across devices); badges are computed from synced progress
- [x] Settings: real "delete my account" endpoint (Play policy)
- [~] Web admin panel (ASP.NET Core MVC, inside QuizIn.Api): DONE = Dashboard, Content, Questions CRUD + search + bulk delete, bulk import v2 (Excel/CSV/JSON, preview, duplicates, difficulty split, undo, history), Reports, Users, Game Settings. TODO: Leaderboard control, user ban/reset, dashboard charts, images
- [x] Mobile app: login/signup against the API, JWT in `expo-secure-store`, data from API with offline cache and offline write queue (works when `EXPO_PUBLIC_API_URL` is set)

### Phase 3: Paid levels / difficulty
- [ ] Use Google Play Billing (required by Play policy for digital content, not Razorpay/UPI inside the app). Library: `react-native-iap` or RevenueCat
- [ ] Admin panel: per category / subcategory / subject / difficulty / level -> `isPaid`, `price tier` (Play product id), `free preview count`
- [ ] Backend: verify purchase tokens with the Google Play Developer API, store `Purchase`, return `unlocked` flags per user
- [ ] App: lock icon + paywall screen, restore purchases
- [ ] Store / Premium page: unlock levels, remove ads, purchase history, restore purchases
- [ ] Admin: Paid content manager + purchases list
- Done (test mode): paid unit = pack (subcategory or subject, `FreeLevels` free per difficulty). Backend `PaidPack`/`Purchase`, locked questions masked in GET /api/questions, `/api/packs`, `/api/purchases` (`Billing:Mode` Test accepts `TEST-` tokens, Development only by default), admin page `/admin/packs`, app `PaywallScreen` + level lock + `utils/billing.js`, exam/daily skip locked. CI smoke tests cover it.
- [ ] Still to do: real Google Play verification on the server (Play Developer API), real purchase in `utils/billing.js` (react-native-iap), restore purchases, purchases list in admin
- [ ] Needs a dev build (EAS), will not work in Expo Go

### Phase 4: Ads
- [ ] AdMob account + app id; library `react-native-google-mobile-ads` (EAS dev build required)
- [ ] Banner on Categories/Levels, interstitial after quiz summary (frequency-capped), optional rewarded ad "unlock one level"
- [x] Admin panel Ads control (done): master switch, banner, interstitial every N quizzes, rewarded revive, hide ads for buyers. App rules in `utils/ads.js`, `components/AdBanner.js` placeholder (real AdMob SDK still to add in the SHOW spots)
- [ ] Paid users: no ads (optional, decide)
- [ ] Use Google test ad IDs until the app is approved
- [ ] Rewarded ad: watch to unlock one level or get a hint (appears on Store page too)

### Phase 5: Play Store release
- [ ] Google Play Developer account (one-time fee, done by Barath)
- [ ] App icon, feature graphic, screenshots, short/long description
- [ ] Privacy policy URL (required: ads + accounts + purchases), Data safety form, content rating
- [ ] Account deletion option (Play policy for apps with accounts)
- [ ] `eas build -p android --profile production` (AAB), upload to Internal testing -> Closed testing (new personal accounts must run a closed test with testers before production) -> Production
- [ ] Exam packs content ready before launch: TNPSC (Group 1/2/4), TET, TRB, NEET, school boards. Content work, add as categories (Tamil + English). Start with 1-2 packs, add more after launch
- [ ] Admin: Announcements, Question quality (reports, duplicates, draft/publish), Settings (force-update flag, maintenance mode), backup/export, audit log
- [ ] Remove all `console.log` debug output, set versionCode via `autoIncrement`

### Phase 6: After launch
- [x] Daily reminder notification: local, controlled from the admin Settings page (on/off, time, Tamil + English text); players have no switch in the app (they would forget it is off). Server-sent push (announcements, tournaments) still TODO
- [ ] Weekly tournaments / reset rewards, friends leaderboard
- [ ] More exam packs from user feedback, analytics-driven content

## Things only Barath can do (I cannot do these)
- Create Google Play Developer account, AdMob account, Play Console in-app products / merchant profile
- Connect GitHub to Claude with push access so changes can be committed directly
- Choose backend host and pay for it if not free tier
- Run `eas login` / `eas build` on his machine, test on a real phone

## Decisions log
- Backend stack: ASP.NET Core (chosen so the project also strengthens his .NET portfolio). Change only if Barath says otherwise.
- Payments: Google Play Billing only.
- (add new decisions here)

## Progress log
- 2026-11-18: Code review done, roadmap written.
- 2026-11-18: Phase 1 done. Auth: no hardcoded admin / demo buttons / mock Google; passwords salted-SHA-256 hashed (stop-gap until backend); session no longer stores secrets; legacy plain-text accounts upgrade on login. Dev-only test admin `admin@quiz.com` / `admin123` exists ONLY when `__DEV__` (Expo Go / dev build), never in release builds, so the Admin panel cannot be opened in a release APK until the Phase 2 backend has real admin login.
  Levels: Levels and Quiz now use the same question filter; levels unlock one after another; progress is stored per level (`markLevelPassed`), a difficulty completes only when all its levels are passed; summary has Next Level / Try Again (same level) / next difficulty (via Levels screen). A level is passed only when every question is correct (wrong answer restarts).
  Also: timeout handled in an effect (not in a state updater), proper CSV parser, all screens import from `utils/api.js`. Checks: eslint 0 errors, `expo export --platform android` bundles OK, CSV parser tested. NOT tested on a real device.
- 2026-11-20: Redesign + Leaderboard merged to main (ee70bd3). Plan reorganised: Phase 1B (local pages) added, new pages placed in phases.
- 2026-11-20: Phase 1B built (Settings, Daily Challenge, Mistakes, Bookmarks, Achievements, admin recolor). Storage logic tested with mocked AsyncStorage; lint 0 errors; bundle OK; NOT tested on a device.
- 2026-11-20: Phase 2 step 1-2 written: backend skeleton, all entities, DbContext, JWT auth endpoints. Dev DB = SQLite (Codespaces), prod = SQL Server (Azure SQL free tier). Decision: office PC cannot install tools, so all dev happens in Codespaces.
- 2026-11-20: Backend auth tested OK in Codespaces (register/login/admin). Step 3 written: content endpoints + CSV import + `backend/smoke-test.sh`.
- 2026-11-20: Smoke test PASSED in Codespaces. Admin web v1 written (login, dashboard, content tree, questions CRUD, CSV import) in the same project; login rate limiting added. NOT yet compiled.
- 2026-11-21: Admin web parity pass (written, not compiled): sample categories seeded in Development, category edit (name/description/timer/opacity/renames/subject timers), question search, bulk delete, JSON import + paste import. STILL MISSING vs the old in-app admin: category background images and subject images (needs file storage decision), Excel .xlsx import (use CSV UTF-8 instead).
- (old) build + try /admin in Codespaces, then progress/daily/leaderboard endpoints. (earlier: build backend in Codespaces, then content endpoints. (earlier: test Phase 1B on phone), then Phase 2 (backend). Start with the data model + auth endpoints, then swap `utils/api.js` to call them.

## Redesign progress (branch `ui-redesign`)
- New "Mayil" (peacock) palette in `utils/theme.js`: peacock blue-teal, lotus violet, jasmine white.
  **Do NOT use yellow or red as brand colors** (TVK party colors). Red only for wrong answers/errors.
- Tamil-first bilingual UI (`utils/i18n.js`, `useLang()`), Baloo Thambi 2 headings, fade/press/shake animations.
- Done: Splash, Login, Categories, Subcategories, Subjects, Difficulty, Levels, Quiz, QuizSummary, header, bottom nav.
- Leaderboard tab added (points = passed levels x 50 x difficulty weight 1/2/3; local accounts only until backend).
- Not yet restyled: AdminScreen and components/admin/* (still old palette).
- Test: `git fetch origin && git checkout ui-redesign && npm install && npx expo start --tunnel -c`


## Admin UI plan (build with Phase 2 backend)
Recommended: web admin panel (ASP.NET Core MVC) calling the same API; the in-app AdminScreen stays for quick edits.
Pages, by priority:
1. Dashboard: users, daily actives, quizzes taken, pass rate, top categories, ad and revenue summary.
2. Content manager: categories, subcategories, subjects, questions (add/edit/delete, CSV/JSON import, Tamil + English fields, image upload, timer, background opacity).
3. Paid content manager: price per level or difficulty, free vs paid toggle, Google Play product IDs, purchase list.
4. Ads control: AdMob on/off, ad frequency, placements (banner, interstitial after quiz, rewarded to unlock), test-ad switch.
5. Users: list, search, block/unblock, reset progress, purchases per user.
6. Leaderboard control: reset weekly/monthly, hide users, adjust point weights.
7. Announcements and daily challenge: push message text, featured quiz of the day.
8. Question quality: reported questions, duplicate finder, draft/publish.
9. Settings and audit: app version/force-update flag, maintenance mode, backup/export, admin action log.

## App pages summary (where each is scheduled)
| Page | Phase |
|---|---|
| Home, Profile, Leaderboard (local) | done |
| Settings, Wrong answers + Bookmarks, Daily Challenge, Achievements | 1B |
| Global leaderboard (weekly/all-time), synced streaks and badges | 2 |
| Store / Premium | 3 |
| Rewarded-ad unlock | 4 |
| Exam packs (TNPSC, TET, TRB, NEET) content | 5 (start earlier if content is ready) |

## Privacy policy
- Page: `docs/privacy.html`, hosted by GitHub Pages (Settings > Pages > main /docs) at https://barathkd.github.io/Quiz-In-app/privacy.html
- It describes the CURRENT local-only app. Update it (and the Play Data safety form) before releasing Phase 2 (server accounts), Phase 3 (purchases) and Phase 4 (AdMob).

## Server mode (app <-> backend)
- `utils/config.js`: `API_BASE_URL` (or env `EXPO_PUBLIC_API_URL`). Empty = local mode (all data on the phone, as before).
- `utils/server.js`: HTTP client, JWT in expo-secure-store, offline cache of content, per-session memory cache.
- `utils/api.js`: in server mode swaps accounts, content, progress, bookmarks, mistakes, daily, leaderboard to the backend; screens unchanged.
- Admins use the web panel (`/admin`); in server mode the app opens the normal home screen for them.
- Offline: writes made offline are queued and replayed in order (permanent 4xx dropped); content and `me` data cached in AsyncStorage (fine for a few thousand questions).
- Before release: deploy backend (HTTPS), set `API_BASE_URL`, update privacy policy + Play Data safety form (accounts now stored on a server).

## Admin bulk import (v2)
- Flow: choose file / paste -> preview (status per row, tick/untick) -> Import -> result page.
- Excel/CSV columns: category, subcategory, subject, difficulty, question, A, B, C, D, answer, explanation (+ optional `qid` to update an exported question). Old header-less layout still accepted.
- Difficulty split: rows without a difficulty can be split by count (drag bar) e.g. 20 easy / 30 medium / 50 hard.
- Duplicate policy (skip / update / add), shuffle options, error report (Excel), undo per import, import history, Excel export of filtered questions.
- New table `ImportBatches` + `Questions.ImportBatchId`: delete the dev DB (`rm -f quizin.db*`) after pulling.
- Done after this: Game Settings page, challenge mode, offline queue. Still next: leaderboard bonus for challenge wins.

## Game settings (web-controlled)
- Admin > Settings: questions per level, pass marks, challenge (on/off, questions per round, rounds, seconds per question by difficulty, revives, bonus multiplier), daily challenge (count, minutes).
- Stored as JSON in `AppSettings` (key "game"), served at `GET /api/settings`; the app loads it at start (`loadGameSettings`), cached for offline. Local mode keeps built-in defaults.
- New table: delete the dev DB (`rm -f quizin.db*`) after pulling. Set questions per level BEFORE launch.

## Progress log (Nov 21-26)
- 2026-11-21..24: Bulk import v2, duplicate policy, game settings (practice + challenge modes, revives via ad placeholder), force-update gate, question reports, offline write queue, forgot password (backend + app screen), all verified by GitHub Actions CI (`.github/workflows/ci.yml`: backend build + `backend/smoke-test.sh` + app bundle).
- 2026-11-24: New animated bilingual splash (3D-looking floating cards merge into the logo, Tamil first then English; tap to skip; waits for the full animation). Native splash colour = #062F3A.
- 2026-11-26: Daily reminder notification (`utils/reminder.js`, `expo-notifications`); same day moved control to the admin web: Admin > Settings > Daily reminder. Local mode and server mode both use it. Works in Expo Go for local notifications; fully reliable in a real build.
- Gotcha: after a Codespace restart port 5080 goes back to Private -> app shows HTTP 401. Set it Public again.
- Gotcha: new tables need `rm -f quizin.db*` before `dotnet run` in dev, then re-import questions.

## NEXT (in order)
1. ~~Exam mode / mock test~~ DONE 2026-11-26 (Difficulty screen > Mock test; admin Settings > Exam mode; server grades + rank; table `ExamResults`)
2. ~~Leaderboard bonus for challenge wins~~ DONE 2026-11-28 (table `ChallengeWins`; first win per subject + difficulty = 50 x weight x admin multiplier extra points; win count shown in the leaderboard and used for the "challenger" badge on any device)
3. Deploy backend: Azure App Service/other free host + Azure SQL, HTTPS, persistent `Uploads:Path`, SQL Server migrations, SMTP (Brevo) for forgot-password
4. Real AdMob (Phase 4) + Play Billing (Phase 3) need an EAS dev build
5. Play Store release checklist (Phase 5), update privacy policy + Data safety form for server accounts, ads, notifications

## Exam mode (mock test)
- App: Difficulty screen > "Mock test" card (all difficulties mixed, N random questions, ONE timer, negative marking, answers shown only at the end, question palette, auto-submit at 0, leave-confirmation). Result = score, pass/fail, rank, review of every answer. Answered questions feed "My mistakes".
- Admin > Settings > Exam mode: on/off, questions per test (25), minutes (30), negative marking % (25), pass mark % (40).
- Server: `POST /api/me/exams` re-grades from stored correct options (anti-cheat), saves `ExamResults`, returns rank = position by best percent among all players who took the same subcategory/subject test. Offline: the result is queued and the rank shows next time only on the server side.
- New table: delete the dev DB (`rm -f quizin.db*`) after pulling.

## Coding rule: comments everywhere
- Every file starts with a short comment (what it is, what it talks to). Every function, handler, state group, endpoint, entity and non-obvious line has a comment in simple English, so the owner can open the code and find a problem manually.
- Added to all existing code on 2026-11-28 (comment-only change, checked by diffing the code with comments removed). Every new feature must follow the same rule.

## Azure deployment plan (written 2026-11-30, for review / second opinion)
Goal: put `backend/QuizIn.Api` online with HTTPS so the Play Store app (and the admin web) can use it 24/7.

### What is already in the code (nothing to build, only configure)
- Switch database by config: `Database:Provider` = `Sqlite` (dev) or `SqlServer`; connection string `ConnectionStrings:Default`.
- Secrets come from environment variables (ASP.NET format with double underscore): `Jwt__Key` (32+ characters, REQUIRED, app refuses to start without it), `Admin__Email` + `Admin__Password` (creates the first admin once), `Email__Host/Port/User/Password/From/FromName` (SMTP for forgot-password; without it codes only go to the log), `Uploads__Path` (folder for category/subject images).
- Reverse-proxy headers are handled (`UseForwardedHeaders`), so HTTPS behind Azure works.
- CI (`.github/workflows/ci.yml`) already builds and smoke-tests the API on every push, so a deploy step can be added to the same workflow later.

### Known gaps to fix BEFORE deploying
1. **No EF migrations yet.** The app uses `EnsureCreated()` (fine for the dev SQLite file, which we delete on every schema change). On a real SQL Server database `EnsureCreated` can never alter tables, so every future schema change would need a manual reset. Fix: create the first migration (`dotnet ef migrations add Initial`), commit the `Migrations` folder; the app already calls `Migrate()` when migrations exist.
2. **SQL Server never tested.** CI runs on SQLite only. Cascade-delete paths were designed to be SQL Server safe (ExamResult/ChallengeWin have no FK to Subject on purpose), but it must be tried once against a real SQL Server (e.g. a `mcr.microsoft.com/mssql/server` container in CI, or the first Azure deploy).
3. **Uploads folder.** Images are saved on disk (`Uploads__Path`). On Azure App Service only `/home` is persistent; use `/home/uploads`. (Later option: Azure Blob Storage.)
4. **Admin password** must be a strong one, set only through an environment variable, never committed.
5. **Rate limits** are per IP and the app is behind a proxy: check that the forwarded IP is used (it is configured, verify after deploy).
6. **Tokens:** JWT lives 7 days and there is no revoke list (a reset password does not log out other phones). Acceptable for launch, listed as TODO.

### Steps (Azure, with a free account that needs a card)
1. Create the Azure free account (card for verification, $200 credit for 30 days, then pay-as-you-go; set a budget alert, e.g. 500 rupees).
2. Resource group `quizin-rg`, region close to India (Central India).
3. Azure SQL Database (use the free/serverless offer if the account shows it, auto-pause on; else the cheapest Basic tier). Allow Azure services in the SQL firewall.
4. App Service (Linux, .NET 8). The F1 free plan has daily CPU limits and no Always On, so the app sleeps: fine for testing, not for real users. Use B1 (low monthly cost) for launch.
5. App settings (environment variables): the list above plus `Database__Provider=SqlServer`, `ConnectionStrings__Default=<Azure SQL string>`, `ASPNETCORE_ENVIRONMENT=Production`.
6. Deploy from GitHub: add a `deploy` job to the CI workflow after the smoke test passes (publish profile as a GitHub secret).
7. Open `https://<app>.azurewebsites.net/admin`, log in, import the questions with Bulk import, check `/api/settings`.
8. Set `API_BASE_URL` in `utils/config.js` (or `EXPO_PUBLIC_API_URL` in the EAS build) to the https URL. The Codespaces URL is for testing only.
9. SMTP: create a free Brevo (or similar) account, set the `Email__*` variables, test Forgot password end to end.
10. Backups: turn on Azure SQL automated backups (default) and export questions regularly from Admin > Questions > Export.

### Cheaper / simpler alternatives to compare
- Another host with a Docker/.NET runtime and a managed SQL Server or Postgres. Free tiers usually sleep after idle (about 30-60 s first request), which is bad for a quiz app.
- Staying on Codespaces for testing until the Play Store release is close (zero cost). Recommended until then.

### Questions to ask a reviewer
- Is Azure App Service B1 + Azure SQL (free/serverless or Basic) a sensible cost/benefit for a first launch of a quiz app in India, or is a small VPS + SQL Server/Postgres better?
- Is it better to switch the database to PostgreSQL (cheaper hosting) before launch, or keep SQL Server (the author's main skill)?
- Should images go to Azure Blob Storage from day one?
- Any security gaps in: JWT without revoke, rate limits, admin cookie login, import endpoints?

## Database migrations (done)
- Production = SQL Server with EF migrations (`backend/QuizIn.Api/Data/Migrations`, SQL Server only). SQLite (local dev) still uses EnsureCreated: after a schema change delete `quizin.db*`.
- After ANY change to `Models/Entities.cs` or `Data/AppDbContext.cs`: GitHub > Actions > "Add EF migration" > Run workflow (choose branch, give a name like `AddSomething`). It commits the migration; then `git pull`.
- CI job "SQL Server smoke test" runs the whole smoke test against a real SQL Server using these migrations.

## Deployment (kit ready)
- Chosen: cheap VPS + SQLite, automated. Files in `deploy/` (setup.sh, update.sh, backup.sh, Caddyfile, quizin.service) and guide `DEPLOY.md`.
- Still to do: user buys VPS + domain, runs setup.sh, Brevo SMTP, UptimeRobot, rclone backup. Before real users: SQLite migrations strategy.
