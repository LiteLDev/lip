# lip-update(1)

## NAME

lip-update - update installed packages

## SYNOPSIS

```
lip update [<PACKAGES>...] [--accept-rosetta-license] [--no-hooks] [-y | --yes] [-n | --dry-run] [-h | --help]
```

## DESCRIPTION

Each of `<PACKAGES>` is a package argument ([lip(1), "Package arguments"](lip.md#package-arguments)).

With operands, `lip update` makes the request of each package argument again, as [lip-workspace(7), "Operations"](lip-workspace.md#operations) defines updating for its source. Every requested package must already be installed; otherwise the command fails. The requested packages become explicitly installed.

Without operands, `lip update` updates every explicitly installed package as lip-workspace(7), "Operations" defines, except that a package whose source is a local path that no longer exists is kept as it is.

A package is replaced only as lip-workspace(7), "Operations" defines. Dependency packages are updated only as far as [lip-workspace(7), "Valid states"](lip-workspace.md#valid-states) requires. Updating a package installed from a source with a ref, by giving that source without the ref, moves the package back to the version tags.

Except as "Updating a pack" defines, `lip update` keeps the game and the loader ([lip-setup(1), "Terms"](lip-setup.md#terms)) as they are, and installs, uninstalls and replaces no package of them: without operands, it does not request them again; an operand whose source is a remote repository whose location is `github.com/LiteLDev/bds` or `github.com/LiteLDev/LeviLamina`, compared ASCII case-insensitively, fails the command before anything changes, and its message should name `lip setup`. When the requests cannot be satisfied with the game and the loader as they are, the command fails.

### Updating a pack

A requested package is a **pack** when the first candidate of its request is a pack as [lip-install(1), "Setting up"](lip-install.md#setting-up) defines for a package argument. A pack whose first candidate has no dependency on the server source fails the command before anything changes. It **needs a setup** when the workspace has a game and that candidate has a dependency on the server source whose range the version of the game does not satisfy, or whose variant selects a build other than that of the game, or a loader dependency whose range the version of the loader does not satisfy, or a loader dependency while the workspace has no loader.

When one requested pack needs a setup, `lip update` is carried out instead as the setup ([lip-setup(1), "Setting up"](lip-setup.md#setting-up)) that `lip install` carries out for that pack as its pack argument and the other requested packages as its other package arguments (lip-install(1), "Setting up"), except that the requested packages may already be explicitly installed, and are then not kept packages. That setup does not ask whether the user accepts the license ([lip-setup(1), "The license"](lip-setup.md#the-license)): the workspace had the game, whose license the user accepted. When more than one requested pack needs a setup, the command fails before anything changes, and its message should name the packs.

## OPTIONS

- `--accept-rosetta-license`: The user accepts the license of Rosetta 2, so that preparing the system installs Rosetta 2 without asking ([lip-workspace(7), "System dependencies"](lip-workspace.md#system-dependencies)).
- `--no-hooks`: The operation runs no hook command ([lip-workspace(7), "Confirming hook commands"](lip-workspace.md#confirming-hook-commands)).
- `-y`, `--yes`: `lip` does not ask whether to run hook commands that need a confirmation, and runs them ([lip-workspace(7), "Confirming hook commands"](lip-workspace.md#confirming-hook-commands)). It answers no other question.
- `-n`, `--dry-run`: A dry run ([lip(1), "Dry run"](lip.md#dry-run)). The messages name the packages that the operation would install, uninstall or mark explicitly installed, and, for a setup ("Updating a pack"), the left out packages.

## SEE ALSO

[lip(1)](lip.md), [lip-install(1)](lip-install.md), [lip-setup(1)](lip-setup.md), [lip-workspace(7)](lip-workspace.md)
