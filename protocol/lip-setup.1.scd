lip-setup(1)

# NAME

lip-setup - choose the game and the loader of the workspace

# SYNOPSIS

```
lip setup [--game <VERSION>] [--build <BUILD>] [--loader <LOADER> | --no-loader] [--accept-eula] [--accept-rosetta-license] [--no-hooks] [-y | --yes] [-n | --dry-run] [-h | --help]
```

# DESCRIPTION

*lip setup* makes the server of the workspace, its game, the game *<VERSION>*, or the one that "The game version" chooses, of the build *<BUILD>*, with the loader *<LOADER>* or without a loader, and keeps the other packages of the workspace that work with them.

## Terms

- *game sources*: *github.com/LiteLDev/minecraft* and its legacy alias *github.com/LiteLDev/bds*, which name the game of the workspace and no package (*lip-package*(7), "Dependency kinds", "The game").
- *loader source*: *github.com/LiteLDev/LeviLamina*.
- *game*: The game of the workspace (*lip-package*(7), "The game"): the server that *lip*, its game provider, installed (*lip-package*(7), "The server"). A workspace without one *has no game*. The *game version* is the release of its build; a game *is of* the version G when its release or its patch is G (*lip-package*(7), "Game versions").
- *build*: Of the game, its build hint, *windows* or *linux*. Of a setup, the build it is given.
- *loader*: The installed package whose package id is the loader source, explicitly installed or not; a workspace without one *has no loader*.
- *fits*: A package of the loader source fits a game version G when its selected entry (*lip-package*(7), "Resolution") has a game dependency whose range G satisfies.
- *game versions of B*: The game versions of the build hint B of the builds list, from the highest to the lowest (*lip-package*(7), "The server").

## Setting up

A *setup* is a workspace operation (*lip*(1), "Workspace operations") for a game version G, a build B, and a loader, which is either no loader or a version V of the loader source. Its requests are:

- the *game request*: the source *github.com/LiteLDev/minecraft@G* when B is *windows*, and *github.com/LiteLDev/minecraft#linux@G* when B is *linux*, with a range that matches every version (*lip-workspace*(7), "The game");
- the *loader request*, when the setup has a loader: the source *github.com/LiteLDev/LeviLamina@V*, with a range that matches every version;
- the request that made each *kept package*: each explicitly installed package other than the loader, by the source it records;
- the requests of the package arguments of *lip install* (*lip-install*(1)), when it carries out the setup.

A setup may change the game (*lip-workspace*(7), "The game"). When the workspace has a game of G and of the build B, the setup keeps it. Otherwise its new game is the build of G of B (*lip-package*(7), "The server"), which *lip* installs, replacing the game that the workspace has, before the setup changes anything else: *lip*, as the host, agrees to change the game (*lip-workspace*(7), "The game") when the user accepts the license ("The license"): asking that question is its answer to *Confirmer.confirmGame* (*lip-sdk*(3), "Host interfaces").

The setup fails before anything changes when B is *linux* and the setup has a loader, when G is not a game version of B, and when the setup has a loader and the first candidate of Resolve(loader request) does not exist or does not fit G.

The setup installs a set of packages that satisfies *lip-workspace*(7), "Valid states" for its requests, holds no package of the loader source when the setup has no loader, and in which the packages that satisfy the loader request and the requests of the package arguments are explicitly installed:

- An installed package keeps its version when that satisfies these; otherwise it may change version.
- The loader that the workspace had is not explicitly installed any more, unless it satisfies the loader request. Each package that no explicitly installed package needs is uninstalled.
- The package that satisfies the loader request records the source of that request (*state.json*(5)).

A kept package P is *left out* when no set satisfies these for the game request, the loader request and the request of P alone: P is then not requested, and stops being explicitly installed. When a set satisfies the requests without the left out packages, lip names the left out packages, and asks the user on the terminal whether to uninstall them; when the user does not answer yes, the command fails before anything changes. When standard input or standard error is not a terminal, the command fails instead, naming them. When no set satisfies the requests, the command fails.

When the workspace already has the loader of the setup, of the same identity and version, the setup installs and uninstalls no package for it.

## The loader

Without *--loader*, the setup has no loader, whatever the build: a workspace gets the loader only when the user asks for it, or when the pack that *lip install* sets up depends on it (*lip-install*(1), "Setting up"). *--no-loader* says so explicitly.

*<LOADER>* is *levilamina* or *levilamina@<VERSION>*, compared ASCII case-insensitively before the *@*. *levilamina@V* gives the loader version V. *levilamina* gives the version of the loader for G that the file of LeviLamina in the catalogue tells (*lip-catalog*(7), "Compatibility of the server"), read as *lip-catalog*(7), "Files" defines: the newest version of LeviLamina that is not a prerelease and is for G, and otherwise the newest prerelease that is. When there is none, or the file cannot be read, the command fails before anything changes. The package of the loader version is then obtained from the loader source, as for *levilamina@V*.

## The game version

With *--game*, the game version G is its value. Without it:

- without a loader, G is the first of the game versions of B that is not a prerelease: the newest version of the game that has a build for B;
- with the loader *levilamina@V*, G is the first of the game versions of B that satisfies R, R the range of the game dependency of the first candidate of Resolve(*github.com/LiteLDev/LeviLamina@V*, any version, environment);
- with the loader *levilamina*, G and the loader version V are those of the first pair (V, G) found by searching the versions V of LeviLamina of its file in the catalogue (*lip-catalog*(7), "Files") that are versions of the package, its version tags (*lip-package*(7), "Remote repositories"), those that are not prereleases first, each in the order of the file, and, for each V, the game versions G of B, in their order, that V is for (*lip-catalog*(7), "Compatibility of the server"); so the setup is the newest game that the newest loader is for.

When that candidate of the loader source does not exist or has no game dependency, when no game version of B is found, or, with the loader *levilamina*, when no pair is found or the file of LeviLamina or its version tags cannot be read, the command fails before anything changes. When B is *linux* and the setup has a loader, the command fails before anything changes, before G is chosen.

## The license

The *license* of the game is the Minecraft End User License Agreement, *https://www.minecraft.net/eula*, and the Microsoft Privacy Policy, *https://go.microsoft.com/fwlink/?LinkId=521839*.

When the setup installs a game, *lip* writes these two URLs in a message, and asks the user on the terminal whether they accept the license; when the user does not answer yes, the command fails before anything changes. With *--accept-eula*, *lip* does not ask. Without it, when standard input or standard error is not a terminal, the command fails before anything changes. The answer is not recorded; every setup that installs a game asks again, except a setup that *lip update* carries out (*lip-update*(1), "Updating a pack").

## Order

*lip* asks the questions of "Setting up" and "The license", in this order, in step 3 of *lip-workspace*(7), "Carrying out an operation", once it knows what the setup does: the question of the license is where the host agrees to change the game. It installs the game at step 5, and obtains its archive only then.

When the build is *windows*, the setup prepares the system (*lip-workspace*(7), "System dependencies") at step 4 of lip-workspace(7), "Carrying out an operation", even when it runs no hook command.

# OPTIONS

- *--game <VERSION>*: The game version G, a version (*lip-package*(7), "Terms"). Any other value is a usage error. Without it, G is chosen as "The game version" defines.
- *--build <BUILD>*: The build B, *windows* or *linux*; without it, *windows*. Any other value is a usage error.
- *--loader <LOADER>*: The loader, as "The loader" defines; without it, the setup has no loader. A value that is not *levilamina*, or *levilamina@* followed by a version, is a usage error.
- *--no-loader*: The setup has no loader, as it has without *--loader*. Giving both *--loader* and *--no-loader* is a usage error.
- *--accept-eula*: The user accepts the license ("The license").
- *--accept-rosetta-license*: The user accepts the license of Rosetta 2, so that preparing the system installs Rosetta 2 without asking (*lip-workspace*(7), "System dependencies").
- *--no-hooks*: The operation runs no hook command (*lip-workspace*(7), "Confirming hook commands").
- *-y*, *--yes*: *lip* does not ask whether to run hook commands that need a confirmation, and runs them (*lip-workspace*(7), "Confirming hook commands"). It answers no other question.
- *-n*, *--dry-run*: A dry run (*lip*(1), "Dry run"). It asks no question. The messages name the packages that the operation would install, uninstall or mark explicitly installed, the left out packages, and whether *lip* would ask the user to accept the license.

# EXIT STATUS

See *lip*(1), EXIT STATUS.

# ENVIRONMENT

See *lip*(1), ENVIRONMENT.

# FILES

- *.lip/state.json*, *.lip/journal*, *.lip/lock* and the server and loader files in the workspace: *lip-workspace*(7).

# EXAMPLES

```
lip setup --accept-eula
lip setup --game 1.21.90 --loader latest --accept-eula
lip setup --no-loader --dry-run
```

# SEE ALSO

*lip*(1), *lip-install*(1), *lip-run*(1), *lip-uninstall*(1), *lip-sdk*(3), *lip-catalog*(7), *lip-package*(7), *lip-workspace*(7)
