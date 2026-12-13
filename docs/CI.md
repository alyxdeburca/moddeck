# CI status

> **CI runs on GARM-provisioned GCP runners (`moddeck-x64`) for both forges.**
> `build-rust.yml` (fmt, clippy, tests, release + capture) runs on:
>
> - **GitHub** — `alyxdeburca/moddeck` (public release surface; PRs and releases),
>   served by the on-demand `moddeck-x64` GCP pool plus GitHub-hosted `ubuntu-24.04`.
> - **Gitea** — this repo, served by the same GARM pipeline through GARM's Gitea
>   forge (on-demand GCP VMs running `act_runner`).
>
> `build-selfcheck-smoke.yml` (Mono SelfCheck suite) runs on the GitHub side.
> Historically CI ran on the (now deleted) private GitHub repo
> `alyxdeburca/moddeck-work`; that mirror was retired when this public Gitea
> repo became the canonical workspace home.

## Remotes

| Remote | Host | Role |
|---|---|---|
| `origin` | github.com/alyxdeburca/moddeck | Public release surface (PRs, releases, CI) |
| `gitea` | git.alyx.site/alyx/moddeck-next | Public mirror and canonical workspace home (CI via GARM) |

Push finished work to `origin` and `gitea`; CI validates on both forges.
