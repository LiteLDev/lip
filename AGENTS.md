# AGENTS.md

- `protocol/` is the single source of truth.
- Before each commit, fix everything violating `protocol/`.
- Changing `protocol/` requires explicit user approval.
- `protocol/` describes only externally observable behavior: CLI, API, file formats, filesystem and network interactions, etc.
- The documentation website ([LiteLDev/liteldev.github.io](https://github.com/LiteLDev/liteldev.github.io), `content/lip/`; see `CONTRIBUTING.md`) describes the newest release of lip, not `main`. Do not change it for a change to `protocol/` that no release has yet; once a release has the change, bring the text and images of the website in line with that release.
- Every feature added, removed or changed in any of LiteLDev/lip, LiteLDev/liteldev.github.io, LiteLDev/LeviLauncher and LiteLDev/LeviLauncher-Android must be brought to each of the other three by a pull request, unless the feature cannot apply there.
- Where they conflict, LiteLDev/lip prevails over LiteLDev/liteldev.github.io, which prevails over LiteLDev/LeviLauncher, which prevails over LiteLDev/LeviLauncher-Android.
