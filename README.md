# me-tracker

A personal weight tracking app with an Angular frontend and a .NET backend API.

## Architecture

| Component | Technology | Location |
|-----------|-----------|----------|
| Frontend | Angular (PWA) | `code/angular/` |
| Backend API | .NET 10 (ASP.NET Core) | `code/dotnet/Api/` |
| Database | SQLite, schema managed by DbUp migrations | on a persistent mount on the server (`/opt/me-tracker-data`) |

Both run on a Proxmox LXC, each in its own Docker container: the API, and nginx serving the built Angular app. A reverse proxy (the `hosted-caddy` repo) serves them together at `https://me-tracker.gsej.co.uk`, sending `/api/*` to the API and everything else to the frontend.

The API reads and writes a SQLite database file on a persistent host mount (`/opt/me-tracker-data/database`); the matching `.env` with secrets is delivered to the same location by Ansible.

The schema is created and changed by numbered SQL migrations in `code/dotnet/Api/Migrations/`, which the API runs on startup (DbUp).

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

Database migrations run when the API starts, so take a backup before deploying a change that
adds one. If a migration fails, its transaction rolls back and the API doesn't start, so the
deploy's health check fails and the data is left as it was.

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
(`GET /api/backup`) and restore (`POST /api/backup/restore`) are admin-only. The first admin is set by `Admin__InitialUser`, which the deploy writes to the box's
`.env` from `metracker_initial_user` in `ansible/roles/metracker/defaults/main.yml` (`gsej`). At startup, if no user is an admin, the API makes that user
one (creating their user row if needed). Once any admin exists the setting does nothing,
so it only matters for a new database, or one where every admin has been removed (a
restart then restores it). In local development `appsettings.Development.json` makes
`ApiUser` the initial admin.

## Signing in

Users sign in through Keycloak (the `hosted-keycloak` repo, realm `gsej`), shared with
me-logger and me-glipper, so signing in to one app covers them all. The API runs the OpenID
Connect exchange (`Api/OidcLogin.cs`) and gives the browser an HttpOnly session cookie, which
lasts 30 days and is renewed with use. The keys that encrypt it are in `keys/` beside the
database.

At their first sign-in a Keycloak user is linked to the app user with the same name, or a new
user is created. After that the link is by Keycloak's permanent ID, so a rename there is
harmless. Signing out also ends the Keycloak session. Disabling someone in Keycloak doesn't end
a session they already have here.

**API keys** are for scripts (such as the backup scripts) and local development, in the
`X-API-Key` header; the deployed app doesn't use them. A key gives everything its user can do and
doesn't expire. It takes precedence over a session. Users don't need one: a user with no entry in
`me-tracker.apikeys`, or a blank key, can only sign in. Sign-in is off unless `Oidc__Authority` is set, which
`docker-compose.yml` does.

## Secrets

No secrets are stored in this repo or as files on the control machine. The deploy
scripts read them from **KeePassXC** through Secret Service (`secret-tool`), and the SSH
deploy key comes from KeePassXC's SSH agent. KeePassXC must be unlocked to deploy. Setting
KeePassXC up is covered in the `osinstall` repo: `linux/arch/common/keepassxc.md`.

| KeePassXC entry (`homelab` group) | What | Used by |
|---|---|---|
| `me-tracker.apikeys` | API keys as JSON, one object per user, e.g. `[{"UserId":"gsej","Key":"…"}, …]`. Only for users whose scripts need one; a blank key counts as none. Each key must be unique or the API won't start. | `deploy.sh` → `/opt/me-tracker-data/.env` on the box |
| `me-tracker.oidc.client-secret` | This app's client secret in Keycloak. `hosted-keycloak`'s `realm/` sets the same value on the client. | `deploy.sh` → `.env` |
| `me-tracker.withings.client-id` | Withings app client ID (developer.withings.com) | `deploy.sh` → `.env` |
| `me-tracker.withings.client-secret` | Withings app client secret | `deploy.sh` → `.env` |
| `me-tracker.deploy-key` | SSH deploy private key, as an attachment loaded into the agent. The public half is committed as `ansible/secrets/deploy_key.pub`. | Ansible (SSH); Terraform injects the public key |
| `proxmox-m900.root.password` | Proxmox `root@pam` password | `infra/plan-m900.sh`, `infra/apply-m900.sh` |

The non-secret settings in the box's `.env` (initial admin, Withings URLs) are role
defaults in `ansible/roles/metracker/defaults/main.yml`.

To add a Secret Service entry on a new machine (it prompts for the value, input hidden):

```bash
secret-tool store --label=me-tracker.apikeys Title me-tracker.apikeys
secret-tool store --label=me-tracker.oidc.client-secret Title me-tracker.oidc.client-secret
secret-tool store --label=me-tracker.withings.client-id Title me-tracker.withings.client-id
secret-tool store --label=me-tracker.withings.client-secret Title me-tracker.withings.client-secret
secret-tool store --label=proxmox-m900.root.password Title proxmox-m900.root.password
```

Check one is there without printing it:
`secret-tool lookup Title me-tracker.apikeys >/dev/null && echo found`.

The deploy key is added in the KeePassXC UI: attach the private key to the entry, then on
its **SSH Agent** tab select that attachment. Check with `ssh-add -l` (`me-tracker-lxc`).

## Withings integration (optional)

The entry page can fill in weight, body fat and bone mass from a Withings scale
("Fetch from Withings"), and import ones missed in the last 30 days. It uses the official Withings API, with each user connecting
their own Withings account. It is off unless configured.

1. Register a Public API integration app at
   [developer.withings.com](https://developer.withings.com) with the callback URL
   `https://me-tracker.gsej.co.uk/api/withings/callback`. The free plan normally needs a
   Withings+ subscription per user; me-tracker has an exemption from Withings.
2. Add the app's client ID and secret to KeePassXC as `me-tracker.withings.client-id`
   and `me-tracker.withings.client-secret` (see [Secrets](#secrets)). The redirect URL
   and app URL are `metracker_withings_redirect_uri` and `metracker_withings_app_url` in
   `ansible/roles/metracker/defaults/main.yml`. Then deploy.
3. An admin ticks **Withings** for each user who should have it, on the Users page.
4. Each user opens the app and taps "Connect Withings" on the entry page, then allows
   access on the Withings site. They return to the app connected.

To turn it off for someone, untick **Withings** for them on the Users page. Their
Withings connection is kept, so ticking it again later needs no reconnecting.
