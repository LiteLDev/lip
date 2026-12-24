# AGENTS.md

## Conventions

- ALL design, implementation, and verification tasks MUST load and strictly enforce the `protocol-coding` skill against `protocol/` (Inbound interface specs, `protocol/behavior.md`, and `protocol/effects.yaml`); validate `protocol/` before coding, write black-box failing tests from `protocol/` first, and treat any undeclared interface behavior, unwhitelisted effect, or unapproved `protocol/` edit as a hard failure.
- MUST adhere to [Conventional Commits 1.0.0](https://www.conventionalcommits.org/en/v1.0.0/).
- MUST adhere to [Semantic Versioning 2.0.0](https://semver.org/spec/v2.0.0.html).
- MUST adhere to the minimal spec of [Standard Readme](https://raw.githubusercontent.com/RichardLitt/standard-readme/refs/heads/main/spec.md) for `README.md`.

## Boundaries

- SDK parity & neutrality: every SDK capability change MUST land in C#, Go, and Java in the same PR with matching `protocol/sdk/<language>/` declarations and `tests/sdk/conformance/` fixtures; SDKs MUST stay platform-neutral (host-only logic belongs in `cli/` or launchers).
- Secrets & licensing: `CurseForgeApiKey` belongs only to `cli/` release builds (never in the repo or public SDK packages); `protocol/`, `tests/sdk/conformance/`, and `sdk/*` (except `sdk/csharp/tests/`) are `LGPL-3.0-only`, while `cli/` and `sdk/csharp/tests/` are `GPL-3.0-only`.
- Documentation website (`LiteLDev/liteldev.github.io`, `content/lip/`, including `public/install.sh`) tracks the latest release, not `main`.
