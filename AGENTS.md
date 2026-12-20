# AGENTS.md

- `protocol/` is the single source of truth.
- Before each commit, fix everything violating `protocol/`.
- Changing `protocol/` requires explicit user approval.
- `protocol/` describes only externally observable behavior: CLI, API, file formats, filesystem and network interactions, etc.
- The documentation website ([LiteLDev/liteldev.github.io](https://github.com/LiteLDev/liteldev.github.io), `content/lip/`; see `CONTRIBUTING.md`) describes the newest release of lip, not `main`. Do not change it for a change to `protocol/` that no release has yet; once a release has the change, bring the text and images of the website in line with that release.
- ALL design, implementation, and verification tasks MUST load and strictly enforce the `protocol-coding` skill against `protocol/` (Inbound interface specs, `protocol/behavior.md`, and `protocol/effects.yaml`); validate `protocol/` before coding, write black-box failing tests from `protocol/` first, and treat any undeclared interface behavior, unwhitelisted effect, or unapproved `protocol/` edit as a hard failure.
