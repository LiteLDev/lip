state.json(5)

# NAME

state.json - the state file of a workspace

# SYNOPSIS

*.lip/state.json*, in a workspace (*lip-workspace*(7)).

# DESCRIPTION

The *state file* is the JSON file *.lip/state.json*, valid against *state.schema.json*. It records the environment of the workspace, its game and its installed packages. Packages and paths are those of *lip-workspace*(7): a path is relative to the workspace and */*-separated. A workspace without a state file has no installed packages and no recorded environment, unless *lip-compatibility*(7), "tooth\_lock.json" reads one for it. A state file that records the platform *"linux-x64"* is read as *lip-compatibility*(7), "Workspaces of linux-x64" defines.

The state file is only written atomically, through *.lip/state.json.tmp* (*lip-workspace*(7), "Carrying out an operation"), so a process reading it without the workspace lock reads either the file before an operation or the file after it.

## Members

The top-level object:

[[ *Member*
:[ *Presence*
:[ *Value*
|  *format*
:  required
:  *4*.
|  *side*
:  required
:  The side of the environment: *"server"* in a workspace of *lip* (*lip*(1), "Environment"), *"client"* in an instance of a launcher (*lip-workspace*(7), "Workspaces of the client").
|  *platform*
:  required
:  A non-empty string: the platform of the environment.
|  *game*
:  optional
:  The game of the workspace (*lip-package*(7), "The game"), as the game provider of the host installed it last: an object with the required member *build*, a string, its build (*lip-package*(7), "Game versions"), and the optional member *build\_hint*, *""* (its default), *"windows"* or *"linux"*: the build of the server, *""* being read as *"windows"* in a workspace of the server; *""* in an instance. The game is not a package, and has no member *explicit*. Uninstalling packages keeps it (*lip-workspace*(7), "The game"). Without it, the workspace has no game that an operation installed (*lip-workspace*(7), "The game").
|  *packages*
:  required
:  An array with one object for each installed package, in installation order. The game is not a package, and no member of *packages* is a package of *github.com/LiteLDev/minecraft* or *github.com/LiteLDev/bds*.

A member of *packages*:

[[ *Member*
:[ *Presence*
:[ *Value*
|  *manifest*
:  required
:  The package file of the package, as *lip-package*(7), "Resolution" read it.
|  *variant*
:  required
:  A string: the variant of the source of the package.
|  *explicit*
:  required
:  A boolean: whether a request named the package. Such a package is *explicitly installed*; any other is a *dependency package*.
|  *ref*
:  required
:  A string: the source of the package, a local path recorded as the *file:* URI <https://www.rfc-editor.org/info/rfc8089> of its absolute path.
|  *commit*
:  for a remote git repository
:  A string of 40 lowercase hexadecimal digits: the commit the archive of the package was at. A package resolved through a host *SourceProvider* (such as *lip-package*(7), "CurseForge"), or from a URL or local path, has none.
|  *files*
:  required
:  An array of strings: the paths of the files the package owns.
|  *asset\_data*
:  optional
:  An object mapping asset type names (strings) to opaque JSON objects persisted by the host's *AssetHandler* (*lip-sdk*(3), "Host interfaces"), such as pack metadata or world directories. The Core SDK preserves *asset\_data* verbatim without interpreting its members.
|  *worlds*
:  optional (legacy, read-only)
:  Deprecated legacy member: an array of strings recording world directories written by *"mcworld"* assets. When reading a state file that records *worlds* and has no *asset\_data["mcworld"]*, readers normalize it into *asset\_data["mcworld"]* as *{"worlds": <worlds>}*. New writes emit *asset\_data* only and never write top-level *worlds*.
|  *hooks\_confirmed*
:  optional
:  A string of 64 lowercase hexadecimal digits: the hooks hash of the package whose hook commands the user let run (*lip-workspace*(7), "Confirming hook commands").
|  *overrides*
:  optional
:  An array of objects: files of other installed packages that this package overrode (*lip-workspace*(7), "Installing and uninstalling"). Each object has required *path* (workspace-relative path), *owner* (the identity of the overridden package), *backup* (64 lowercase hexadecimal digits: the SHA-256 of the saved copy in *.lip/overrides/<backup>*), and optional *executable* (boolean, default *false*: whether the saved copy had mode 0755 off Windows).

A state file whose top-level object has the key *runtime*, or whose *platform* is *"server"* or *"client"*, is invalid: these are the keys of lip before v0.40. A state file that records a package of *github.com/LiteLDev/bds* is read as *lip-compatibility*(7), "Packages of the server" defines.

A program that writes the state file keeps, for each package that it keeps installed, every member of its *manifest*, other than those that a page of this protocol changes, such as *lip-compatibility*(7), "Workspaces of linux-x64", and every member of the package that this page describes, *overrides* and *hooks\_confirmed* included, unless a workspace operation changes it; and it keeps *game* unless the operation changes the game.

## The origin of a package file

In an instance, LeviLauncher writes in the *manifest* of a package the member *x-levilauncher-read-from*, a string that names the file that the package file was read from: *"tooth.json"* for a package read from a *tooth.json* (*lip-compatibility*(7), "tooth.json"), and *"lip.toml"* for one read from a package file. It writes it for each package that an operation installs, and for each installed package whose origin it had to read (*lip-workspace*(7), "Role variants"). *lip.toml*(5) does not describe this key, so the package file is read as without it, and the key is kept as the rest of *manifest* is. A *manifest* without it does not say which file the package file was read from.

# SEE ALSO

*lip-list*(1), *journal*(5), *lip-modorder*(5), *lip-workspace*(7), *lip-compatibility*(7)
