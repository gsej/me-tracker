# me-tracker on Proxmox (Terraform)

Builds an Ubuntu 24.04 LXC on Proxmox for the me-tracker API. Terraform only
**creates the container**; installing Docker and deploying the API is done by
Ansible in `../ansible`. State is local, kept separate per environment via
Terraform workspaces (see below).

## Design

- **Unprivileged LXC** — the API is internet-facing (through hosted-caddy) and
  needs no device passthrough, so unprivileged gives stronger isolation.
  `nesting`+`keyctl` are still needed for Docker-in-LXC.
- **root@pam auth** — the provider authenticates with username/password, not an
  API token: tokens can't set feature flags like `keyctl`.
- **Self-contained template** — downloads its own Ubuntu template
  (`overwrite_unmanaged` adopts a copy another repo already fetched), so this
  repo doesn't depend on another one having run first.
- **Dedicated data mount** — the SQLite DB lives on its own volume at
  `/opt/me-tracker-data/database`, separate from the root filesystem. Terraform owns this volume, so
  destroying or replacing the LXC **destroys the database**: back it up first.

## Prerequisites

1. A Proxmox node reachable over HTTPS. The Ubuntu template is downloaded by
   Terraform (adjust `template_url` if the pinned version 404s).
2. KeePassXC unlocked, with the entries listed under [Secrets](../README.md#secrets)
   in the top-level README. The wrappers read the Proxmox `root@pam` password from
   `proxmox-m900.root.password`.
3. The deploy key: the public half is committed as `../ansible/secrets/deploy_key.pub`
   and injected into the container; the private half is the KeePassXC entry
   `me-tracker.deploy-key`. To replace the pair, generate a fresh one, attach the
   private key to that entry, commit the new `deploy_key.pub`, and delete the
   private key file:

   ```sh
   ssh-keygen -t ed25519 -f /tmp/deploy_key -C "me-tracker-lxc" -N ""
   ```

## Root access

Containers have no usable root password. Use the deploy key over SSH, or run
`pct enter <vmid>` from the Proxmox host's shell. The Console tab in the Proxmox
web UI will show a login prompt that can't be used.

## Environments, variables & state

The deployment target is the **M900** Proxmox host. Config is split so secrets
never get committed:

- `m900-terraform.tfvars` — **committed**, non-secret config (endpoint, node,
  networking, hostname, …).
- State is kept in the `m900` **Terraform workspace**, under
  `terraform.tfstate.d/m900/`.

The var file isn't auto-loaded (it isn't named `terraform.tfvars`), so it's passed
explicitly. The wrapper scripts do that *and* select the workspace:

```sh
cd infra
terraform init
./plan-m900.sh
./apply-m900.sh
terraform output                                # note the container IP
# tear down:  ./apply-m900.sh -destroy
```

Then deploy the API: see `../ansible/README.md`.
