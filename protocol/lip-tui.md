# lip-tui(1)

## NAME

lip-tui - the interactive interface of lip

## SYNOPSIS

```
lip
```

## DESCRIPTION

The **interface** is what `lip` runs when it is started without an argument and its standard input and its standard output are both terminals ([lip(1), OPTIONS](lip.md#options)). The daemon carries it out ([lip-daemon(1)]). It runs until the user quits it. What it shows, how the user controls it, and what `lip` writes to the terminal meanwhile, are not defined here.

Wherever the interface shows a package id or an identity, it leaves out a leading `levimc.internal/` ([lip(1), "Output"](lip.md#output)).

### Language

The **interface language** is the language of the text of the interface itself: English, Simplified Chinese or Traditional Chinese. It is the value of `language` ([config.toml(5), "User configuration"](config.toml.md#user-configuration)) when `language` has a value, read as "GitHub reachability" reads the configuration; otherwise the client language; and English when there is no client language.

The **client language** is that of the first **locale** of the client ([lip-daemon(1)]) that names one:

- on Windows, the name of the display language of the user, such as `zh-CN`;
- elsewhere, the values of the environment variables `LC_ALL`, `LC_MESSAGES` and `LANG` that are not empty, in this order, each without what follows its first `.` or `@`, such as `zh_CN` for `zh_CN.UTF-8`.

The subtags of a locale are its parts between `-` and `_`, compared ignoring case. A locale whose first subtag is `zh` names Traditional Chinese when none of its other subtags is `Hans` and one of them is `Hant`, `TW`, `HK` or `MO`, and Simplified Chinese otherwise. A locale whose first subtag is `en` names English. Any other locale names no language.

When the user changes `language` in the interface, the interface language follows at once. What a command says, such as its messages and its results, is not in the interface language.

### Workspaces

The **workspace list** is the JSON file ([README, "Files"](README.md#files)) `workspaces.json` in the state directory ([lip-userspace(7)]): an array of the absolute paths of directories, as strings, in the order they were added. A list that does not exist, or that is not a JSON array, is read as empty; an element that is not a string holding an absolute path, or that names the same directory as an element before it, is left out. The **canonical form** of an absolute path is the path with its `.` and `..` components resolved, on Windows with `/` written as `\`, and without a separator at its end unless it is a root. Two paths name the same directory when their canonical forms are equal, ignoring case on Windows. `lip` writes the canonical forms of the paths, and writes the list atomically ([README, "Files"](README.md#files)).

The interface has one **selected workspace** at a time. When it starts, `lip` adds its working directory to the end of the workspace list unless the list names it, and selects it; when it opens a link or a file, it does as [lip-uri(7), "Opening a link"](lip-uri.md#opening-a-link) and [lip-uri(7), "Opening a file"](lip-uri.md#opening-a-file) define instead. The user may then:

- select a workspace of the list;
- add a directory to the end of the list, unless the list names it, and select it: a directory that exists, or one that `lip` first creates, with its missing parents, when the user asks for a new one;
- add a workspace from a modpack: the user chooses a file whose name ends with `.mcmodpack` or `.zip`, compared ASCII case-insensitively, then a directory that exists and is empty, or one that `lip` first creates, with its missing parents; `lip` adds and selects that directory as above, then carries out `lip install <FILE>` in it as "Commands" defines, `<FILE>` the absolute path of the file. A directory that is not empty is refused, and nothing is added. The directory stays in the list whether or not that command is carried out and succeeds; and
- remove a workspace other than the selected one from the list, which changes no file in it.

Other than a workspace added from a modpack, selecting, adding and removing a workspace install nothing in it: a game is set up as "Server setup" defines.

Adding and removing read the workspace list again before they write it. The interfaces that one process runs at the same time make their changes one at a time, and all of them are kept.

### Server setup

The user may ask the interface to **set up** the server of the selected workspace, whether or not it has a game. The user then chooses, in this order:

1. a game version G: a version that the builds list ([lip-package(7), "The server"](lip-package.md#the-server)) names and that step 2 offers a build for, offered with the versions that are not prereleases first, then the others, each from highest to lowest;
2. a build B ([lip-setup(1), "Terms"](lip-setup.md#terms)): `windows` is offered when the builds list has a build of G for `win-x64`, and `linux` when it has one for `linux-x64` and `lip` runs on Linux on x64. When one build only is offered, it is B, and the user is not asked; and
3. when B is `windows`, the loader: a version V of the loader source ([lip-setup(1), "Terms"](lip-setup.md#terms)) among the versions that fit G, or no loader. The choice selected at first is the version of the loader that the workspace has, when it is among them, and otherwise no loader. When B is `linux`, the setup has no loader, and the user is not asked.

The **versions that fit** G are those of the candidates of Resolve(`github.com/LiteLDev/LeviLamina`, any version, environment) ([lip-package(7), "Resolution"](lip-package.md#resolution)) that fit G, from the first; the search may stop as [lip-setup(1), "The loader"](lip-setup.md#the-loader) defines, and at a candidate that does not fit G after one that does. `lip` reads the builds list and resolves these candidates as a setup does.

When the user has made these choices, `lip` carries out `lip setup --game G --build B` with `--loader levilamina@V` or `--no-loader` in the selected workspace, as "Commands" defines: it asks the user in the interface whether they accept the license ([lip-setup(1), "The license"](lip-setup.md#the-license)). When the user cancels before the last choice, nothing is carried out.

### GitHub reachability

When the interface starts, `github_proxy` is not configured ([config.toml(5), "User configuration"](config.toml.md#user-configuration)), and the user is not in mainland China ([config.toml(5), "Region"](config.toml.md#region)), so that `lip` sends the GitHub requests directly, `lip` checks whether it reaches GitHub, while the interface goes on. When the user is in mainland China, `lip` uses the automatic proxy and makes no check. Reading the configuration for this writes no file, as in a dry run ([lip(1), "Dry run"](lip.md#dry-run)).

The **reachability check** is an HTTPS GET of `https://github.com/LiteLDev/lip.git/info/refs?service=git-upload-pack`, sent directly, following redirects. It succeeds when the headers of a response whose status is 2xx arrive within 10 seconds of the start of the request; otherwise it fails. `lip` writes nothing that it reads from the response to a file. The check is made at most once per start of the interface, and only in the case above.

When the check fails, the interface asks the user how `lip` reaches GitHub, offering:

- **a proxy**: the user enters a URI. `lip` makes the check through it, as for a `github_proxy` of that value: the request is sent to the URL that the proxy makes of it, and is not sent directly when it fails. When that check succeeds, or when it fails and the user then asks to keep the proxy, `lip` sets `github_proxy` to the URI, as `lip config set github_proxy <URI>` does ([lip-config(1)](lip-config.md)).
- **direct**: `lip` sets `github_proxy` to the empty string, as `lip config set github_proxy ""` does; `github_proxy` is then configured, and the interface does not ask again.
- **later**: `lip` changes nothing, and asks again the next time the interface starts and the check fails.

The interface asks once no other question is open in it; the question changes nothing until the user answers it.

The interface shows the value of `github_proxy`, and, when it is not configured, whether `lip` uses the automatic proxy. The user may set it to a URI, to the empty string, or remove it, so that `lip` decides again by the region, as `lip config set` and `lip config delete` do.

### Commands

In the interface, the user asks for the commands of [lip(1)]. `lip` carries out each of them as the page of the command defines for the arguments the user gives, with the selected workspace as its working directory, with these differences:

- A result, a message and help are shown in the interface, instead of being written to standard output or standard error as [lip(1), "Output"](lip.md#output) defines.
- `lip pkg migrate` asks the user in the interface, and does not fail because a standard stream is not a terminal. The interface creates and edits `lip.toml` as "Package file" defines, instead of carrying out `lip pkg init`.
- When `<FILE>` exists, `lip pkg export` asks the user in the interface whether to replace it, instead of failing; when the user answers yes, the archive replaces `<FILE>` once it is written, and `<FILE>` is left as it was when the command fails.
- A setup ([lip-setup(1)](lip-setup.md)), by `lip setup` or `lip install`, asks the user in the interface whether they accept the license, unless the user gave `--accept-eula`, and does not fail because a standard stream is not a terminal. When the user applies a setup whose dry run named left out packages, that is their answer to whether to uninstall them.
- Preparing the system ([lip-workspace(7), "System dependencies"](lip-workspace.md#system-dependencies)) asks the user in the interface whether to install Rosetta 2, unless the user gave `--accept-rosetta-license`, and does not fail because a standard stream is not a terminal.
- A command that fails does not end the interface.
- `lip run` is carried out as "Server" defines.

Before a workspace operation, `lip` may carry out the same command as a dry run ([lip(1), "Dry run"](lip.md#dry-run)). The operation that the user then asks for may use what that dry run read from the network, such as the version tags, the package files and the archives it downloaded, instead of reading it again; it reads the workspace only after it took the workspace lock ([lip-workspace(7), "Carrying out an operation"](lip-workspace.md#carrying-out-an-operation)). When that dry run finds that the operation would install no package, uninstall none, and leave the state file with the value it has, the interface does not offer to carry out the operation; a state file that does not exist has no value.

While the server of the selected workspace runs ("Server"), the interface carries out no `lip setup`, `lip install`, `lip uninstall` or `lip update` for it.

When the user cancels a workspace operation in the interface while it changes the workspace, the operation is cancelled and undone ([lip-workspace(7), "Atomicity"](lip-workspace.md#atomicity), rule 2).

### Package file

The user may ask the interface to create the package file `lip.toml` ([lip.toml(5)]) of the selected workspace when it has none, and to edit it when it has one. `lip` reads a `lip.toml` that exists as a TOML file ([README, "Files"](README.md#files)), and the interface does not let the user edit one that is not a TOML file, or in which a key that [lip.toml(5), "Keys"](lip.toml.md#keys) describes holds a value of another type than the one it states.

While the user edits it, `lip` may read, for each dependency: the catalogue ("Catalogue"); for `github.com/LiteLDev/bds`, the builds list ([lip-package(7), "The server"](lip-package.md#the-server)); for a package id of CurseForge, the API that [lip-package(7), "CurseForge"](lip-package.md#curseforge) reads, as "CurseForge" does; for the id of a content package ([lip-package(7), "Content packages"](lip-package.md#content-packages)), only the state file; for `github.com/LiteLDev/minecraft`, nothing; and, for any other package id that the catalogue does not list, the version tags of its repository ([lip-package(7), "Remote repositories"](lip-package.md#remote-repositories)). Before it writes `lip.toml`, it may read the versions of the game and of the loader as "New server" reads them. It reads them as a dry run does ([lip(1), "Dry run"](lip.md#dry-run)), and writes nothing that it reads from them to a file, other than the entries of the cache that "Catalogue" names.

`lip` writes `lip.toml` only when the user saves it and then confirms, and writes it atomically ([README, "Files"](README.md#files)). What it writes is a TOML file whose value is that of the file it read, or an empty object when there was none, with `format` set to `4` and each key that lip.toml(5) describes set to the value the user gave it, or removed when the user removed it; every other key keeps its value. An optional string that the user leaves empty, and an empty string in `info.tags`, `urls`, `preserve`, `purge` or `hooks`, are not written. `lip` saves no `lip.toml` that is not a valid package file. When `lip.toml` changed after `lip` read it, `lip` writes it only when the user confirms once more. Which characters of the file read, such as its comments, the file written keeps is not defined here.

### Server

The server that the user starts in the interface is the managed server of the selected workspace ([lip-run(1), "Managed servers"](lip-run.md#managed-servers)): `lip` starts it as `lip run --managed --detach` would, with the selected workspace as its working directory and the environment variables of the client of the interface, unless it runs already, except that preparing the system asks the user in the interface whether to install Rosetta 2 ([lip-workspace(7), "System dependencies"](lip-workspace.md#system-dependencies)), as "Commands" defines. When it fails before its server starts, the failure is shown in the interface.

The interface shows the managed server of the selected workspace, whichever client or interface started it, and whether it runs, waits to be restarted ([lip-run(1), "Restarting"](lip-run.md#restarting)), or ran and with which exit code. It shows what that server writes to its standard output and its standard error, and the messages of `lip` about it, as an attached client gets them ([lip-run(1), "Attaching"](lip-run.md#attaching)). It gives that server the lines that the user enters for it, each ended by LF (U+000A), and asks `lip` to stop for it ([lip-run(1), "Stopping"](lip-run.md#stopping)) each time the user asks the interface to stop the server, also while `lip` waits for it to exit after it was asked to stop, so that the user can end a server that does not exit. The interface shows, for each workspace of the workspace list, whether its managed server runs.

For "Commands" and "Configuration", the server of a workspace **runs** while its managed server runs, or while a process holds the server lock of the workspace ([lip-workspace(7), "Server lock"](lip-workspace.md#server-lock)), as a `lip run` that is not managed does.

Quitting the interface does not stop a managed server. When the server exits, the interface goes on.

When `lip` itself carries out the interface ([lip-daemon(1), "Fallback"](lip-daemon.md#fallback)), the servers that it starts are not managed servers: `lip` runs them as above, in its own process, and when the user quits the interface while any of them runs, `lip` is asked to stop for each, and the interface ends once they have all exited. Each time the user quits the interface again meanwhile, `lip` is asked to stop again for each that runs.

### Configuration

The interface shows the **configuration files** of the selected workspace, and lets the user edit them:

- `server.properties`, `allowlist.json` and `permissions.json` at the workspace root, the files of the server; and
- the configuration files of each installed mod ([lip-workspace(7), "Terms"](lip-workspace.md#terms)), found in its mod directory `mods/<mod name>/`: the regular files in it whose names end in `.json` or `.toml`, below its directory `config/` at any depth, and `config.json` and `config.toml` directly in it.

A configuration file that does not exist is not created, except `allowlist.json` and `permissions.json`, which `lip` reads as the empty array `[]` when they do not exist. The server and the mods should create their files when the server first starts.

`lip` writes a configuration file only when the user saves the changes they made to it, and writes it atomically ([README, "Files"](README.md#files)). It writes nothing else to the workspace for it. A change takes effect when the server is next started.

While the server of the selected workspace runs ("Server"), the interface does not save `server.properties`, `allowlist.json` or `permissions.json`. It saves the configuration files of the mods all the same.

A **property** of `server.properties` is a line of it that does not start with `#` and contains `=`: its key is the text before the first `=`, without the spaces around it, and its value the text after that `=`. Saving `server.properties` replaces the value of each property that the user changed, and changes no other character of the file.

`allowlist.json`, `permissions.json`, and a configuration file of a mod whose name ends in `.json`, are read as [JSON] texts in UTF-8 that may contain comments (`//` to the end of the line, and `/*` to `*/`) and a comma after the last member of an object or the last element of an array. Saving one writes it as a JSON file ([README, "Files"](README.md#files)) holding the value read with the user's changes, the members of each object in the order they were read in and the members the user added after them. The whitespace of the file written is not defined here; it holds no comments.

A configuration file of a mod whose name ends in `.toml` is read as a TOML file ([README, "Files"](README.md#files)), and a value that the user gives in it is not null, which TOML cannot hold. Saving one changes its text only where the value saved differs from the value read: a key whose value changed holds the new value, written inline, in place of the old one; a key or a table that is gone is removed with its lines; a new key goes after the last key of its table, and a new table after the tables it belongs with. Every other character of the file, its comments included, stays as it is. When the value saved cannot be written so, such as when an element that is not a table was added to an array of tables, the file is written whole as a TOML file holding that value; it then holds no comments, and its layout is not defined here.

A configuration file that `lip` cannot read as this section defines is shown, and is not written. What the interface shows of each configuration file is not defined here.

#### Schemas

A configuration file of a mod may have a **schema**, a [JSON Schema] that describes its value. Its **schema reference** is:

- in a `.json` file, the value of the member `$schema` of the object that the file holds, when it is a string;
- in a `.toml` file, the rest of the first line that starts with `#:schema` among the comment lines and blank lines that start the file, without the spaces around it, as [Taplo] reads it; without one, the value of the top-level key `$schema`, when it is a string;
- otherwise, when the directory of the file has a regular file `<stem>.schema.json`, `<stem>` the name of the file without its last extension, that name.

A reference that starts with `https://` is a URL. `lip` gets it with an HTTPS GET, following redirects, whatever `github_proxy` ([config.toml(5)]) is, and keeps the body in the cache as the `http-<H>` entry of that URL ([lip-userspace(7), "Cache"](lip-userspace.md#cache)); when the request fails, it uses that entry if it exists. Any other reference is a relative reference ([RFC 3986]), resolved against the file; it is used when it names a regular file in the mod directory, and not otherwise. A reference of another scheme, such as `http:` or `file:`, is not used.

A schema is a JSON file ([README, "Files"](README.md#files)) holding a JSON Schema of draft-07, 2019-09 or 2020-12, by its own `$schema`, and of 2020-12 without one. A reference in it (`$ref`) is resolved against the URI of the schema as its draft defines, and the schema that it names is got as above: a URL, or a file in the mod directory. A schema that cannot be got or read, or that a reference of which cannot be, is not used: the file is edited as without a schema, and the interface says why.

With a schema, the value of the file (for a `.toml` file, the JSON value it represents) is validated against it. The interface shows, for a value, the annotations `title` and `description` that the schema gives to its location, and marks a value at whose location, or below it, the validation gives an error. A change that the user makes is not taken when, with it, the validation gives an error at the location of the value changed, or below it, that it does not give without it; for a value added to an array or removed from it, at the location of the array. The member or key `$schema` that is the schema reference is not changed by the user. A file whose value is not valid against its schema is saved all the same. What else the interface shows of a schema is not defined here.

### Catalogue

The **catalogue** is the set of JSON files below `https://levimc.org/api/v5/mods/`:

| File | Describes |
|---|---|
| `index.json` | Every mod of the catalogue. |
| `<id>/index.json` | The mod whose member `id` in `index.json` is `<id>`. |

`lip` reads a file of the catalogue with an HTTPS GET of its URL, following redirects, whatever `github_proxy` ([config.toml(5)]) is, and sends these requests only while the interface runs. It keeps each file that it reads in the cache, as the `http-<H>` entry of its URL with its `http-<H>.meta` entry ([lip-userspace(7), "Cache"](lip-userspace.md#cache)), and writes nothing else that it reads from them to a file:

- When the `fetched` of the meta entry is less than 10 minutes ago, `lip` reads the file from the cache, and sends no request.
- Otherwise it sends the GET, with the header `If-None-Match` with the `etag`, and `If-Modified-Since` with the `last_modified`, that the meta entry records, when the `http-<H>` entry exists. A response of status 304 says that the file is unchanged: `lip` reads the entry, and writes the meta entry again with the time now. A response of status 2xx is the file: `lip` writes the entry and its meta entry.
- When the request fails, or its response has another status, `lip` reads the `http-<H>` entry when it exists, however old it is.

Within one process, a file read less than 10 minutes ago may be used again without reading the cache. The content of the files is not defined here, except that the member `id` of a mod is a package argument ([lip(1), "Package arguments"](lip.md#package-arguments)) that names the mod, and that a mod in `index.json`, and a version of a mod, may have the member `games`, an object whose member `server`, when it is an array, holds the versions of the game, written `a.b.c`, that the mod or the version runs on as a server, as the catalogue derives them along all of its dependencies on `github.com/LiteLDev/bds`, directly or through other packages. A game version `a.b.c` or `a.b.c-patch.d` is one of them when `a.b.c` is. Where the interface tells which versions of a mod fit the game of a workspace, it tells it by `games` when the version has it, and otherwise by the ranges of the dependencies of the version itself on `github.com/LiteLDev/bds`. The interface does not offer to install a variant `client`, or `client_` followed by one or more characters, of a version that the catalogue reads from a `tooth.json`: "tooth.json" ([lip-compatibility(7)](lip-compatibility.md#toothjson)) reads no such variant for the server.

A file of the catalogue that cannot be read is not a failure of a command.

### CurseForge

Besides the catalogue, the interface may list projects of [CurseForge] that the user can install as packages of [lip-package(7), "CurseForge"](lip-package.md#curseforge), naming each by the package argument `curseforge.com/<id>`, `<id>` its `id`. `lip` reads the API of CurseForge as that section does, with the header `x-api-key` and following redirects, and sends these HTTPS GET requests:

- `https://api.curseforge.com/v1/categories?gameId=78022&classesOnly=true`;
- `https://api.curseforge.com/v1/mods/search?gameId=78022&sortField=<field>&sortOrder=desc&index=<index>&pageSize=50`, optionally followed by `&searchFilter=<search>`, `<search>` the search of the user percent-encoded, `<field>` 2, 3 or 11, and `<index>` 0, 50, 100 and so on, below 10000;
- `https://api.curseforge.com/v1/mods/<id>/description`; and
- the requests of [lip-package(7), "CurseForge"](lip-package.md#curseforge) for a source `curseforge.com/<id>`.

A project that it lists is one of the classes whose `slug` in the first response is `addons`, `maps`, `worlds`, `texture-packs` or `scripts`, and has in its `latestFilesIndexes` a member whose `filename` ends with `.mcaddon`, `.mcpack` or `.mcworld`, compared ASCII case-insensitively. A build of `lip` without an API key sends none of these requests. `lip` sends them only while the interface runs, and writes nothing that it reads from them to a file. A response that cannot be obtained is not a failure of a command.

## EXIT STATUS

`lip` exits with code 0 when the user quits the interface, whatever the commands carried out in it did, and whatever code the servers exited with.

## FILES

- `workspaces.json` in the state directory: the workspace list ("Workspaces").
- `config.toml` in the config directory: the user configuration, which gives the interface language ("Language"), and which "GitHub reachability" may write ([config.toml(5)]).
- `http-<H>` entries in the cache directory: the schemas of configuration files that are URLs ("Schemas"), and the files of the catalogue with their `http-<H>.meta` entries ("Catalogue").

## SEE ALSO

[lip(1)], [lip-config(1)](lip-config.md), [lip-daemon(1)], [lip-run(1)], [lip-setup(1)](lip-setup.md), [config.toml(5)], [lip.toml(5)], [lip-workspace(7)](lip-workspace.md), [lip-userspace(7)], [lip-uri(7)](lip-uri.md)

[lip(1)]: lip.md
[lip-daemon(1)]: lip-daemon.md
[lip-run(1)]: lip-run.md
[lip-userspace(7)]: lip-userspace.md
[lip.toml(5)]: lip.toml.md
[config.toml(5)]: config.toml.md
[JSON]: https://www.rfc-editor.org/info/rfc8259
[JSON Schema]: https://json-schema.org/specification
[Taplo]: https://taplo.tamasfe.dev/
[RFC 3986]: https://www.rfc-editor.org/info/rfc3986
[CurseForge]: https://www.curseforge.com/minecraft-bedrock
