lip-install(1)

# NAME

lip-install - install packages into the workspace

# SYNOPSIS

```
lip install <PACKAGES>... [--accept-eula] [--accept-rosetta-license] [--no-hooks] [-y | --yes] [-n | --dry-run] [-h | --help]
```

# DESCRIPTION

Each of *<PACKAGES>* is a package argument (*lip*(1), "Package arguments").

*lip install* installs a set of packages that satisfies *lip-workspace*(7), "Valid states" for the requests of the package arguments and the requests that made the installed explicitly installed packages:

- The requested packages, including those already installed as dependency packages, become explicitly installed.
- An installed package keeps its version when that satisfies lip-workspace(7), "Valid states"; otherwise a dependency package may change version. Each dependency package that no explicitly installed package needs is uninstalled.
- When a requested package is already explicitly installed, or two package arguments request the same identity, the command fails; except that a requested content package that is already explicitly installed is replaced by the one requested when that differs in version (*lip-workspace*(7), "Content packages").

## The game and the loader

The game and the loader are those of *lip-setup*(1), "Terms".

*lip install* neither changes the game nor installs, uninstalls or replaces a package of the loader, other than as "Setting up" below defines: when the requests cannot be satisfied with them as they are, the command fails, and its message should name the game version and the version of the loader, and *lip setup*.

A package argument whose source is a remote repository whose location is one of the game sources, *github.com/LiteLDev/minecraft* or *github.com/LiteLDev/bds* (*lip-setup*(1), "Terms"), compared ASCII case-insensitively, names the game, which is not a package (*lip-package*(7), "The game"): the command fails before anything changes, and its message should name *lip setup*.

When the workspace has no game, *lip install* installs only a modpack: when no package argument is a pack ("Setting up"), the command fails before anything changes, whatever the package arguments name (a mod, a package of the loader source, or any other package), and its message should name *lip setup*, and installing a modpack.

## Setting up

Of the first candidate of the request of a package argument, the *server dependency* is the game dependency in the *deps* of its selected entry (*lip-package*(7), "Dependency kinds"), and the *loader dependency* is the one whose key has the location *github.com/LiteLDev/LeviLamina* without a variant, if any; locations are compared ASCII case-insensitively.

A package argument *is a pack* when the first candidate of its request is a modpack (*lip-package*(7), "Resolution"). That candidate must have a server dependency; when it has none, the command fails before anything changes. The pack has a loader dependency when that candidate has one. When two package arguments are packs, the command fails before anything changes.

When a package argument is a pack, *lip install* is carried out as a setup (*lip-setup*(1), "Setting up") whose requests include those of the other package arguments, and which is otherwise that of *lip setup* with:

- the build *linux* when the server dependency of the pack has the build hint *"linux"*, and *windows* when it has *""* or *"windows"* (*lip-package*(7), "The game");
- with R\_game the versions that satisfy the range of the server dependency of the pack, and R\_loader those that satisfy the range of its loader dependency:
	- when the pack has no loader dependency: no loader, and the first of the game versions of the build (*lip-setup*(1), "Terms") that is in R\_game; when there is none, the command fails;
	- otherwise: the loader version and the game version of the first pair (L, G) — searching the candidates L of Resolve(*github.com/LiteLDev/LeviLamina*, R\_loader, environment) in order, and for each L taking the first of the game versions G of the build that is in R\_game and that L fits — that exists; when none exists, the command fails.

So *lip install* changes the game only in the setup of a pack, as *lip-setup*(1) defines it; in a workspace that has a game, that setup keeps it when it satisfies the pack.

*--accept-eula* is that of *lip setup*.

# OPTIONS

- *--accept-eula*: The user accepts the license of the game (*lip-setup*(1), "The license"), for a *lip install* carried out as a setup; otherwise it has no effect.
- *--accept-rosetta-license*: The user accepts the license of Rosetta 2, so that preparing the system installs Rosetta 2 without asking (*lip-workspace*(7), "System dependencies").
- *--no-hooks*: The operation runs no hook command (*lip-workspace*(7), "Confirming hook commands").
- *-y*, *--yes*: *lip* does not ask whether to run hook commands that need a confirmation, and runs them (*lip-workspace*(7), "Confirming hook commands"). It answers no other question.
- *-n*, *--dry-run*: A dry run (*lip*(1), "Dry run"). The messages name the packages that the operation would install, uninstall or mark explicitly installed.

# EXIT STATUS

See *lip*(1), EXIT STATUS.

# ENVIRONMENT

See *lip*(1), ENVIRONMENT.

# FILES

- *.lip/state.json*, *.lip/journal*, *.lip/lock* and the installed files in the workspace: *lip-workspace*(7).

# EXAMPLES

```
lip install LeviLamina
lip install LeviOptimize@1.2.3
lip install --dry-run ./my-mod
```

# SEE ALSO

*lip*(1), *lip-setup*(1), *lip-uninstall*(1), *lip-update*(1), *lip-workspace*(7)
