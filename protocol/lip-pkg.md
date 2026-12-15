# lip-pkg(1)

## NAME

lip-pkg - develop packages

## SYNOPSIS

```
lip pkg init [-h | --help]
lip pkg migrate [-h | --help]
lip pkg export [<FILE>] [--id <ID>] [--version <VERSION>] [--name <NAME>] [--no-worlds] [-n | --dry-run] [-h | --help]
```

## DESCRIPTION

The commands of the command group `pkg` create, migrate and export packages ([lip-package(7)]). None of them is a workspace operation. "Importing a modpack" defines how a launcher imports the modpacks that `lip pkg export` writes.

### `lip pkg init`

`lip pkg init` writes `lip.toml` in the current working directory: a package file ([lip.toml(5)]) with exactly the members of `{ "format": 4, "id": "<id>", "version": "0.1.0", "variants": { "": [ { "side": "server", "platform": "win-x64" } ] } }`. `lip` asks the user on the terminal for `<id>` until the answer is a [Go module path]. When standard input or standard error is not a terminal, the command fails instead.

When `lip.toml` exists, the command fails and writes nothing.

### `lip pkg migrate`

`lip pkg migrate` migrates the current working directory as [lip-compatibility(7), "lip pkg migrate"](lip-compatibility.md#lip-pkg-migrate) defines.

### `lip pkg export`

`lip pkg export` writes the **modpack archive** of the workspace, the current working directory ([lip-workspace(7)]): a ZIP archive that is a package whose package file is that of a modpack ([lip-package(7), "Resolution"](lip-package.md#resolution)). `.mcmodpack` is the extension of the name of such an archive ([lip-package(7), "Local paths"](lip-package.md#local-paths)). It holds the content of the workspace that no package of a remote repository installed, and names each package of a remote repository that the workspace needs by its exact version, so that `lip install <FILE>` in another workspace sets it up as a pack ([lip-install(1), "Setting up"](lip-install.md#setting-up)) with the same game, loader and packages, and writes that content. It holds no file of the game.

`<FILE>` is the path of the archive; by default, `<name>-<version>.mcmodpack` in the current working directory, `<name>` being the last segment of the package id and `<version>` the version of the package file. The command creates no file but `<FILE>` (writing it through a temporary file beside it, which it does not leave behind), reads the workspace without taking the workspace lock ([lip-workspace(7), "Workspace lock"](lip-workspace.md#workspace-lock)), and fails, writing nothing, when:

- `<FILE>` exists;
- `.lip/journal` exists;
- the workspace has no state file ([state.json(5)]), its side is not `"server"`, or no installed package is a package of the server source ([lip-package(7), "The server"](lip-package.md#the-server));
- `--id` is not a [Go module path], or `--version` is not a version; or
- two worlds have the same file name, or two mods have the same mod name, compared ASCII case-insensitively ("What is shared"), or a file to be written to the archive has `\` in its path.

#### What is shared

In this section, an installed package is a **remote package** when its source is a remote repository, and a **bundled package** otherwise, its source being a local path or a URL; a package **owns** a file when the state file lists it in its `files`. Paths are relative to the workspace. The content of the workspace, whether a content package ([lip-package(7), "Content packages"](lip-package.md#content-packages)) owns it or no package does, goes into the archive as embedded assets of its type, never as a dependency and never below `files/`.

- The **pinned packages** are the remote packages that are explicitly installed, that are a package of the server source or of the loader source (`github.com/LiteLDev/LeviLamina`), or that satisfy a dependency of a bundled package.
- A **pack directory** is a directory `behavior_packs/<d>/` or `resource_packs/<d>/` that has a file `manifest.json` that is a pack ([lip-workspace(7), "Bedrock content"](lip-workspace.md#bedrock-content)), and below which no remote package owns a file. Of several such directories of one pack id, only the first is taken: those of `behavior_packs` before those of `resource_packs`, each in ordinal order of `<d>`.
- An **addon** is an installed content package of the type `mcaddon`; its **packs** are the pack directories taken below which it owns a file. Its **key** is the last element of its package id.
- A **pack** is a pack directory taken that is not a pack of an addon.
- A **world** is, unless `--no-worlds` is given, a directory `worlds/<d>/` that has a file `level.dat`. Its **file name** is `<d>` with each `*`, `?` and `[` replaced by `_`.
- A **mod directory** is a directory `mods/<m>/`. It is **bundled** when no remote package owns a file below it. A bundled mod directory is a **mod** when it has a mod manifest ([lip-package(7), "Content packages"](lip-package.md#content-packages)); its **mod name** is the `name` of that mod manifest.
- The **configuration files** of a mod directory `mods/<m>/` are those that [lip-tui(1), "Configuration"](lip-tui.md#configuration) names for a mod: the files below `mods/<m>/config/` whose names end with `.json` or `.toml`, and the files `mods/<m>/config.json` and `mods/<m>/config.toml`.
- The **bundled files** are the files below each bundled mod directory that is not a mod, and the files that exist and that a bundled package other than a content package owns; of these, none is a configuration file, below a mod, a pack directory or a world, or below `.lip`.

#### The archive

| Path | Content |
|---|---|
| `lip.toml` | The package file below. |
| `content/mcmod/<mod name>.mcmod` | For each mod: a ZIP archive with every file below it that is not a configuration file, at its path relative to it. |
| `content/mcpack/<pack id>.mcpack` | For each pack: a ZIP archive with every file below it, at its path relative to it. |
| `content/mcaddon/<key>.mcaddon` | For each addon that has packs: a ZIP archive with, for each of its packs, every file below it, at `<pack id>/` followed by its path relative to it. |
| `content/mcworld/<file name>.mcworld` | For each world: a ZIP archive with every file below it, at its path relative to it. |
| `files/<path>` | Each bundled file `<path>`. |
| `config/mcmod/<m>/<path>` | Each configuration file `mods/<m>/<path>`. |

The package file, after its templates are rendered ([lip.toml(5), "Templates"](lip.toml.md#templates)), has exactly these members:

- `format`: `4`.
- `id`: `--id`; by default, `modpack.local/<w>`, `<w>` being the name of the workspace directory in lowercase with each run of characters other than `a`–`z` and `0`–`9` replaced by `-` and without leading and trailing `-`, or `modpack` when that is empty.
- `version`: `--version`; by default, `1.0.0`.
- `info.name`: `--name`; by default, the name of the workspace directory.
- `variants`: `""` with one entry:
  - `side`: `"server"`; `platform`: the platform of the environment ([lip(1), "Environment"](lip.md#environment)).
  - `deps`: `"@modpack" = "*"`, and, for each pinned package, its identity ([lip-package(7), "Resolution"](lip-package.md#resolution)), with its full package id, with its version, without build metadata, as the range.
  - `assets`, when it would not be empty: for each mod, in ordinal order of mod name, `{ type = "mcmod", src = "content/mcmod/<mod name>.mcmod" }`; for each pack, in ordinal order of pack id, `{ type = "mcpack", src = "content/mcpack/<pack id>.mcpack" }`; for each addon that has packs, in ordinal order of key, `{ type = "mcaddon", src = "content/mcaddon/<key>.mcaddon" }`; for each world, in ordinal order of file name, `{ type = "mcworld", src = "content/mcworld/<file name>.mcworld" }`; and, when there are bundled files or configuration files, `{ type = "self", place = [...] }`, whose `place` has `{ src = "files/", dest = "" }` when there are bundled files, and then `{ src = "config/mcmod/", dest = "mods/" }` when there are configuration files. LeviLauncher and LeviLauncher for Android write the same layout. Installing a modpack reads its files by the `place` of its package file only, so a modpack that lip before this version exported, with its configuration files below `config/mods/`, installs as before.
  - `preserve`, when there are configuration files: for each of them, in ordinal order, a glob that matches its path alone.

Installing the modpack writes the configuration files of the mods it depends on over their files, as a package that depends on another overrides its files ([lip-workspace(7), "Installing and uninstalling"](lip-workspace.md#installing-and-uninstalling)), and keeps those that exist where it installs, by `preserve`.

#### Messages

The messages name each pinned package with its version, each pack, each addon, each world and each bundled mod directory, and each other bundled file and each configuration file. With `-n` or `--dry-run`, the command writes these messages and no file.

### Importing a modpack

`lip` installs a modpack archive into a workspace of the server with `lip install <FILE>` ([lip-install(1), "Setting up"](lip-install.md#setting-up)). A launcher **imports** a ZIP archive that is a package, such as a file whose name ends with `.mcmodpack` that the user opens, into its instances ([lip-workspace(7), "Workspaces of the client"](lip-workspace.md#workspaces-of-the-client)) as follows. Its **client entry** is the entry of the variant `""` of its package file whose side is `"client"` and whose platform is that of the instances of the launcher.

1. The launcher reads the package file of the archive. When it cannot, or when the package has no client entry, it imports nothing, and says why.
2. When the name of the file ends with `.mcmodpack`, compared ASCII case-insensitively, and the client entry is not that of a modpack with a game dependency ([lip-package(7), "Resolution"](lip-package.md#resolution)), it imports nothing: such a file names only modpacks ([lip-package(7), "Local paths"](lip-package.md#local-paths)).
3. When the client entry is not that of a modpack, the launcher installs the archive into an instance that the user chooses, as the local path of the file ([lip-package(7), "Local paths"](lip-package.md#local-paths)), by a workspace operation of that instance, and does nothing else.
4. Otherwise it sets up a new instance for the modpack, with the game, and the loader when there is one, that [lip-catalog(7), "Setting up an instance"](lip-catalog.md#setting-up-an-instance) finds for the ranges of the client entry: its loader ranges are those of its dependencies on `github.com/LiteLDev/LeviLamina`, with any variant, and its game ranges those of its dependencies on `github.com/LiteLDev/minecraft`, its game dependency included. When the client entry has neither, or when none is found, it imports nothing, and says why. It tells the user the package id, the version, the name and the description of the package, and the game and the loader that it sets up; the user may cancel, or, where the launcher offers it, install the archive into an instance as in step 3 instead.
5. When the user goes on, the launcher creates the instance and sets up its game, downloading the game when it is not downloaded already; then it installs the loader, when there is one, as a package of `github.com/LiteLDev/LeviLamina` at that version; then it installs the archive, as the local path of the file, by a workspace operation of the new instance. That operation writes the content and the configuration files of the modpack as its package file says ("The archive"), and fails, installing nothing of it, when its game dependency is not satisfied by the game of the instance ([lip-package(7), "The client game"](lip-package.md#the-client-game)).

The name and the directory of the new instance, how the launcher downloads and sets up the game, and what it shows, are not defined here.

## SEE ALSO

[lip(1)](lip.md), [lip-install(1)](lip-install.md), [lip.toml(5)], [state.json(5)], [lip-catalog(7)](lip-catalog.md), [lip-package(7)], [lip-workspace(7)], [lip-compatibility(7)](lip-compatibility.md)

[lip.toml(5)]: lip.toml.md
[state.json(5)]: state.json.md
[lip-package(7)]: lip-package.md
[lip-workspace(7)]: lip-workspace.md
[Go module path]: https://pkg.go.dev/golang.org/x/mod/module#CheckPath
