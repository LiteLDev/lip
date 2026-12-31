lip-workspace(7)

# NAME

lip-workspace - workspaces and operations on them

# DESCRIPTION

## Terms

- *workspace*: A directory into which packages are installed. Paths in this page are relative to it and */*-separated, unless said to be absolute.
- *package*: In this page, a candidate (*lip-package*(7), "Resolution"); its *entry* is its selected entry.
- *mod*: A package that is a mod (*lip-package*(7), "Resolution"). Its *mod directories* are *mods/<n>/* for each of its mod names *<n>*; the *mod directory* of an asset of type *"mcmod"* is that of its mod name.
- *file package*: A package that is not a mod.
- *identity*: The identity of a package (*lip-package*(7), "Resolution").
- *source of a package*: The source of the request or the key of the dependency that it was resolved for.
- *operation*: Installing, uninstalling or updating packages in a workspace as one unit, including every package it installs, replaces or uninstalls as a dependency.
- *request*: A pair (source, range) given to an operation.
- *failure*: A condition that aborts the operation in progress.
- *change*: Creating, replacing or deleting a file or a directory in the workspace, other than below *.lip*.
- *Windows platform*: A platform that starts with *win*.
- *host*: The program that carries out the operation, with an SDK (*lip-package*(7), "Terms"): *lip*, or a launcher.
- *hook command*: A string of *hooks*, run as a program ("Running programs") by the shell of the platform of the environment: for a Windows platform, *cmd* with the arguments */s* and */c* followed by the string, which on Windows is written on the command line in double quotes, so that *cmd* runs it as it is, and under Wine is passed as "Running programs" defines; for any other platform, *sh* with the arguments *-c* and the string. A non-zero exit code is a failure. Running a member of *hooks* runs its hook commands in order.

## Environment and layout

Each operation has one environment: it resolves sources for it ("Valid states"), and the state file it writes records it (*state.json*(5)). How an operation gets its environment is not defined here.

*.lip* at the workspace root is the directory of "The .lip directory".

In LeviMC workspaces (*lip* and the launchers), mod directories are below *mods* at the workspace root, the game directory LeviLamina loads mods from; hosts protect *mods* via *EngineOptions.protectedDirs* (*lip-sdk*(3), "engine") so that *purge* and empty-directory cleanup never delete it. When *mods* is a link, it is a failure for LeviMC hosts. The Core SDK itself has no built-in knowledge of *mods* or any game-specific directory.

When the platform of the environment is a Windows platform and *lip* does not run on Windows, the paths of the workspace are *case-insensitive*, as they are to the programs that Wine runs ("Running programs"):

- wherever this page compares a path in the workspace with another path, or matches it against a glob of *preserve* or *purge*, *A*–*Z* equal *a*–*z*;
- a file is written in place of the existing file, and below the existing directories, that its path names so, not beside them; and
- when a path names more than one existing file or directory so, it is a failure.

## Workspaces of the client

*lip* manages only workspaces whose side is *"server"* (*lip*(1), "Environment"). LeviLauncher and LeviLauncher for Android, the *launchers*, manage workspaces whose side is *"client"*: their *instances*, each a directory in which a launcher sets up and runs the client of the game, as the game provider of the instance (*lip-package*(7), "The client game"). This page applies to them, with the differences that this section names.

The environment of an operation of a launcher has the side *"client"*, and the platform that the state file records, or, without a state file, the platform that the launcher gives the instance, which is not defined here. When the state file records another side, the operation fails before it changes anything. So, wherever a launcher reads a side that is not given, such as that of a link without *side* (*lip-uri*(7), "Reading a link"), it is *"client"*, as it is *"server"* for *lip*. Where a launcher writes the files of the assets of the types *"mcpack"*, *"mcaddon"* and *"mcworld"*, and which worlds it activates packs in ("Bedrock content"), is not defined here.

A launcher writes the load order of the mods of an instance as *lip-modorder*(5) defines.

*Role variants*

A package read from a *tooth.json* keeps its build for the client in its variant *client*, or *client\_<y>* beside *<y>*, a *role variant* (*lip-compatibility*(7), "tooth.json"), and mods read from a *tooth.json* depend on *X#client*; a later release of the same package X read from a package file has its build for the client in an entry of *""*, or of *<y>*, instead. In an instance, LeviLauncher reads such dependencies so; any other program, and LeviLauncher in a workspace of the server, reads every dependency as it is written:

. A dependency on *X#client*, or *X#client\_<y>*, of a package read from a *tooth.json*, installed or a candidate, names, among the releases of X read from a package file, the candidates of *X*, or *X#<y>*, for the same range; among the releases read from a *tooth.json*, the candidates of the role variant itself. A candidate so named has the identity, and the source, *X*, or *X#<y>*. A dependency written in a package file, and a request, are read as they are written.
. A package of a role variant of X read from a *tooth.json*, and a package of X, or *X#<y>*, read from a package file, are two builds of one package: an operation installs no state that has both, unless both were installed before it.
. When the candidate of a request is a package of X, or *X#<y>*, read from a package file, and the role variant of it is installed, read from a *tooth.json*, or when the candidate is a package of a role variant read from a *tooth.json*, and X, or *X#<y>*, is installed, read from a package file, the operation replaces the installed package: it is no longer explicitly installed, and it is uninstalled unless another package needs it. A role variant of X read from a package file is never replaced so.
. Which file an installed package was read from is told by the member *x-levilauncher-read-from* of its *manifest* (*state.json*(5), "The origin of a package file"). Without it, a *manifest* that has another top-level key than *format*, *id*, *version*, *info* and *variants*, or a variant without exactly one entry, or an entry of another side or platform than those of the environment, or an asset of type *"mcmod"*, was read from a package file; otherwise LeviLauncher reads the archive of the package, at the commit that the state file records, or from its source, only when what one of rules 1 to 3 decides depends on it. It reads no archive of a content package ("Content packages"), which is read from a package file, nor, in an uninstall, that of a package that the uninstall removes or whose dependency (k, R) only one installed package can satisfy whichever file it was read from. A package whose archive cannot be read is read as it is written: none of rules 1 to 3 applies to it.

## Running programs

A *program* is a command line that the host runs in a workspace: a hook command, or the server (*lip-run*(1)). An SDK runs no program itself: it has the command runner of its host run each hook command (*lip-sdk*(3), "Host interfaces"). The rest of this section, and "System dependencies", bind *lip* as a host; how a launcher runs a hook command is not defined here.

A program runs with the workspace as working directory and with the environment variables of *lip*. A program that cannot be started is a failure.

When the platform of the environment is a Windows platform and *lip* does not run on Windows, the program is run by Wine <https://www.winehq.org/>: *lip* runs the *wine* program of the Wine of *lip* ("System dependencies"), never another one, with these arguments: for a hook command, *cmd*, */s*, */c* and the string, as one argument; for the server, the absolute path of its file (*lip-run*(1)). Wine passes them to the Windows program as one command line, writing each *"* of an argument as *\\"*, which *cmd* reads as it is; a hook command whose string contains *"* should therefore not be run by Wine. *lip* sets for *wine*:

[[ *Variable*
:[ *Value*
|  *WINEPREFIX*
:  When it is unset or empty for *lip*: the absolute path of *.lip/wine*.
|  *WINEDEBUG*
:  When it is unset for *lip*: *-all*.
|  *WINEDLLOVERRIDES*
:  When it is unset for *lip*: *mscoree,mshtml=;winemac.drv,winex11.drv=d*. This turns off Wine Mono, Wine Gecko and the graphics drivers of Wine for macOS and X11, so that no program waits for a window or for the window server: a user who is not logged in to the desktop, such as one through SSH, runs them too.

The *exit code* of a program is the status that the process *lip* started exits with, *wine* included, or 128 + n when signal n (*signal*(7) <https://man7.org/linux/man-pages/man7/signal.7.html>) ends it. Wine creates its prefix when it is missing; what the prefix holds is not defined here.

In every other case *lip* runs the program itself, finding *sh* through *PATH*. On Windows, when the Visual C++ runtime is installed for the user and not for the system ("System dependencies"), *lip* puts the runtime directory first in *PATH* for the program.

## System dependencies

The *system dependencies* are what the programs of a Windows platform need of the system that runs them, besides the workspace. They are requirements of *lip*, which prepares them as the host of its workspaces, its command runner and its game provider (*lip-package*(7), "The server"); the SDKs have none of them. The version of *lip* names, for each of them, the files it downloads to install it: for each file, an HTTPS URL and the SHA-256 of its content. Which files these are is not defined here.

- *Wine of lip*: When *lip* does not run on Windows, a build of Wine <https://www.winehq.org/> for the system *lip* runs on, installed in the data directory (*lip-userspace*(7), "Data directory") and shared by every workspace. It is installed when that build has been extracted there completely; a build that is partly extracted is never run. Linux on x64 and macOS have one; macOS on arm64 runs it through Rosetta 2 <https://support.apple.com/102527>, which is installed when the file */Library/Apple/usr/libexec/oah/libRosettaRuntime* exists. Any other system has none.
- *Visual C++ runtime*: When *lip* runs on Windows, the Microsoft Visual C++ 2015–2022 Redistributable for x64. It is *installed for the system* when the value *Installed* of the registry key *HKEY\_LOCAL\_MACHINE\\SOFTWARE\\Microsoft\\VisualStudio\\14.0\\VC\\Runtimes\\x64* of the registry of Windows, in its 64-bit or its 32-bit view (Registry views <https://learn.microsoft.com/windows/win32/winprog64/registry-redirector>), is the *REG\_DWORD* 1. It is *installed for the user* when its files, the DLLs of the runtime for x64 that Microsoft lets an application carry with it, have been extracted completely into the *runtime directory*, a directory of the data directory; files that are partly extracted are never used. It is installed when it is installed for the system or for the user. When *lip* does not run on Windows, the Wine of *lip* has a Visual C++ runtime of its own, and *lip* installs none.

*Preparing* the system for a workspace whose environment has a Windows platform is, in order:

. When *lip* does not run on Windows: when the system has no Wine of *lip*, it is a failure. When it is macOS on arm64 and Rosetta 2 is not installed, *lip* installs it ("Installing Rosetta 2"). When *lip* runs on Linux, and the dynamic linker of the system (*ld.so*(8) <https://man7.org/linux/man-pages/man8/ld.so.8.html>) cannot load the shared library *libgnutls.so.30*, or can load *libfreetype.so.6* but not *libfontconfig.so.1*, it is a failure, and its message names the libraries it cannot load; to tell the user how to install them, *lip* may read the identification of the system, the file */etc/os-release*, or */usr/lib/os-release* when that one cannot be read (*os-release*(5) <https://www.freedesktop.org/software/systemd/man/latest/os-release.html>). When the Wine of *lip* is not installed, *lip* downloads its archive over HTTPS and extracts it into the data directory. When the SHA-256 of the archive differs from the one the version of *lip* names, it is a failure, and nothing is extracted.
. When *lip* runs on Windows and the Visual C++ runtime is not installed, *lip* downloads an archive of its files over HTTPS, and extracts them into the runtime directory, as the user that runs *lip*, without administrator rights. When the SHA-256 of the archive differs from the one the version of *lip* names, it is a failure, and nothing is extracted.

*Installing Rosetta 2* accepts the license of Rosetta 2, the software license agreement of Apple that *softwareupdate --install-rosetta* shows. When the user gave *--accept-rosetta-license* to the command, *lip* does not ask. Otherwise, *lip* writes in a message that it installs Rosetta 2 and that this accepts that license, and asks the user on the terminal whether to install it; when standard input or standard error is not a terminal, it is a failure, and *lip* does not ask; when the user does not answer yes, it is a failure. The answer is not recorded. *lip* then runs *softwareupdate --install-rosetta --agree-to-license* as the user that runs *lip*, with its standard input empty. An exit code other than 0 is a failure, and so is Rosetta 2 not being installed once it has exited. The message of any of these failures names the command *softwareupdate --install-rosetta --agree-to-license*, by which the user installs Rosetta 2 themselves, and says that on some versions of macOS it needs an administrator.

*lip* prepares the system:

- in an operation that runs a hook command, before it starts to change the workspace ("Carrying out an operation"); and
- before *lip run* starts the server (*lip-run*(1)).

The downloads and installations of preparing are not changes. Nothing that preparing installed is uninstalled, whether the operation succeeds or fails.

## Valid states

A package whose source is a remote repository *r#v@x*, *x* a ref, *stands in* for every candidate of *r#v* (same *r* and *v*, no ref) for a range its version satisfies. A source with a ref is satisfied only by its own candidates.

The set S of packages installed in a workspace, given the requests that made its explicitly installed packages, satisfies:

. For every request (s, range), S contains a candidate of Resolve(s, range, environment), or a package that stands in for one.
. For every dependency (k, R) of every package in S, S contains a candidate of Resolve(k, R, environment), or a package that stands in for one.
. No two packages in S have the same identity, and no two mods in S have a mod name in common, compared ASCII case-insensitively.
. The game of the workspace, once the operation is carried out, satisfies every game dependency of every package in S and every game request ("The game").

An operation that cannot end in such an S is a failure. When several such S exist, packages earlier in the sequences of candidates should be preferred.

*Installed packages*

When the environment of an operation equals that of the state file, an installed package P, rebuilt from the state file, *satisfies locally*:

- a dependency (k, R), when the source of P is a remote repository source (a source that a *SourceProvider* handles included) of the location and the variant of k, with or without a ref, or a role variant that k names ("Role variants"), and the version of P satisfies R;
- a request (s, range) of an installation, when P is a dependency package, s is the source of P with the ref *@<version>* equal to the version of P, and the source of P has no ref or that same ref;
- a request (s, range) of an update, when s is the source of P and is either a file below *.lip/local* that exists or a remote repository with the ref *rev:<commit>* equal to the commit of P.

Wherever P satisfies a dependency or a request locally, it is its candidate, and the operation reads neither its source nor its archive to decide so. An operation that keeps P and then has to install it again ("Installing and uninstalling") reads its archive then. When an operation chooses a game (a setup or a game request), P satisfies a dependency locally only when that game satisfies the game dependencies of P. When no installed package satisfies a dependency locally, or keeping P leads to no valid S, the operation resolves the dependency from its source. *tests/sdk/conformance/engine/uninstall.json* holds cases of this section.

## The game

The game of a workspace is that of *lip-package*(7), "The game": the host provides it, and it is not a package. A request whose source is a remote repository whose location is *github.com/LiteLDev/minecraft* or *github.com/LiteLDev/bds* (*lip-package*(7), "Dependency kinds") is a *game request*: it requests the game, not a package. Its build hint is the variant of the source; a game request whose variant a game dependency may not have (*lip-package*(7), "Dependency kinds") fails the operation before anything changes. Its range is the version of its ref (*@<version>*), a range that the game versions of that version alone satisfy, or the range of the request without a ref.

An operation *keeps the game* when the game of the workspace satisfies every game dependency of the packages it would install or keep, and every game request; it then leaves the game alone. Otherwise it needs the *new game*. The *candidate builds* are the builds of the side of the environment (*lip-sdk*(3), "Game versions") and, for the side *"server"*, of the build hint *"windows"* or *"linux"* that these dependencies and requests select (*lip-package*(7), "The game"), which must all select the same one. Their game versions are taken from the highest SemVer <https://semver.org/spec/v2.0.0.html> precedence to the lowest, each with the first of the candidate builds whose release or patch it is, those of builds that are not previews first: the new game is the build of the first of them whose build satisfies them all. No build of the server is a preview. *lip-setup*(1), "The game version" chooses so too.

Only an operation that installs or updates packages changes the game, by installing the new game or upgrading the game to it, and only when the host agrees: the operation asks the confirmer of its host (*lip-sdk*(3), "Host interfaces", *Confirmer.confirmGame*) with the game of the workspace, or none, and the new game. When no build satisfies them all, or the host does not agree, the operation fails with *ERR\_PKG\_GAME\_VERSION\_UNSUPPORTED* (*lip-sdk*(3), "Errors") before anything changes. *lip* agrees only in a setup (*lip-setup*(1), "Setting up"), that of *lip setup* or the one that *lip install* or *lip update* carries out for a pack (*lip-install*(1), "Setting up"; *lip-update*(1), "Updating a pack"): there its answer is the question of the license of the game (*lip-setup*(1), "The license"), and it agrees when the user accepts the license, or, in the setup that *lip update* carries out (*lip-update*(1), "Updating a pack"), without asking. When a launcher agrees is not defined here.

No operation uninstalls the game. Uninstalling packages, all of them included, leaves the game, its files and its record in the state file in place. An uninstall (*lip-uninstall*(1)) neither reads the builds list nor changes the game, and does not fail because the game does not satisfy a game dependency of a package that it keeps.

The game is not part of the transaction of the operation ("Atomicity"):

- The operation installs the new game, with the game provider of the host, after it decides what it does and before it starts to change the workspace ("Carrying out an operation", step 5), and then writes the state file with the new game and its packages as before. When that fails, the operation fails, and no package changes.
- When the operation fails after the new game was installed, the new game stays, and the state file records it, with the packages as before the operation. An operation that the packages then need, such as the same setup again, keeps that game and changes only the packages.

A dry run installs no game, and asks the host nothing about it: it names the game that it would install.

## Installing and uninstalling

A package *owns* every file it writes to the workspace by the steps below. The keys named are those of its entry (*lip.toml*(5)).

*Installing* a package P is, in order:

. Run *hooks.pre\_install*.
. Write the files of each asset of the entry, in order. The archive of an asset is the archive of P for *"self"*; when the source of P is a local package file (*lip-package*(7), "Local paths"), a *"self"* asset is a failure, and its message should say to install the package from a ZIP archive or a directory. The archive of an embedded asset (*lip.toml*(5)) is the file *src* of the archive of P, read as a ZIP archive (*lip-package*(7), "Terms"); when the source of P is a local package file, like a *"self"* asset, when the archive of P has no file *src*, or when that file is not a ZIP archive, it is a failure. The archive of any other asset is the ZIP archive downloaded over HTTPS from the first of its *urls* that can be obtained; when none can, it is a failure.
	- *"self"* and *"zip"* (built into the Core SDK): every member of *place* is carried out, in order, its *src* a path in the archive of the asset:
		- File form: the file *src* is written to *dest*; without that file, it is a failure.
		- Directory form: every file below the directory *src* is written into *dest*, at its path relative to *src*; without a file below *src*, it is a failure.
		- Glob form: every file whose path matches the glob *src* is written into *dest*, at its path relative to the leading segments of *src* containing none of *\**, *?* and *[*. A glob matching no file writes nothing.
		- The package file of P is never written.
	- Any other asset type, including *"mcmod"*, *"mcpack"*, *"mcaddon"* and *"mcworld"*: delegated to the host's *AssetHandler* (*lip-sdk*(3), "Host interfaces"). When no *AssetHandler* handles the asset type, the operation fails early with *ERR\_PKG\_UNSUPPORTED\_ASSET*, changing nothing. For LeviMC hosts:
		- *"mcmod"*: every file of the archive of the asset is written into the mod directory of the asset, at its path in the archive, owned by P.
		- *"mcpack"*, *"mcaddon"* and *"mcworld"*: the files that "Bedrock content" names are written.

	When two members of *place* or two assets write the same path, the later one wins.
. Run *hooks.post\_install*.

When a file is written to the workspace:

- When it is *.lip* or below it, it is a failure.
- When it is a file of the server (*lip-package*(7), "The server"), it is no longer one, and is written as a file that no package owns.
- When it is owned by another installed package O:
	- When P depends on O (directly or through other installed packages) and O does not depend on P, P *overrides* that file of O: before writing P's file, *lip* saves a copy of the existing file (and its executable bit off Windows) under *.lip/overrides/*, records the override in the state file (*state.json*(5)), writes P's file even if the path matches a glob of *preserve* of P, and P becomes the active owner of the file.
	- Otherwise it is a failure.
- When *lip* runs on Windows or the platform of the environment is a Windows platform, and a segment of its path other than *.* contains *:* or ends in *.* or a space, it is a failure.
- When it is not an override, exists, and matches a glob of the *preserve* of P, the existing file is kept.
- Otherwise it is written, replacing an existing one.

The globs of *preserve* and *purge* are matched against paths relative to the workspace.

A file of an *"mcworld"* asset is not owned by P ("Bedrock content").

*Uninstalling* a package P is, in order:

. Run *hooks.pre\_uninstall*.
. For each file owned by P that matches no glob of its *preserve*:
	- When P overrode that file of another package O, restore the saved copy from *.lip/overrides/* (with its executable bit off Windows) and return ownership of the file to O.
	- Otherwise delete the file.
. Delete each path that matches a glob of its *purge* and is not owned by another package; a directory is deleted with everything below it. *.lip* at the workspace root, everything below *.lip*, and each directory named in *EngineOptions.protectedDirs* (including *mods* for LeviMC hosts) never match, and a path below a protected directory does not match a glob only because that directory does.
. Run *hooks.post\_uninstall*.

Each directory that steps 2 and 3 left empty, except those in *EngineOptions.protectedDirs* (such as *mods* for LeviMC hosts), is deleted when the operation completes, if it is empty then (*journal*(5), "Recovery").

An operation fetches independent assets in parallel. What it installs, and the failure it reports, are those of fetching them one after another in installation order.

*Updating* a package uninstalls the old package, then installs the new one. When an operation replaces a package O that another kept package P overrides, P is also uninstalled before O and installed again after O, so that P overrides the files of the new O. When an operation uninstalls O without replacing it, P stays installed as it is and owns those files, and the state file no longer records that override; except that when O itself overrode such a file of another package Q that stays, P takes over the override of O, with the copy that O saved, so that P overrides that file of Q.

## Confirming hook commands

The hook commands of a package run only when the user lets them. An operation *may run hooks* unless the command was given *--no-hooks*, or *run\_hooks* (*config.toml*(5), "User configuration") is *false*. When it may not, it runs no hook command: installing and uninstalling skip their steps "Run *hooks.…*", and nothing else changes.

The *hooks hash* of a package is the lowercase hexadecimal SHA-256 of the UTF-8 octets of the JSON text that RFC 8785 <https://www.rfc-editor.org/info/rfc8785> (JCS) makes of the object with the four members *pre\_install*, *post\_install*, *pre\_uninstall* and *post\_uninstall* of the *hooks* of its entry, each an array of strings, empty when the entry gives none. So two packages whose hook commands are the same have the same hooks hash, whatever else differs.

When an operation may run hooks, a package that the operation installs, and whose *hooks* have a hook command, or that it uninstalls, and whose step "Run *hooks.…*" would run a hook command, *needs a confirmation* unless the state file records, for the installed package of the same identity, the hooks hash of that package as confirmed (*state.json*(5), *hooks\_confirmed*). So a package needs a confirmation the first time that it is installed with hook commands, and each time that its hook commands change.

When packages need a confirmation, *lip* writes, as messages, each of them with the hook commands of its *hooks*, and asks the user on the terminal whether to run them, once for all of them:

- When the command was given *-y* or *--yes*, or when standard input or standard error is not a terminal, *lip* does not ask, and the answer is yes: such a command follows *run\_hooks*, which is then *true*.
- In the interface (*lip-tui*(1), "Commands"), applying the plan of an operation whose dry run named these hook commands is the answer yes.
- When the user answers yes, the hook commands run.
- Otherwise, the operation runs no hook command of the packages that needed a confirmation, and goes on; the hook commands of other packages run.

*lip* asks after it decides what the operation does ("Carrying out an operation", step 3), after the questions of a setup (*lip-setup*(1), "Order"), and before it changes anything. A dry run asks nothing: it names the hook commands that it would ask about.

The new state file records as confirmed the hooks hash of each package that the operation installs and whose *hooks* have a hook command, when the operation may run hooks and the package needed no confirmation or the answer was yes, or when the state file before the operation recorded that hash as confirmed for the package of the same identity. Every other package keeps what the state file recorded for it.

## Bedrock content

This section binds hosts that handle *"mcpack"*, *"mcaddon"* and *"mcworld"* assets (*lip* and the launchers) through *host.AssetHandler* (*lip-sdk*(3), "Host interfaces"); the Core SDK implements none of these asset types itself.

A *pack* is a directory of an archive that has a file *manifest.json*, a JSON <https://www.rfc-editor.org/rfc/rfc8259> object, optionally with *//* and */\* \*/* comments and trailing commas, whose *header.uuid* is a string in the 8-4-4-4-12 hexadecimal form of a UUID and whose *header.version* is present. Its *pack id* is that *header.uuid* with *A*–*F* replaced by *a*–*f*. Its *kinds* are, for each member of its *modules* array whose *type* is:

[[ *type*
:[ *Kind*
:[ *Pack directory*
|  *"resources"*
:  resource pack
:  *resource\_packs/<pack id>/*
|  *"data"*, *"script"* or *"javascript"*
:  behavior pack
:  *behavior\_packs/<pack id>/*

Other module types, such as *"skin\_pack"*, name no kind. Writing a pack writes every file below its directory into each of its pack directories, at its path relative to the directory of the pack, and the package owns these files.

- *"mcpack"*: the pack is the directory, among those of the archive that have a *manifest.json*, with the fewest segments; of several, the first in ordinal order of their paths. It is written. When the archive has no *manifest.json*, or that one is not a pack, it is a failure.
- *"mcaddon"*: every file of the archive whose name ends with *.mcpack*, compared ASCII case-insensitively, is a ZIP archive written as the archive of an *"mcpack"* asset is; it is a failure when it is not a ZIP archive or has no pack. Every other directory of the archive that has a *manifest.json* that is a pack, and that is not the root and not below another such directory, is a pack, and is written. When the archive has no pack, it is a failure.
- *"mcworld"*: the *world* is the directory of the archive, among those that have a file *level.dat*, with the fewest segments; of several, the first in ordinal order of their paths. Without one, it is a failure. Its *world name* is the first line of its *levelname.txt*, without leading and trailing white space, with each character that is */*, *\\*, *:*, *\**, *?*, *"*, *<*, *>*, *|* or a control character replaced by *\_*, and without trailing *.* and spaces; when that is empty or the file is missing, the last segment of the path of the first of *urls*, or of *src* for an embedded asset, without its extension; when that is empty too, *world*. Its *world directory* is *worlds/<world name>/*. When the world directory exists in the workspace, nothing is written. Otherwise every file below the world is written into the world directory, at its path relative to the world. These files are not owned by the package: no package owns them, uninstalling never deletes them, and writing one is not a failure because another package owns it.

The *packs of a package* P are, when its entry has an asset of the type *"mcpack"* or *"mcaddon"*, the pack ids *x* for which P owns *behavior\_packs/x/manifest.json* (its behavior packs) or *resource\_packs/x/manifest.json* (its resource packs).

*Activating packs* makes the packs that an operation installs active in worlds of the workspace. It is done once per operation, after every package of it has been uninstalled and installed and before the state file is written, as changes of the operation:

. The *target worlds* are the world directory *worlds/<level name>/*, where the level name is the value of the property *level-name* of the file *server.properties* at the workspace root, without leading and trailing white space, or *Bedrock level* when that file, that property or its value is missing or empty; together with the world directory of each *"mcworld"* asset of each package the operation installs.
. For each target world and each of *world\_behavior\_packs.json* (behavior packs) and *world\_resource\_packs.json* (resource packs) in it, the *pack list* is the JSON array that file holds, read as *manifest.json* is, or an empty array when the file is missing. A file that is not a JSON array is a failure, and the operation is undone ("Atomicity" rule 2).
. From each pack list, each member that is an object whose *pack\_id* is a string equal, ASCII case-insensitively, to a pack of the same kind of a package that the operation uninstalls and does not install again, is removed.
. For each package that the operation installs, in installation order, and each of its packs of that kind, in ordinal order of pack id: when a member of the pack list is an object whose *pack\_id* equals the pack id ASCII case-insensitively, its *version* becomes the *header.version* of the pack's *manifest.json*; otherwise *{"pack\_id": <pack id>, "version": <that header.version>}* is appended.
. A pack list that differs from the one of step 2 is written to its file, creating the target world when it is missing. No package owns these files.

## Operations

Within an operation, a package is installed after the packages that satisfy its dependencies; the packages of a cycle of dependencies are installed in ascending order of their identities with *A*–*Z* replaced by *a*–*z*. This is the *installation order*.

Updating an explicitly installed package makes a request of its source again:

- a remote repository without a ref gives its highest version tag;
- *@<version>* and *rev:* give the same commit;
- *branch:* and *tag:* give the commit the branch or tag points to now;
- a URL is downloaded again;
- a local path is read again.

The package is replaced only when the package obtained differs in identity, version or commit.

An uninstall (*lip-uninstall*(1)) without *noDependencies* keeps the remaining explicitly installed packages and every installed package that they need, directly or through other kept packages, by the dependencies that the state file records. Such a dependency (k, R) is satisfied by the installed package whose identity is that of k (or of the role variant that k names), whatever its source, when its version satisfies R. When every dependency so reached is satisfied, the uninstall reads no source and no archive, other than as "Role variants" requires, uninstalls every other package, and writes the records of the kept packages unchanged and in their order, except that a named package that stays is no longer explicitly installed, an override of an uninstalled owner is dropped or taken over, and an origin that had to be read is recorded. Only when a dependency so reached has no such package does the uninstall resolve the kept packages as "Valid states" defines, still matching the other dependencies by identity.

Installing a package again from the state file installs it with the package file the state file records: for a remote repository, from the commit it records; otherwise from the archive its source names now.

## Content packages

A content package (*lip-package*(7), "Content packages") is installed with the source of a local file *.lip/local/<h>* that holds its archive, as a ZIP archive with the files of that archive, *<h>* being the SHA-256 of the content of that file in lowercase hexadecimal: so it can be read again when the file that the user installed it from is moved or changed. When an operation installs a content package whose source is another one, *lip* writes the archive of the package to *.lip/local/<h>*, unless that file exists, before it starts to change the workspace, and the state file records that source instead of the other. When an operation completes, *lip* deletes each file of *.lip/local* that the state file does not record as a source, and *.lip/local* when it is then empty. A dry run writes nothing there.

A request of *lip install* (*lip-install*(1)) whose first candidate is a content package that is already explicitly installed does not fail: the package obtained replaces the installed one when it differs in version, as updating does ("Operations").

Within an operation, the candidates of Resolve(s, R, environment), s being a remote repository source whose location is the id of a content package, are the installed package of the identity of s, rebuilt from the state file, when its version satisfies R; otherwise there are none. No archive is read for such a source, and nothing is read from the network.

## Adoption

*Adopting* content records the content of the workspace that no installed package owns as explicitly installed content packages. The Core SDK delegates unowned content discovery to the host's *AssetHandler.scanUnowned* (*lip-sdk*(3), "Host interfaces") and persists each returned item's archive in *.lip/local* and record in *state.json*. LeviMC hosts adopt these, in this order, each in ordinal order of *<m>* or *<d>*:

. Each directory *mods/<m>/* that has a mod manifest (*lip-package*(7), "Content packages"), and below which no installed package owns a file: the content package of the mod read from that directory, which owns every file below it.
. Each directory *behavior\_packs/<d>/* and *resource\_packs/<d>/* that has a *manifest.json* that is a pack ("Bedrock content"), and below which no installed package owns a file: the content package of the pack read from that directory, which owns every file below it and below each other such directory of the same pack id, those of *behavior\_packs* first.
. Each directory *worlds/<d>/* that has a file *level.dat*: the content package of the world read from that directory, which owns no file.

A directory that holds a file of the server (*lip-package*(7), "The server"), such as a pack that the server ships, is not adopted either. Content of which no content package can be read, and content whose content package has the identity of an installed package or of a package adopted before it, is left alone: it is not adopted. Each package adopted is recorded in the state file as explicitly installed, with the package file of its archive and with the source of *.lip/local/<h>* ("Content packages"), to which its archive is written.

Adopting changes no file of the workspace, and writes nothing but *.lip/local* and the state file. Content adopted is owned by a package, or, for a world, has the identity of an installed package, so adopting again adopts nothing more. A dry run adopts nothing.

## Atomicity

An operation succeeds or fails as a whole.

. *Early failures change nothing.* When an operation fails for a reason that does not depend on changing the workspace ("Valid states", an archive or asset that cannot be obtained, a missing *src* of a member of *place* or of an embedded asset, an asset that is not Bedrock content as "Bedrock content" requires, a file owned by another package, a mod name that cannot be read, a *mods* that is a link, a system dependency that cannot be installed), no hook command of it runs, no change is made, and the state file does not change. Each step is checked against the workspace as the steps before it leave it.
. *Later failures are undone.* When a step fails while the workspace is being changed (a file cannot be written or deleted, a hook command fails, the operation is cancelled), every change the operation made is undone (*journal*(5), "Recovery"). The state file does not change.
. *Hook commands are not undone.* Hook commands that already ran are neither run again nor reversed. They should be safe to run again, and should not assume that the files of the operation stay in place.
. The paths that uninstallation steps 2 and 3 delete are those that match when the step is carried out, including paths that hook commands of the operation created.
. *Interruption.* When an operation is interrupted while changing the workspace, the next operation on the workspace first recovers it (*journal*(5), "Recovery").
. *The game is not undone.* A game that the operation installed stays when it fails ("The game").

## The .lip directory

*.lip* holds:

[[ *Entry*
:[ *Is*
|  *state.json*
:  The state file (*state.json*(5)).
|  *state.json.tmp*
:  The state file being written ("Carrying out an operation").
|  *lock*
:  The file of the workspace lock ("Workspace lock").
|  *server.lock*
:  The file of the server lock ("Server lock").
|  *journal*
:  The journal (*journal*(5)).
|  *logs*
:  The directory of failure reports (*lip*(1), EXIT STATUS).
|  *wine*
:  The Wine prefix that "Running programs" names.
|  *config.toml*
:  The workspace configuration (*config.toml*(5)).
|  *overrides*
:  Saved copies of files overridden by installed packages ("Installing and uninstalling"); files no longer referenced by the state file are removed when an operation completes.
|  *local*
:  The archives of content packages ("Content packages").

On Windows *.lip* should have the hidden attribute. Its other entries are not defined here, and an implementation must not read meaning into them.

Creating *.lip* and *.lip/lock* is not a change, and an operation that fails early ("Atomicity", rule 1) may leave them. Creating *.lip* and *.lip/server.lock* is not a change either, and is not part of an operation.

Creating *.lip/local* and writing or deleting below it is not a change, and is part of the operation that does it ("Content packages").

Creating *.lip/logs* and writing or deleting below it is not a change, and any process may do so at any time. Neither is anything that Wine does below *.lip/wine*.

Creating *.lip* and writing *.lip/config.toml* (*config.toml*(5)) is not a change, is not part of an operation, and does not take the workspace lock.

## Workspace lock

The *workspace lock* is held on *.lip/lock*. To take it, a process creates *.lip* and the empty file *.lip/lock* when they do not exist, opens *.lip/lock*, and keeps it open with a share mode of 0 (CreateFileW <https://learn.microsoft.com/windows/win32/api/fileapi/nf-fileapi-createfilew>) on Windows, or takes an exclusive *flock* lock (*LOCK\_EX*, *flock*(2) <https://man7.org/linux/man-pages/man2/flock.2.html>) on it elsewhere. When this fails because another process has the file open with a share mode of 0 or holds a *flock* lock on it, another process holds the workspace lock. Closing the file releases the lock.

*.lip/lock* must not be deleted, renamed or replaced while the workspace lock is held. Its content is not defined here.

A process that only reads the state file need not take the workspace lock.

## Server lock

The *server lock* is held on *.lip/server.lock* by the process that runs the server of the workspace (*lip-run*(1)), so that at most one server of the workspace runs. It is taken, held and released as the workspace lock is ("Workspace lock"), on *.lip/server.lock* instead of *.lip/lock*; *.lip/server.lock* must not be deleted, renamed or replaced while the server lock is held, and its content is not defined here.

The server lock and the workspace lock are independent: holding one neither takes nor waits for the other, and an operation does not take the server lock.

## Carrying out an operation

An operation does, in order:

. Take the workspace lock. When another process holds it, it is a failure, except for an engine with *concurrent* (*lip-sdk*(3), "Concurrent operations"), which fetches beforehand and waits for the lock.
. When *.lip/journal* exists, recover (*journal*(5), "Recovery").
. Read the state file, adopt content ("Adoption"), and decide what the operation does ("Valid states", "The game", "Installing and uninstalling", "Operations"), which hook commands it runs ("Confirming hook commands"), and, when it changes the game, whether the host agrees ("The game"). A failure here is an early failure ("Atomicity", rule 1).
. When the operation runs a hook command and the host is *lip* and the platform of its environment is a Windows platform, prepare the system ("System dependencies"). A failure here is an early failure ("Atomicity", rule 1).
. When the operation changes the game, install the new game with the game provider of the host, and write the state file with it, through *.lip/state.json.tmp* ("The game"). A failure here fails the operation, and no package changes.
. When the operation makes no change and runs no hook command, write the new state file to *.lip/state.json.tmp*, rename it to *.lip/state.json*, and go to step 12.
. Create *.lip/journal* with a *"Begin"* record. A journal that already exists is never overwritten.
. Make the changes and run the hook commands ("Environment and layout", "Installing and uninstalling"), then run *AssetHandler.finalizeAssets* (e.g. activating packs for Bedrock hosts, "Bedrock content"), each change after its record. When a step fails or the operation is cancelled, undo the operation (*journal*(5), "Recovery") and fail.
. Write the new state file to *.lip/state.json.tmp*.
. Append a *"Commit"* record to the journal, and flush it to the operating system.
. Rename *.lip/state.json.tmp* to *.lip/state.json*, then complete the operation (*journal*(5), "Recovery").
. Release the workspace lock.

When step 11 fails to rename the file, the implementation replaces the journal by one without the *"Commit"* record before it undoes the operation.

# SEE ALSO

*lip*(1), *lip-setup*(1), *lip-install*(1), *lip-uninstall*(1), *lip-update*(1), *lip-run*(1), *lip-sdk*(3), *state.json*(5), *journal*(5), *lip-modorder*(5), *lip-package*(7), *lip-userspace*(7), *lip-catalog*(7)
