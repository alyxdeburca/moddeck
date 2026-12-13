# CI status

> **CI still runs on GitHub.** `build-rust.yml` (fmt, clippy, tests, release +
> capture) and `build-selfcheck-smoke.yml` (Mono SelfCheck suite) execute on the
> GitHub remotes — `alyxdeburca/moddeck` and `alyxdeburca/moddeck-work` — served
> by the on-demand GCP runners (`moddeck-x64`) plus GitHub-hosted
> `ubuntu-24.04`. A Gitea Actions runner is not registered yet, so pushes to
> this repo mirror the canonical history but queue no workflows. When the Gitea
> runner lands, CI moves here and this note goes away.

## Remotes

| Remote | Host | Role |
|---|---|---|
| `origin` | github.com/alyxdeburca/moddeck | Public release surface (PRs, releases, CI) |
| `private` | github.com/alyxdeburca/moddeck-work | Private GitHub workspace (CI runs here too) |
| `gitea` | git.alyx.site/alyx/moddeck-work | Public mirror; canonical home after the Gitea runner lands |

Push finished work to `origin` (and `private` for CI); the `gitea` mirror is
kept in sync with both `main` and the active feature branch.
