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
- *hook command*: A string of *hooks*, run by the shell of the platform of the environment: *cmd* for a Windows platform, *sh* for any other ("Running programs"). A non-zero exit code is a failure. Running a member of *hooks* runs its hook commands in order.

## Environment and layout

Each operation has one environment: it resolves sources for it ("Valid states"), and the state file it writes records it (*state.json*(5)). How an operation gets its environment is not defined here.

*.lip* at the workspace root is the directory of "The .lip directory".

LeviMC hosts (*lip* and the launchers) keep mod directories below *mods*, the directory that LeviLamina loads, and protect it with *EngineOptions.protectedDirs* (*lip-sdk*(3), "engine"). A *mods* that is a link is a failure for them. An SDK knows no such directory itself.

When the platform of the environment is a Windows platform and *lip* does not run on Windows, the paths of the workspace are *case-insensitive*, as they are to the programs that Wine runs ("Running programs"):

- wherever this page compares a path in the workspace with another path, or matches it against a glob of *preserve* or *purge*, *A*–*Z* equal *a*–*z*;
- a file is written in place of the existing file, and below the existing directories, that its path names so, not beside them; and
- when a path names more than one existing file or directory so, it is a failure.

## Workspaces of the client

LeviLauncher and LeviLauncher for Android, the *launchers*, manage workspaces whose side is *"client"*: their *instances*, each running the client of the game, which the launcher provides (*lip-package*(7), "The client game"). This page applies to them, except as this section says.

An operation of a launcher has the side *"client"* and the platform that the state file records, or, without a state file, the one that the launcher gives the instance. It fails before it changes anything when the state file records another side. A side that is not given, such as that of a link without *side* (*lip-uri*(7), "Reading a link"), is *"client"* for a launcher and *"server"* for *lip*. Where a launcher writes the files of assets of the types *"mcpack"*, *"mcaddon"* and *"mcworld"*, and in which worlds it activates packs ("Bedrock content"), is not defined here.

A launcher writes the load order of the mods of an instance as *lip-modorder*(5) defines.

*Role variants*

A package X read from a *tooth.json* has its build for the client in the variant *client*, or *client\_<y>* beside *<y>*, a *role variant* (*lip-compatibility*(7), "tooth.json"); a release of X read from a package file has it in an entry of *""*, or of *<y>*. LeviLauncher, in an instance, reads dependencies on the former as below; any other program, and LeviLauncher in a workspace of the server, reads every dependency as it is written:

. A dependency on *X#client*, or *X#client\_<y>*, of a package read from a *tooth.json*, installed or a candidate, names, among the releases of X read from a package file, the candidates of *X*, or *X#<y>*, for the same range; among the releases read from a *tooth.json*, the candidates of the role variant itself. A candidate so named has the identity, and the source, *X*, or *X#<y>*. A dependency written in a package file, and a request, are read as they are written.
. A package of a role variant of X read from a *tooth.json*, and a package of X, or *X#<y>*, read from a package file, are two builds of one package: an operation installs no state that has both, unless both were installed before it.
. When the candidate of a request is one of these two builds and the other is installed, the operation replaces the installed one: it is no longer explicitly installed, and is uninstalled unless another package needs it. A role variant of X read from a package file is never replaced so.
. Whether an installed package was read from a *tooth.json* is told by its *manifest* (*state.json*(5), "The origin of a package file"), and otherwise by its archive. A package whose origin cannot be told is read as it is written.

## Running programs

A *program* is a command line that the host runs in a workspace: a hook command, or the server (*lip-run*(1)). This section and "System dependencies" bind *lip* as a host; how a launcher runs a hook command is not defined here.

A program runs with the workspace as working directory and with the environment variables of *lip*. A program that cannot be started is a failure. Its *exit code* is the status that it exits with, or 128 + n when signal n ends it.

When the platform of the environment is a Windows platform and *lip* does not run on Windows, the program runs in the Wine <https://www.winehq.org/> of *lip* ("System dependencies"), never in another one, without a display. A hook command that contains *"* should not be run so. *lip* sets these variables for it:

[[ *Variable*
:[ *Value*
|  *WINEPREFIX*
:  When it is unset or empty for *lip*: the absolute path of *.lip/wine*.
|  *WINEDEBUG*
:  When it is unset for *lip*: *-all*.
|  *WINEDLLOVERRIDES*
:  When it is unset for *lip*: a value that keeps programs from waiting for a window.

## System dependencies

The *system dependencies* are what the programs of a Windows platform need besides the workspace. *lip* provides them; the SDKs have none.

- *Wine of lip*: When *lip* does not run on Windows, a build of Wine installed in the data directory (*lip-userspace*(7), "Data directory") and shared by every workspace. Linux on x64 and macOS have one; on arm64, macOS needs Rosetta 2 <https://support.apple.com/102527> for it.
- *Visual C++ runtime*: When *lip* runs on Windows, the Microsoft Visual C++ 2015–2022 runtime for x64, unless the system has it. *lip* installs it in the data directory for its programs alone, without administrator rights.

*Preparing* the system installs those that are missing. It is a failure when the system has no Wine of *lip*, when a library that Wine needs is missing from Linux (the message names it), when a download fails, or when its content is not the one that the version of *lip* expects; nothing is then installed. *lip* prepares the system in an operation that runs a hook command, before it changes the workspace, and before *lip run* starts the server. What it installs is not a change, and is not uninstalled.

*Installing Rosetta 2* accepts its license, so *lip* first asks the user on the terminal, unless the user gave *--accept-rosetta-license*. It is a failure when the user does not answer yes, when standard input or standard error is not a terminal, or when the installation fails; the message names the command by which the user installs Rosetta 2 themselves. The answer is not recorded.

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

P is then the candidate, and the operation does not read its source to decide so. When an operation chooses a game (a setup or a game request), P satisfies a dependency locally only when that game satisfies the game dependencies of P. When no installed package satisfies a dependency locally, or keeping P leads to no valid S, the dependency is resolved from its source. *tests/sdk/conformance/engine/uninstall.json* holds cases.

## The game

The host provides the game (*lip-package*(7), "The game"); it is not a package. A *game request* is a request whose source is a remote repository at *github.com/LiteLDev/minecraft* or *github.com/LiteLDev/bds*. Its build hint is the variant of the source; one that a game dependency may not have (*lip-package*(7), "Dependency kinds") fails the operation before anything changes. Its range is one that only the version of its ref satisfies, or the range of the request without a ref.

An operation *keeps the game* when the game of the workspace satisfies every game dependency of the packages it would install or keep, and every game request. Otherwise it needs the *new game*, chosen from the builds of the side of the environment (*lip-sdk*(3), "Game versions") and, for the side *"server"*, of the one build hint that these dependencies and requests must all select: the build of the highest game version that satisfies them all, by SemVer <https://semver.org/spec/v2.0.0.html> precedence, versions of builds that are not previews first; of several builds of one version, the first listed.

Only an operation that installs or updates packages changes the game, and only when the host agrees (*lip-sdk*(3), "Host interfaces", *Confirmer.confirmGame*). When no build satisfies them all, or the host does not agree, the operation fails with *ERR\_PKG\_GAME\_VERSION\_UNSUPPORTED* before anything changes. *lip* agrees only in a setup, when the user accepts the license (*lip-setup*(1), "The license"), or without asking in the setup of *lip update* (*lip-update*(1), "Updating a pack"). When a launcher agrees is not defined here.

No operation uninstalls the game, its files or its record in the state file. An uninstall (*lip-uninstall*(1)) neither reads the builds list nor changes the game, and does not fail because the game does not satisfy a game dependency of a package that it keeps.

The new game is installed before the workspace changes, and is not part of the transaction ("Atomicity"): when installing it fails, no package changes; when the operation fails afterwards, the new game stays, and the state file records it with the packages as before the operation.

A dry run installs no game and asks the host nothing about it: it names the game that it would install.

## Installing and uninstalling

A package *owns* every file it writes to the workspace by the steps below. The keys named are those of its entry (*lip.toml*(5)).

*Installing* a package P is, in order:

. Run *hooks.pre\_install*.
. Write the files of each asset of the entry, in order. The archive of an asset is the archive of P for *"self"*, and for an embedded asset (*lip.toml*(5)) the file *src* of the archive of P, which must be a ZIP archive; either is a failure when the source of P is a local package file (*lip-package*(7), "Local paths"). The archive of any other asset is the ZIP archive downloaded over HTTPS from the first of its *urls* that can be obtained; when none can, it is a failure.
	- *"self"* and *"zip"* (built into the Core SDK): every member of *place* is carried out, in order, its *src* a path in the archive of the asset:
		- File form: the file *src* is written to *dest*; without that file, it is a failure.
		- Directory form: every file below the directory *src* is written into *dest*, at its path relative to *src*; without a file below *src*, it is a failure.
		- Glob form: every file whose path matches the glob *src* is written into *dest*, at its path relative to the leading segments of *src* containing none of *\**, *?* and *[*. A glob matching no file writes nothing.
		- The package file of P is never written.
	- Any other asset type, including *"mcmod"*, *"mcpack"*, *"mcaddon"* and *"mcworld"*: the host writes it (*lip-sdk*(3), "Host interfaces", *AssetHandler*). A type that the host does not handle fails the operation early with *ERR\_PKG\_UNSUPPORTED\_ASSET*. For LeviMC hosts:
		- *"mcmod"*: every file of the archive of the asset is written into the mod directory of the asset, at its path in the archive, owned by P.
		- *"mcpack"*, *"mcaddon"* and *"mcworld"*: the files that "Bedrock content" names are written.

	When two members of *place* or two assets write the same path, the later one wins.
. Run *hooks.post\_install*.

When a file is written to the workspace:

- When it is *.lip* or below it, it is a failure.
- When it is a file of the server (*lip-package*(7), "The server"), it is no longer one, and is written as a file that no package owns.
- When it is owned by another installed package O:
	- When P depends on O (directly or through other installed packages) and O does not depend on P, P *overrides* that file of O, even if its path matches a glob of *preserve* of P: P becomes the owner of the file, and the file of O, its executable bit included, is kept to be restored.
	- Otherwise it is a failure.
- When *lip* runs on Windows or the platform of the environment is a Windows platform, and a segment of its path other than *.* contains *:* or ends in *.* or a space, it is a failure.
- When it is not an override, exists, and matches a glob of the *preserve* of P, the existing file is kept.
- Otherwise it is written, replacing an existing one.

The globs of *preserve* and *purge* are matched against paths relative to the workspace.

A file of an *"mcworld"* asset is not owned by P ("Bedrock content").

*Uninstalling* a package P is, in order:

. Run *hooks.pre\_uninstall*.
. For each file owned by P that matches no glob of its *preserve*:
	- When P overrode that file of another package O, restore the file of O, and return its ownership to O.
	- Otherwise delete the file.
. Delete each path that matches a glob of its *purge* and is not owned by another package; a directory is deleted with everything below it. *.lip*, everything below it, and each directory of *EngineOptions.protectedDirs* never match, and a path below a protected directory does not match only because that directory does.
. Run *hooks.post\_uninstall*.

Each directory that steps 2 and 3 left empty, except those of *EngineOptions.protectedDirs*, is deleted when the operation completes, if it is empty then.

What an operation installs, and the failure it reports, do not depend on the order in which its assets arrive.

*Updating* a package uninstalls the old package, then installs the new one. When an operation replaces a package O that another kept package P overrides, P is also uninstalled before O and installed again after O, so that P overrides the files of the new O. When an operation uninstalls O without replacing it, P keeps those files and no longer overrides O; when O itself overrode such a file of another package Q that stays, P then overrides that file of Q.

## Confirming hook commands

The hook commands of a package run only when the user lets them. An operation *may run hooks* unless the command was given *--no-hooks*, or *run\_hooks* (*config.toml*(5), "User configuration") is *false*. When it may not, it runs no hook command: installing and uninstalling skip their steps "Run *hooks.…*", and nothing else changes.

When an operation may run hooks, a package that it installs or uninstalls, and that has hook commands to run for it, *needs a confirmation* unless the user already let the same hook commands of the installed package of the same identity run: so the first time that it is installed with hook commands, and each time that its hook commands change.

When packages need a confirmation, *lip* writes, as messages, each of them with the hook commands of its *hooks*, and asks the user on the terminal whether to run them, once for all of them:

- When the command was given *-y* or *--yes*, or when standard input or standard error is not a terminal, *lip* does not ask, and the answer is yes: such a command follows *run\_hooks*, which is then *true*.
- In the interface (*lip-tui*(1), "Commands"), applying the plan of an operation whose dry run named these hook commands is the answer yes.
- When the user answers yes, the hook commands run.
- Otherwise, the operation runs no hook command of the packages that needed a confirmation, and goes on; the hook commands of other packages run.

*lip* asks before it changes anything. A dry run asks nothing: it names the hook commands that it would ask about.

The answer yes is remembered for each package that the operation installs (*state.json*(5), *hooks\_confirmed*).

## Bedrock content

This section binds hosts that handle *"mcpack"*, *"mcaddon"* and *"mcworld"* assets, *lip* and the launchers; the SDKs handle none of them (*lip-sdk*(3), "Host interfaces").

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
- *"mcworld"*: the *world* is the directory of the archive, among those that have a file *level.dat*, with the fewest segments; of several, the first in ordinal order of their paths. Without one, it is a failure. Its *world name* is the first line of its *levelname.txt*, without leading and trailing white space, with each character that is */*, *\\*, *:*, *\**, *?*, *"*, *<*, *>*, *|* or a control character replaced by *\_*, and without trailing *.* and spaces; when that is empty or the file is missing, the last segment of the path of the first of *urls*, or of *src* for an embedded asset, without its extension; when that is empty too, *world*. Its *world directory* is *worlds/<world name>/*. When the world directory exists in the workspace, nothing is written. Otherwise every file below the world is written into the world directory, at its path relative to the world. No package owns these files, uninstalling never deletes them, and writing one is not a failure because another package owns it.

The *packs of a package* P are, when its entry has an asset of the type *"mcpack"* or *"mcaddon"*, the pack ids *x* for which P owns *behavior\_packs/x/manifest.json* (its behavior packs) or *resource\_packs/x/manifest.json* (its resource packs).

*Activating packs* makes the packs that an operation installs active in worlds of the workspace, once, after every package has been uninstalled and installed:

. The *target worlds* are the world directory *worlds/<level name>/*, where the level name is the value of the property *level-name* of the file *server.properties* at the workspace root, without leading and trailing white space, or *Bedrock level* when that file, that property or its value is missing or empty; together with the world directory of each *"mcworld"* asset of each package the operation installs.
. For each target world and each of *world\_behavior\_packs.json* (behavior packs) and *world\_resource\_packs.json* (resource packs) in it, the *pack list* is the JSON array that file holds, read as *manifest.json* is, or an empty array when the file is missing. A file that is not a JSON array is a failure.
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

An uninstall (*lip-uninstall*(1)) without *noDependencies* keeps the remaining explicitly installed packages and every installed package that they need, directly or through other kept packages, by the dependencies that the state file records, and uninstalls every other package. Such a dependency (k, R) is satisfied by the installed package whose identity is that of k (or of the role variant that k names), whatever its source, when its version satisfies R. When every dependency so reached is satisfied, the uninstall reads no source, other than as "Role variants" requires, and the kept packages stay recorded as they were and in their order, except that a named package that stays is no longer explicitly installed. Only when a dependency so reached has no such package does the uninstall resolve the kept packages as "Valid states" defines.

Installing a package again from the state file installs it with the package file the state file records: for a remote repository, from the commit it records; otherwise from the archive its source names now.

## Content packages

The workspace keeps a copy of the archive of each installed content package (*lip-package*(7), "Content packages") at *.lip/local/<h>*, *<h>* being its SHA-256 in lowercase hexadecimal, and the state file records that copy as the source of the package. A copy that the state file no longer records is deleted. A dry run writes none.

A request of *lip install* (*lip-install*(1)) whose first candidate is a content package that is already explicitly installed does not fail: the package obtained replaces the installed one when it differs in version, as updating does ("Operations").

A dependency on the id of a content package is satisfied only by the installed package of that identity, when its version satisfies the range; nothing is read from the network for it.

## Adoption

*Adopting* records the content of the workspace that no installed package owns as explicitly installed content packages. The host finds it (*lip-sdk*(3), "Host interfaces", *AssetHandler.scanUnowned*). LeviMC hosts adopt these, in this order, each in ordinal order of *<m>* or *<d>*:

. Each directory *mods/<m>/* that has a mod manifest (*lip-package*(7), "Content packages"), and below which no installed package owns a file: the content package of the mod read from that directory, which owns every file below it.
. Each directory *behavior\_packs/<d>/* and *resource\_packs/<d>/* that has a *manifest.json* that is a pack ("Bedrock content"), and below which no installed package owns a file: the content package of the pack read from that directory, which owns every file below it and below each other such directory of the same pack id, those of *behavior\_packs* first.
. Each directory *worlds/<d>/* that has a file *level.dat*: the content package of the world read from that directory, which owns no file.

A directory that holds a file of the server (*lip-package*(7), "The server"), such as a pack that the server ships, is not adopted. Neither is content of which no content package can be read, or whose content package has the identity of an installed package or of a package adopted before it.

Adopting changes no file outside *.lip*, and adopting again adopts nothing more. Every operation other than a dry run adopts before it decides what it does.

## Atomicity

An operation succeeds or fails as a whole.

. *Early failures change nothing.* When an operation fails for a reason that does not depend on changing the workspace, such as a set that is not valid, an asset that cannot be obtained or read, a file that another package owns, or a system dependency that cannot be installed, no hook command of it runs, no change is made, and the state file does not change. Each step is checked against the workspace as the steps before it leave it.
. *Later failures are undone.* When a step fails while the workspace is being changed (a file cannot be written or deleted, a hook command fails, the operation is cancelled), every change the operation made is undone. The state file does not change.
. *Hook commands are not undone.* Hook commands that already ran are neither run again nor reversed. They should be safe to run again, and should not assume that the files of the operation stay in place.
. The paths that uninstallation steps 2 and 3 delete are those that match when the step is carried out, including paths that hook commands of the operation created.
. *Interruption.* When an operation is interrupted, at any point, the next operation on the workspace, by *lip* or any SDK, first *recovers* it: it completes the operation when the operation had committed, and undoes it otherwise. When recovering fails, that next operation fails, and the one after it tries again.
. *The game is not undone.* A game that the operation installed stays when it fails ("The game").

The state file is replaced as a whole: a process that reads it, at any time, reads it as it was before an operation or as it is after it.

## The .lip directory

*.lip* holds what *lip* and the SDKs keep in a workspace. These entries are for others to read:

[[ *Entry*
:[ *Is*
|  *state.json*
:  The state file (*state.json*(5)).
|  *config.toml*
:  The workspace configuration (*config.toml*(5)).
|  *journal*
:  Exists while an operation changes the workspace, and after one was interrupted ("Atomicity", rule 5).
|  *logs*
:  The directory of failure reports (*lip*(1), EXIT STATUS).

Every other entry, and the content of *journal*, is not defined here: another program must not read meaning into it, and must not change it. On Windows *.lip* should have the hidden attribute.

What *lip* and the SDKs write below *.lip* is not a change. An operation that fails early may leave *.lip* behind.

## Workspace lock

At most one operation, of any process and of any program or SDK that this protocol governs, changes a workspace at a time: it holds the *workspace lock*, *.lip/lock*. The lock ends when the operation ends, or when its process does, also by a crash. Reading the state file, writing *.lip/config.toml* and a dry run do not need it.

*.lip/lock* must not be deleted, renamed or replaced while the lock is held.

## Server lock

At most one server of a workspace runs at a time: the process that runs it (*lip-run*(1)) holds the *server lock*, *.lip/server.lock*, as an operation holds the workspace lock. The two locks are independent, and an operation does not take the server lock.

## Carrying out an operation

An operation, as its host and its user observe it, does in order:

. Take the workspace lock. When another operation holds it, it is a failure, except for an engine with *concurrent* (*lip-sdk*(3), "Concurrent operations"), which waits.
. Recover an interrupted operation ("Atomicity", rule 5).
. Decide what it does, from the state file as it is now, ask the host what it has to ask ("The game", "Confirming hook commands"), and prepare the system when it needs to ("System dependencies"). A failure up to here is an early failure ("Atomicity", rule 1).
. Install the new game, when it changes the game ("The game").
. Change the workspace and run the hook commands ("Installing and uninstalling"), then have the host finish the assets that it handles (*AssetHandler.finalizeAssets*).
. Record the result in the state file, and release the workspace lock.

# SEE ALSO

*lip*(1), *lip-setup*(1), *lip-install*(1), *lip-uninstall*(1), *lip-update*(1), *lip-run*(1), *lip-sdk*(3), *state.json*(5), *lip-modorder*(5), *lip-package*(7), *lip-userspace*(7), *lip-catalog*(7)
