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

## Forge benchmark (`forge-bench.yml`)

An **experimental, non-gating** workflow that measures the Forge backend
([0xtlt/forge](https://github.com/0xtlt/forge)) against rustc+LLVM. It never
blocks a merge and is not a required check.

- **`forge-cold`** — private store under the runner temp dir, created empty each
  run, nothing restored or saved. Times `forge build --llvm` first on the same
  runner for a like-for-like baseline, then `forge build` and `forge test`.
- **`forge-warm`** — restores `~/.forge/store` and `~/.forge/native-cache` from
  the Actions cache using Forge's documented key scheme (Forge version, rustc,
  OS, arch, `Cargo.lock` prefix). Fresh `CARGO_TARGET_DIR` every run so the
  number measures the store, not Cargo incrementality. Collects to 5 GB and
  saves only on pushes, never from a pull request.

Both jobs run on the GARM pool (`moddeck-x64`) on both forges. Linux only:
Forge's Windows support is experimental and its macOS prebuilt is Apple
Silicon only.

### Things that bite

- **Never name a workflow variable `FORGE_*`** unless Forge defines it. Forge
  reads `FORGE_RUSTC`/`FORGE_CARGO` as executable paths, and puts any unknown
  `FORGE_` variable into its store key (disabling the whole-program cache). The
  version and toolchain pins here are `FORGE_PIN_VERSION` / `FORGE_PIN_RUSTC`
  for exactly this reason. The error a collision produces is
  `FORGE_CARGO / FORGE_RUSTC do not point to a working toolchain`.
- **Pin the rustc** (`FORGE_PIN_RUSTC`). A Forge backend is built for one rustc;
  changing the toolchain misses every stored unit.
- **Do not cache `target/`** for Forge jobs, and never share a `target/` between
  plain Cargo and Forge — their fingerprints invalidate each other.
- The GARM image ships no `rustup`; the workflow installs it when missing.

Local counterpart: `scripts/forge-bench.sh` runs the same cold / warm / LLVM
measurements, pointing `FORGE_STORE` at throwaway or persistent stores so a
developer's own store is untouched.
