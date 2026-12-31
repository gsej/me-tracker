# AGENTS.md

Guidance for working in this repo. Architecture and deployment are documented in
`README.md` — this file focuses on how to build/test/run and the conventions and
gotchas that aren't obvious from the code.

## What this is

A real, working weight-tracking app that is deployed and used by several users —
treat it as production software, not a toy. It's currently being polished because
the owner wants to base a **new** app on the same structure, so clean, reusable
patterns (test scaffolding, clear layering) are valued — but being a template is
a nice-to-have, not the repo's purpose. Don't sacrifice the working app for
template-ness.

## Layout

- `code/dotnet/` — ASP.NET Core Web API (`Api/`) + xUnit tests (`Tests/`), `me-tracker.sln`.
- `code/angular/` — Angular PWA frontend.
- `code/tests/rest/` — `.http` files for hitting the API by hand.
- `code/tests/jest/` — Jest setup (frontend).
- `code/dotnet/Api/Migrations/` — the database schema, as numbered SQL scripts.

## Toolchain (current)

- **.NET 10** (`net10.0`) — both `Api` and `Tests`.
- **Angular 22**, **TypeScript ~5.9**. Uses the `@angular/build` application builder.
- **Node**: Angular 22 requires Node ≥ 22.22.3 (or ≥24.15.0 / ≥26). The frontend image builds with `node:22`.
- **`@angular/build` must track the Angular major** — after `ng update` it can get
  pinned to a newer major than core (e.g. 22 while on 19); fix it to match.

## Common commands

Backend (from `code/dotnet/`):
```bash
dotnet build
dotnet test                     # xUnit
dotnet run --project Api        # local API on http://localhost:5200
```

Frontend (from `code/angular/`):
```bash
npm start                       # ng serve on http://localhost:4200
npm run build                   # output to dist/me-tracker/browser
npx ng test --watch=false --browsers=ChromeHeadless
```

Local dev: the API's `appsettings.json` uses a local SQLite file and an API key
of `apikey` (user `ApiUser`). The Angular app's `apiUrl` and UI git hash are
build-time constants (`ng build --define API_URL=… --define GIT_HASH=…`, see
`src/build-constants.d.ts`). Without them, as in local dev, it uses
`http://localhost:5200` and `local`.
New app versions are announced by an update banner (`AppUpdateService`, via
`SwUpdate`), which also checks for updates when the app returns to the foreground.
The service worker is off in `ng serve`, so the banner never shows in local dev.

## Testing conventions

- **xUnit + AwesomeAssertions** (a FluentAssertions fork — do **not** add
  FluentAssertions) + **NSubstitute** for mocks.
- **Integration tests** use `Tests/Integration/ApiTestFactory.cs` — a
  `WebApplicationFactory<Program>` that runs the API in-process against a
  throwaway temp SQLite file, with test API keys for users `alice`/`bob` (`carol` has none). Reuse
  it for any endpoint/auth/per-user-scoping test. `Program` is a non-static
  class specifically so it can be the factory's entry point.
- **Repository tests** (`Tests/DataAccess/`) run against a temp SQLite file per
  test class.
- Angular: the default CLI scaffold specs were removed. There are currently **no**
  Angular specs, so `ng test` errors with `TS18003` until a real spec is added.
  There's no CI: the frontend is only compiled when the box builds its Docker image.

## Domain / API notes

- **Auth** (`ApiKeyAuthFilter`): an `X-API-Key` header if one is sent (keys come from the
  `ApiKeys` config value), otherwise the session cookie from a Keycloak sign-in
  (`OidcLogin.cs`, `AuthController`). Every request is scoped to the caller's `UserId`.
  Keys are for scripts and local dev; a blank key, in config or in a request, is no key.
  Sign-in is only on when `Oidc:Authority` is set, so not in local dev; the frontend offers it
  only when it shares the API's origin (`AuthService.canSignIn`), and otherwise sends the
  `apikey` from `appsettings.json` (`api.interceptor.ts`).
- **Sign-in routes** are all under `/api/auth/`, because the proxy sends only `/api/*` to the
  API. `ngsw-config.json` must keep `!/api/**` in `navigationUrls`, or the service worker answers
  the login link with the cached app. The callback URLs carry `?ngsw-bypass=1` so it stays out of
  them altogether: on Android it answered Keycloak's POST with a 504. The URLs allowed in
  `hosted-keycloak`'s `realm/main.tf` must match exactly.
- **Users and Keycloak**: `Users.OidcSubject` (migration 0002) is the token's `sub`, set at the
  first sign-in by matching the username (`UserRepository.LinkOidcSubjectAsync`). Backups include
  it; older ones without it keep the current links.
- **Users and admins.** A `Users` row (`UserId`, `HeightInCm`, `IsAdmin`, `WithingsEnabled`)
  is created the first time a user authenticates. `GET /api/me` returns the caller.
  Admins also get `GET /api/users` and `PUT /api/users/{userId}` (height and flags; `AdminFilter`
  answers 403 to anyone else); an admin can't remove their own admin flag. The first
  admin comes from `Admin__InitialUser`, applied at startup only while no user is an
  admin (`InitialAdmin.cs`). Backups include `isAdmin` and `withingsEnabled`; older
  backups without them keep the current flags. `GET /api/backup` and `POST /api/backup/restore`
  are admin-only too. The frontend shows admins a 4th page, `admin` (`components/admin-page/`);
  everyone else gets a read-only 4th page, `me` (`components/me-page/`), showing their own details.
- **"Manages" relationships** (`Manages` table: `ManagerUserId`, `ManagedUserId`) are set by an
  admin on the Users page via `PUT`/`DELETE /api/users/{managerId}/manages/{managedId}`
  (idempotent; managing yourself is a 400). `/api/me` and `/api/users` return each user's
  `manages` and `managedBy`. Backups include them; older backups without `manages` keep the
  current relationships, and a restore drops pairs whose users aren't in the backup.
- **Acting as a managed user.** An `X-Act-As: <userId>` header makes `ApiKeyAuthFilter` set
  `Items["UserId"]` to that user (and `Items["RealUserId"]` to the caller) if the caller
  manages them; otherwise 403. So every endpoint works as the managed user, read and write.
  Only the caller's own relationships count (no chains), and `AdminFilter` refuses all admin
  endpoints while `RealUserId` is set. `/api/me` adds `realUserId` (null unless acting as
  someone) and `canActAs` (the real user's managed users). Frontend: `ActAsService` keeps
  `act_as` in localStorage and reloads on switch; the interceptor sends the header; a people
  icon opposite π (`components/act-as/`) switches; an amber "Viewing as … · Stop" bar shows
  while acting as someone, and a 403 from `/api/me` then switches back.
  Users can't be created from the UI; that needs a Keycloak user or an API key in config.
- **Per-user isolation** is a real invariant — repositories filter by `userId`;
  one user must never read another's data. Keep it covered by tests.
- **Weights are soft-deleted** (a `Deleted` flag); normal reads exclude them, the
  backup endpoint reads everything.
- **A weight entry carries an optional free-text `Comment`** — nullable, capped at
  200 chars (via `[MaxLength]` on the request records; `[ApiController]` turns that
  into an automatic `400`), with empty/whitespace normalised to `NULL` in the
  repository. Set it on create, or edit it later via `PUT /api/weight/{id}`.
- **A weight entry also carries an `Important` flag** (bool, default `false`) that
  marks its comment as important (red on the chart). It's only meaningful with a
  comment: the repository stores `false` whenever there's no comment. Set it on
  create or via `PUT /api/weight/{id}` — a PUT that omits it resets it to `false`.
  It's included in backup/restore; older backups without it restore as `false`.
  `/api/report` gives each day a `comments` list of `{ text, important }`.
- **Body composition readings live on the weight row**: nullable `FatKg` and
  `BoneKg` columns. Weight is on every row, fat on some, bone only occasionally.
  Fat is entered as a % (`BodyFatPercent` on `POST /api/weight`, 1–75) and stored
  as kg of that row's weight. Bone is an occasional reading in kg (`BoneKg` on
  `POST`, 0.5–10), entered via "+ Add bone mass" on the main screen (it can also be
  set by editing a backup and restoring it). `PUT` leaves both untouched. Both are
  in backup/restore; older backups restore them as `NULL`. `/api/report` gives each
  day an `averageFatKg` (moving average over days with fat, carried across gaps,
  `null` before the first reading). Each report day also has `latestBoneKg` (the
  most recent bone reading on or before it; never averaged) and `averageMuscleKg`. Muscle = weight − fat − bone,
  which the Withings figures confirm. It's worked out per day with a fat reading,
  using that day's fat readings' weight and the current bone, then averaged like fat.
- **`GET /api/report/summary`** (shown under the chart) is built from the report by
  `ReportHandler.GetSummary`. It gives the latest day's Weight, BMI, Fat, Muscle and
  Bone with their 1/2/4/12-week changes, plus `*Percent` rows: kg ÷ that day's average
  weight, with changes in percentage points. A change is `null` when there's no value
  that far back. With no weights it returns 204. The same scale fudge as `/api/report` applies.
- **Schema changes are DbUp migrations** — numbered SQL scripts in `Api/Migrations/`
  (`0002_AddSomething.sql`, …), embedded in the assembly and run in filename order on
  startup by `DataAccess.DatabaseMigrator` (also in the integration and repository
  tests). Applied scripts are recorded in the `SchemaVersions` table. **Never edit a
  script once it has been deployed** — add a new one. Startup fails if a script fails,
  so a bad migration fails the deploy's health check. SQLite's `ALTER TABLE` can only
  add, rename and drop columns; changing a column's type or constraints needs a table
  rebuild (create new table, copy rows, drop old, rename). `0001_InitialSchema.sql` is
  the pre-DbUp baseline (`IF NOT EXISTS`, so a no-op on databases created before DbUp;
  it fails on one that lacks the later columns, and says how to fix it).
- **Dates are stored/returned as UTC** regardless of server timezone (there's a
  regression test guarding this) — preserve that when touching the data layer.
- SQLite persistence stores dates as ISO `"O"` and decimals with `InvariantCulture`.

## Temporary: scale-change fudge — remove after 26 Feb 2027

New Withings scales were first used on 27/11/2026 and read lighter than the old ones
(`gsej` ~0.6 kg, `shej` ~0.4 kg). Treating the new scales as accurate,
`ScaleChangeAdjustment` (`Api/Controllers/Report/`) subtracts those offsets from
readings dated before 2026-11-27 UTC — **for `/api/report` only**; stored data, the
records list and backups are untouched. Once 26 Feb 2027 has passed, the old readings
no longer affect the 12-week change, so remove it: delete
`ScaleChangeAdjustment.cs`, its call in `ReportController`, and
`Tests/ScaleChangeAdjustmentTests.cs`, then delete this section.

## Integrations (Withings)

Optional, per-user import of scale readings from the official Withings API. Setup steps
are in `README.md`. Integration code is kept apart from the rest of the app, so it can be
switched off per user and others can be added alongside it:

- Backend: `Api/Integrations/Withings/`, registered by one line in `Program.cs`
  (`AddWithingsIntegration()`). It owns its own `WithingsTokens` table, which isn't in
  backups. A restore leaves it untouched; only restoring into a fresh database means users
  connect again. Tests: `Tests/Integrations/Withings/`.
- Frontend: `src/app/integrations/`. `withings/withings-fetch.component` is the button.
  It hands the entry form an `ExternalReading` (`external-reading.ts`) through
  `WeightInputComponent.applyReading`, which only fills in the inputs; saving is unchanged.
  After a successful fetch it offers "Import older readings" (`withings-import.component`): a
  window listing `readings`, minus today's, whose ticked ones are saved straight away through
  `POST /api/weight` with their original dates. Entries don't record their source, so it can only
  point out days that already have one.
- Every `/api/withings/*` endpoint answers **404** unless the `Withings__*` config is
  complete and the user has `Users.WithingsEnabled` (an admin sets it on the Users page;
  `WithingsAvailabilityFilter` checks it). The frontend hides the button on 404.
- OAuth: `connect` returns the Withings authorise URL with a one-time `state` (held in
  memory for 10 minutes, so an API restart just means starting again). `callback` needs no
  API key or session: `state` identifies the user. It stores the tokens and redirects to the app with
  `?withings=connected|cancelled|failed`. The token exchange sends the client secret.
- `readings` returns every weigh-in from the last 30 days, newest first; its tokens and errors
  work like those of `latest`.
- `latest` returns the newest weigh-in from the last 48 hours (204 if none). The browser
  decides whether it's "today", in local time. Access tokens last about 3 hours. Withings
  issues a **new refresh token on every refresh**, so `latest` saves refreshed tokens
  straight away, and retries once after a refresh if Withings rejects the token. An
  unusable refresh token gives 409 (`reconnect`), and the button goes back to "Connect Withings".
- Readings come from `getmeas` as `value × 10^unit`: types 1 (weight kg), 6 (fat %),
  88 (bone kg).
- The service worker must not handle `/api/*` navigations, or the OAuth callback is
  answered with the cached app shell and never reaches the API. `ngsw-config.json`'s
  `navigationUrls` excludes `/api/**` and `/swagger`; keep that if you edit it.

## Claude Code memories

- Claude Code keeps memories about past work on this repo in
  `~/.claude/projects/-home-gsej-repos/memory/` (`MEMORY.md` is the index; the
  me-tracker ones are `project_me_tracker_*.md` and `feedback_*me_tracker*.md`).
- Any agent may read them for context.
- Only Claude Code may write to them (create, update, rename or delete). Every
  other agent must treat them as read-only.

## Conventions

- The API is polished as a skeleton; the `TODO` file at the repo root tracks
  ongoing work and known issues.
