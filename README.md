# me-tracker

A personal weight tracking app with an Angular frontend and a .NET backend API.

## Architecture

| Component | Technology | Location |
|-----------|-----------|----------|
| Frontend | Angular (PWA) | `code/angular/` |
| Backend API | .NET 10 (ASP.NET Core) | `code/dotnet/Api/` |
| Database | SQLite | on a persistent mount on the server (`/opt/me-tracker-data`) |

Both run on a Proxmox LXC, each in its own Docker container: the API, and nginx serving the built Angular app. A reverse proxy (the `hosted-caddy` repo) serves them together at `https://me-tracker.gsej.co.uk`, sending `/api/*` to the API and everything else to the frontend.

The API reads and writes a SQLite database file on a persistent host mount (`/opt/me-tracker-data/database`); the matching `.env` with secrets is delivered to the same location by Ansible.

## Deployment

Both parts are deployed to a Proxmox LXC via infrastructure-as-code:

- **Terraform** (`infra/`) builds the LXC.
- **Ansible** (`ansible/`) configures it — installs Docker, clones the repo, delivers
  the `.env`, and builds/starts the API and the frontend from `docker-compose.yml`.
  See `ansible/README.md` for the full run steps.

To deploy, push to `master` (the box builds from its own clone), then run:

```bash
./deploy.sh
```

`docker-compose.yml` has two services:

- **`api`** builds from `code/dotnet/Api/Dockerfile` and runs on port 5200, with
  the database volume and secrets at `/opt/me-tracker-data` (provisioned by
  Terraform, populated by Ansible).
- **`web`** builds the Angular app with `code/angular/Dockerfile` and serves it
  with nginx on port 5201. The build bakes in the commit hash and an empty API
  URL (`ng build --define API_URL=''`), so the app calls `/api/...` on whichever
  site served it. Without these defines, as in local development, the app uses
  `http://localhost:5200` and shows `ui: local`.

The proxy in `hosted-caddy` is what makes them public; nothing on this box is
exposed to the internet directly.

### Verifying the running build

The health endpoint returns the git hash the image was built from:

```bash
curl https://me-tracker.gsej.co.uk/api/healthz
# {"status":"Healthy","gitHash":"abc1234"}
```

Compare against `git rev-parse --short HEAD` to confirm the new image is serving.

## Admin users

Admins see a 4th page, **Users**, where they can change any user's height and admin
flag, and set which users each user manages; other users see a read-only **Me** page with
their own details (including who they manage and who manages them) instead.

A user who manages others gets a people icon at the left of the footer, opposite π. It
switches the app to a managed user: you see and change their data as they would, under an
amber "Viewing as …" bar with a Stop button. Admin pages and backup are unavailable while
viewing as someone else. Backup
(`GET /api/backup`) and restore (`POST /api/backup/restore`) are admin-only. The first admin is set by `Admin__InitialUser` in `ansible/secrets/.env`, e.g.
`Admin__InitialUser=gsej`. At startup, if no user is an admin, the API makes that user
one (creating their user row if needed). Once any admin exists the setting does nothing,
so it only matters for a new database, or one where every admin has been removed (a
restart then restores it). In local development `appsettings.Development.json` makes
`ApiUser` the initial admin.

## Withings integration (optional)

The entry page can fill in weight, body fat and bone mass from a Withings scale
("Fetch from Withings"). It uses the official Withings API, with each user connecting
their own Withings account. It is off unless configured.

1. Register a Public API integration app at
   [developer.withings.com](https://developer.withings.com) with the callback URL
   `https://me-tracker.gsej.co.uk/api/withings/callback`. The free plan normally needs a
   Withings+ subscription per user; me-tracker has an exemption from Withings.
2. Add the app's details to `ansible/secrets/.env` (see `ansible/secrets/env.sample`):
   `Withings__ClientId`, `Withings__ClientSecret`, `Withings__RedirectUri` and
   `Withings__AppUrl`. Then deploy.
3. An admin ticks **Withings** for each user who should have it, on the Users page.
4. Each user opens the app and taps "Connect Withings" on the entry page, then allows
   access on the Withings site. They return to the app connected.

To turn it off for someone, untick **Withings** for them on the Users page. Their
Withings connection is kept, so ticking it again later needs no reconnecting.
