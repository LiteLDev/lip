# AGENTS.md

- `prot/` is the single source of truth.
- Before each commit, fix everything violating `prot/`.
- Changing `prot/` requires explicit user approval.
- `prot/` describes only externally observable behavior: CLI, API, file formats, filesystem and network interactions, etc.
- The documentation website ([LiteLDev/liteldev.github.io](https://github.com/LiteLDev/liteldev.github.io), `content/lip/`; see `CONTRIBUTING.md`) describes the newest release of lip, not `main`. Do not change it for a change to `prot/` that no release has yet; once a release has the change, bring the text and images of the website in line with that release.
- ALL design, implementation, and verification tasks MUST load and strictly enforce the `prot-coding` skill against `prot/`; any undeclared interface behavior or unwhitelisted effect is a hard failure.
