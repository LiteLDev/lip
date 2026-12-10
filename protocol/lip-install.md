# lip-install(1)

## NAME

lip-install - install packages into the workspace

## SYNOPSIS

```
lip install <PACKAGES>... [--accept-eula] [--accept-rosetta-license] [--no-hooks] [-y | --yes] [-n | --dry-run] [-h | --help]
```

## DESCRIPTION

Each of `<PACKAGES>` is a package argument ([lip(1), "Package arguments"](lip.md#package-arguments)).

`lip install` installs a set of packages that satisfies [lip-workspace(7), "Valid states"](lip-workspace.md#valid-states) for the requests of the package arguments and the requests that made the installed explicitly installed packages:

- The requested packages, including those already installed as dependency packages, become explicitly installed.
- An installed package keeps its version when that satisfies lip-workspace(7), "Valid states"; otherwise a dependency package may change version. Each dependency package that no explicitly installed package needs is uninstalled.
- When a requested package is already explicitly installed, or two package arguments request the same identity, the command fails; except that a requested content package that is already explicitly installed is replaced by the one requested when that differs in version ([lip-workspace(7), "Content packages"](lip-workspace.md#content-packages)).

### The game and the loader

The game and the loader are those of [lip-setup(1), "Terms"](lip-setup.md#terms).

`lip install` installs, uninstalls and replaces no package of the game or the loader, other than as "Setting up" below defines: when the requests cannot be satisfied with them as they are, the command fails, and its message should name the game version and the version of the loader, and `lip setup`.

When the workspace has no game, and `lip install` is not carried out as a setup, and the package that a package argument names first (the first candidate of its request), or a package that the operation would install, is a mod ([lip-workspace(7), "Terms"](lip-workspace.md#terms)), a package of the server source, or a package of the loader source, the command fails before anything changes, and its message should name `lip setup`, and should not offer the loader as a way to set up the game, since no package argument declares the game ("Setting up").

### Setting up

A package argument **names the server** when its source is a remote repository whose location is `github.com/LiteLDev/bds`, and **names the loader** when its source is a remote repository whose location is `github.com/LiteLDev/LeviLamina`, without a variant, and without a ref or with the ref `<version>`; locations are compared ASCII case-insensitively.

Of the first candidate of the request of a package argument, the **server dependency** is the dependency in the `deps` of its selected entry whose key has the location `github.com/LiteLDev/bds`, and the **loader dependency** is the one whose key has the location `github.com/LiteLDev/LeviLamina` without a variant, if any; locations are compared ASCII case-insensitively.

A package argument **is a pack** when it neither names the server nor names the loader, and the first candidate of its request is a modpack ([lip-package(7), "Resolution"](lip-package.md#resolution)). That candidate must have a server dependency; when it has none, the command fails before anything changes. The pack has a loader dependency when that candidate has one.

When the first candidate C of the request of a package argument has neither a server dependency nor a loader dependency, its **inherited declarations** are found along its dependencies, breadth first: for each dependency in the `deps` of the selected entry of C whose source is a remote repository whose location is neither `github.com/LiteLDev/bds` nor `github.com/LiteLDev/LeviLamina`, the first candidate D of Resolve(its source, its range, environment) is an inherited declaration when it has a server dependency or a loader dependency; otherwise its own dependencies are searched the same way. A package, by its identity, is searched at most once; the search stops 8 dependencies deep from C; a dependency that cannot be resolved is not searched. So a mod that reaches the game through a script engine that depends on the loader declares the game as the script engine does.

A package argument **declares the game** when it is a pack; and, when the workspace has no game, when it neither names the server nor names the loader, and the first candidate of its request has a server dependency, a loader dependency, or both, or has inherited declarations. Each inherited declaration then counts, for what follows, as a package argument that declares the game without being a pack, whose first candidate is D. So for a package that the workspace has no game for, declaring one of the server and the loader is enough: the other is derived from it, and the loader is set up only when a package argument names it or has a loader dependency. When the variant of a server dependency is `"linux"`, it selects the build `linux`; when it is `""` or `"windows"`, the build `windows`; any other variant fails the command.

When two package arguments name the server or are packs, or when two package arguments name the loader or are packs with a loader dependency, the command fails. Package arguments that declare the game without being packs may be any number: the setup satisfies them all, or the command fails.

When a package argument names the server, names the loader, or declares the game, `lip install` is carried out as a setup ([lip-setup(1), "Setting up"](lip-setup.md#setting-up)) whose requests include those of the other package arguments (including the arguments that declare the game), and which is otherwise that of `lip setup` with:

- the build `linux` when the argument that names the server has the variant `linux`, or when a server dependency of an argument that declares the game selects the build `linux`; and `windows` otherwise. When the argument that names the server and these server dependencies do not all select the same build, the command fails;
- when no package argument declares the game:
  - the loader `levilamina@<V>` when an argument names the loader with the ref `<V>`, `levilamina` when one names it without a ref and an argument names the server with a ref, the version of the first candidate of the request of the argument that names the loader when only that argument gives a version, and no loader when no argument names the loader;
  - the game version of the ref of the argument that names the server; without such a ref, when an argument names the loader, the version of the first candidate of Resolve(game request without its ref, R, environment), R the range of the dependency on the server source of the loader that the item above gives (a loader that has none fails the command); otherwise the version of the first candidate of Resolve(game request without its ref, any version, environment).
- when a package argument declares the game, with R_game the versions that satisfy the range of every server dependency of an argument that declares the game, and equal the version of the ref of the argument that names the server when it has one (every version when there is none of these), and R_loader the versions that satisfy the range of every loader dependency of an argument that declares the game (every version when there is none):
  - when no argument that declares the game has a loader dependency and no argument names the loader: no loader, and the game version of the first candidate of Resolve(game request without its ref, R_game, environment); when there is none, the command fails;
  - otherwise: the loader version and the game version of the first pair (L, G) — searching the candidates L of Resolve(S, R_loader, environment) in order, S the source of the argument that names the loader or, without one, `github.com/LiteLDev/LeviLamina`, and for each L taking the first candidate G of Resolve(game request without its ref, R_game, environment) that L fits — that exists; when none exists, the command fails. So a package argument with a loader dependency and no server dependency gets a game that the loader it gets fits.

`--accept-eula` is that of `lip setup`.

## OPTIONS

- `--accept-eula`: The user accepts the license of the game ([lip-setup(1), "The license"](lip-setup.md#the-license)), for a `lip install` carried out as a setup; otherwise it has no effect.
- `--accept-rosetta-license`: The user accepts the license of Rosetta 2, so that preparing the system installs Rosetta 2 without asking ([lip-workspace(7), "System dependencies"](lip-workspace.md#system-dependencies)).
- `--no-hooks`: The operation runs no hook command ([lip-workspace(7), "Confirming hook commands"](lip-workspace.md#confirming-hook-commands)).
- `-y`, `--yes`: `lip` does not ask whether to run hook commands that need a confirmation, and runs them ([lip-workspace(7), "Confirming hook commands"](lip-workspace.md#confirming-hook-commands)). It answers no other question.
- `-n`, `--dry-run`: A dry run ([lip(1), "Dry run"](lip.md#dry-run)). The messages name the packages that the operation would install, uninstall or mark explicitly installed.

## SEE ALSO

[lip(1)](lip.md), [lip-setup(1)](lip-setup.md), [lip-uninstall(1)](lip-uninstall.md), [lip-update(1)](lip-update.md), [lip-workspace(7)](lip-workspace.md)
