# lip-modorder(5)

## NAME

lip-modorder - the load order of the mods of an instance

## SYNOPSIS

`mods/.load_order.json`, in a workspace of the client ([lip-workspace(7), "Workspaces of the client"](lip-workspace.md#workspaces-of-the-client)).

## DESCRIPTION

The **load order file** is the JSON file ([README, "Files"](README.md#files)) `mods/.load_order.json` of an instance of a launcher. It names the mod directories of the instance in the order that the game loads the mods in them: the mods of the packages that a mod depends on before it. `lip` neither writes nor reads it.

The **mod directories** of an instance are the directories directly in `mods` whose names do not start with `.`.

### Members

The top-level object:

| Member | Presence | Value |
|---|---|---|
| `format_version` | required | `1`. |
| `order` | required | An array of strings: the names of the mod directories, in load order, each once. |

### Reading

A program that loads the mods of an instance, such as the loader of LeviLauncher, loads them in the **load order**: first the mod directories that `order` names, in its order, each name compared with the names of the directories ignoring case, each directory at most once; then the others, in ordinal order of their names. An element of `order` that is not a string, or that names no mod directory, is skipped; `format_version` is not read. When the file does not exist, is not a JSON file, or does not hold an object whose `order` is an array, the load order is the ordinal order of the names.

### Writing

A launcher writes the load order file of an instance before it starts the game of the instance, and writes it atomically ([README, "Files"](README.md#files)). When the instance has no directory `mods`, it writes none. It writes it with `format_version` 1 and with the order below, computed from the mod directories and the state file ([state.json(5)]) of the instance as they are then. A failure to write it does not keep the game from starting.

In this section, the **owner** of a mod directory `<d>` is the first package of the state file, in its order, that has in its `files` a path `mods/<g>`, or a path that starts with `mods/<g>/`, `<g>` equal to `<d>` ASCII case-insensitively; a mod directory may have no owner. A package P **depends on** a package Q when a dependency key of the entry of P ([lip-package(7), "Resolution"](lip-package.md#resolution)) names the package id of Q, or names a package that depends on Q, as a package that depends on another through other installed packages does in [lip-workspace(7), "Installing and uninstalling"](lip-workspace.md#installing-and-uninstalling). The entry of P is that of `variants[<variant>]` of its `manifest` whose `side` and `platform` are those that the state file records; a dependency key names the package whose package id is its location ([lip-package(7), "Sources"](lip-package.md#sources)), compared ASCII case-insensitively, with `github.com/LiteLDev/` before a location without `/`, whatever its variant. A package without such an entry, and a state file that does not exist or cannot be read, give no dependencies.

A mod directory X **comes after** a mod directory Y when the owner of X depends on the owner of Y, and they are not the same package. Mod directories that come after each other, directly or through other mod directories, such as those of packages that depend on each other, form one **group**; every other mod directory is a group of its own.

The **preferred order** is the order of the names that the launcher keeps for the instance ("Preferred order"), each mod directory at the place of the first name equal to its name, followed by the other mod directories, ordered by their names with `A`–`Z` replaced by `a`–`z`, then by their names. A launcher that keeps none has the second order alone.

The order is computed so: while a mod directory is left, of the groups none of whose mod directories comes after a mod directory that is left outside the group, the group whose first mod directory in the preferred order comes first is taken, and its mod directories are appended to the order, in the preferred order.

So a mod comes after the mods of the packages that it depends on, and mods that depend on none of each other keep the preferred order. [`conformance/modorder/cases.json`](../conformance/modorder/cases.json) holds mod directories and state files with the order that each must give.

### Preferred order

A launcher may let the user choose the order of the mod directories of an instance: it then keeps that **preferred order** of names, in a way that is not defined here, and the load order is computed from it ("Writing"), so that the mods of a package still come after those of the packages that it depends on.

Earlier versions of LeviLauncher for Android kept such an order in other files of `mods`, which a launcher that reads them reads as the preferred order of the instance, by the first of these that exists:

1. `mods/mods_load_order.json`: a JSON array whose elements that are strings are the names, in their order. When it cannot be read, the preferred order is empty.
2. `mods/mods_config.json.migrated`, then `mods/mods_config.json`, the first of them that gives a name: a JSON array whose elements that are objects with a string `name` and a number `order` give the names: each name with the integer part of the `order` of the last element that gives it, the names ordered by it, those of equal `order` in the order of the first elements that give them.

These files are not load order files. A launcher does not write them; it may delete them once it keeps the preferred order otherwise.

## FILES

- `mods/.load_order.json` in an instance: the load order file.
- `.lip/state.json` in an instance: the state file it is computed from ([state.json(5)]).

## SEE ALSO

[state.json(5)], [lip-package(7)](lip-package.md), [lip-workspace(7)](lip-workspace.md)

[state.json(5)]: state.json.md
