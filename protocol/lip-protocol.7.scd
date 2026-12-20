lip-protocol(7)

# NAME

lip-protocol - the lip protocol: its pages, schemas, SDK interfaces and effects

# DESCRIPTION

The lip protocol is the content of the directory *protocol/* of this repository: the manual pages below, the schemas they name (*protocol/schemas/*), the behavioral contracts (*protocol/behavior.md*, *protocol/install.sh/behavior.md*), the interfaces of the SDKs (*protocol/sdk/*) and the effect manifests (*protocol/effects.yaml*, *protocol/install.sh/effects.yaml*). It is normative.

It governs *lip*, the command-line program of this repository, and the lip SDKs for C# (*sdk/csharp*), Go (*sdk/go*) and Java (*sdk/java*), on which LeviLauncher and LeviLauncher for Android are built: every behavior of them that it describes, they have, whichever of them carries it out. The fixtures of *tests/sdk/conformance/* hold cases of it that each of them must pass.

The program that embeds an SDK is its *host*: *lip* for the SDK for C#, and the launchers for the SDKs for Go and Java (*lip-sdk*(3), "Terms"). The SDKs are the generic, game-agnostic core of the package manager protocol that is the same on every system; what depends on the system or on the host application—such as installing and running the game, finding the directories of the user, reading the proxy, the time zone or the locales of the system, running programs, preparing Wine, handling non-built-in asset types (*mcmod*, *mcpack*, *mcaddon*, *mcworld*), resolving third-party package sources (such as CurseForge) and local content packages, browsing the catalogue, editing mod configurations or server files, exporting modpacks and writing mod load order—is done by the host, integrating with the SDK through the interfaces that *lip-sdk*(3), "Host interfaces" defines. A page, or a part of one, that says it binds *lip* as a host binds *lip*, and not the SDKs.

## Interfaces

The interfaces of the protocol are:

[[ *Interface*
:[ *Standard*
:[ *Files*
|  The commands of *lip*, and *install.sh*
:  Manual pages of section 1, in scdoc(5)
:  *protocol/<name>.1.scd*, *protocol/install.sh/install.sh.1.scd*
|  The files that *lip* reads and writes
:  Manual pages of section 5, in scdoc(5), and JSON Schemas
:  *protocol/<name>.5.scd*, *protocol/schemas/\*.schema.toml*, *protocol/schemas/\*.schema.json*
|  Concepts shared by the other pages
:  Manual pages of section 7, in scdoc(5)
:  *protocol/<name>.7.scd*
|  The API of the SDKs, in neutral terms
:  A manual page of section 3, in scdoc(5)
:  *protocol/lip-sdk.3.scd*
|  How each SDK is called
:  Declarations in the language of the SDK, with its doc comments
:  *protocol/sdk/csharp/*, *protocol/sdk/go/*, *protocol/sdk/java/*
|  Behavioral requirements and invariants
:  EARS + RFC 2119 + GIVEN/WHEN/THEN
:  *protocol/behavior.md*, *protocol/install.sh/behavior.md*
|  What *lip* and the SDKs may touch outside themselves
:  The effect manifest of Protocol Coding
:  *protocol/effects.yaml*
|  What *install.sh* may touch outside itself
:  The effect manifest of Protocol Coding
:  *protocol/install.sh/effects.yaml*

*lip-sdk*(3) defines the one API of the three SDKs: its modules, operations, data types, errors, progress records and host interfaces. Every item of *lip-sdk*(3) is declared by all three SDKs, and an SDK declares no public item that *lip-sdk*(3) lacks, other than the forms that its language requires (*lip-sdk*(3), "Spelling"). The declarations of *protocol/sdk/* define the API of each SDK in its language: its public types and members, their names and signatures, spelled from *lip-sdk*(3) as its "Spelling" defines; what calling them does is what the pages define. A public type or member of an SDK that *protocol/sdk/* does not declare is not part of its API.

*protocol/effects.yaml* lists every file, network endpoint, environment variable, program, clock, randomness and output stream that *lip* and the SDKs may use; they use no other. An entry marked *host (lip)* may be used by *lip* only, as a host; an SDK uses only the others, through its host (*lip-sdk*(3), "Effects"). What they do with each is what the pages define. *protocol/install.sh/effects.yaml* does the same for *install.sh*.

## Pages

The pages are written in scdoc(5), and laid out as manual pages (man-pages(7) <https://man7.org/linux/man-pages/man7/man-pages.7.html>): NAME, SYNOPSIS, DESCRIPTION, OPTIONS, EXIT STATUS, ENVIRONMENT, FILES, EXAMPLES and SEE ALSO, in this order. Section 1 pages include all eight standard sections (NAME through EXAMPLES) as required by Protocol Coding.

*name*(N) is the page *name* of section N, the file *protocol/name.N.scd* (or *protocol/install.sh/install.sh.1.scd* for *install.sh*(1)). A heading in quotes, such as "Atomicity", is the section, subsection or bold heading of that name: of the page named with it, or of the same page when none is.

## Requirements

Every statement of a page is a requirement, with two exceptions: "should" states a recommendation, and "may" states a permission.

"Not defined here" means not defined by the page that says it.

## Terms

A term is defined where it appears in bold, and has that meaning in every page that does not say otherwise.

## Synopses

A synopsis is written as a utility synopsis (POSIX Utility Conventions <https://pubs.opengroup.org/onlinepubs/9799919799/basedefs/V1_chap12.html>):

[[ *Notation*
:[ *Meaning*
|  *word*
:  Written as it is.
|  *<name>*
:  A placeholder, replaced by a value.
|  *[x]*
:  *x* is optional.
|  *x | y*
:  Either *x* or *y*.
|  *(x | y)*
:  Groups alternatives.
|  *x...*
:  *x*, one or more times.

The synopsis of a command states which operands and options the command has, and which of them are required.

## Files

A *TOML file* is a TOML <https://toml.io/en/v1.0.0> document in UTF-8, read as the JSON <https://www.rfc-editor.org/info/rfc8259> value it represents: a table is an object, an array is an array, a string is a string, an integer or a float is a number, and a boolean is a boolean. A TOML file holding a date-time, a date or a time, or the float *inf* or *nan*, is invalid. The TOML schemas (*\*.schema.toml*) are JSON Schemas (draft-07) written as TOML files, and constrain that value.

A *JSON file* is a JSON <https://www.rfc-editor.org/info/rfc8259> text in UTF-8, with no two members of the same name in an object. The JSON schemas (*\*.schema.json*) are JSON Schemas (draft-07) written as JSON files, and constrain its value.

A file is *written atomically* by writing its whole content to another file in the same directory, whose name ends in *.tmp*, then renaming that file to its name.

# SEE ALSO

Commands (section 1):

[[ *Page*
:[ *Describes*
|  *lip*(1)
:  Invoking *lip*: arguments, output, exit status, package arguments, workspace operations.
|  *lip-setup*(1)
:  *lip setup*
|  *lip-install*(1)
:  *lip install*
|  *lip-uninstall*(1)
:  *lip uninstall*
|  *lip-update*(1)
:  *lip update*
|  *lip-list*(1)
:  *lip list*
|  *lip-run*(1)
:  *lip run*
|  *lip-cache*(1)
:  *lip cache clean*
|  *lip-config*(1)
:  *lip config get*, *set*, *list* and *delete*
|  *lip-daemon*(1)
:  The daemon that carries out the commands, and *lip daemon status* and *stop*.
|  *lip-pkg*(1)
:  *lip pkg init*, *migrate* and *export*
|  *lip-self-update*(1)
:  *lip self-update*
|  *lip-tui*(1)
:  The interactive interface that *lip* runs without arguments.
|  *install.sh*(1)
:  The script that installs *lip* on Linux and macOS.

Libraries (section 3):

[[ *Page*
:[ *Describes*
|  *lip-sdk*(3)
:  The API of the lip SDKs for C#, Go and Java: modules, operations, data types, errors, progress, and the interfaces of the host.

File formats (section 5):

[[ *Page*
:[ *Describes*
:[ *Schema*
|  *lip.toml*(5)
:  The package file.
:  *lip.schema.toml*
|  *config.toml*(5)
:  The configuration files: of the user, and of a workspace.
:  *config.schema.toml*, *workspace-config.schema.toml*
|  *state.json*(5)
:  The state file of a workspace.
:  *state.schema.json*
|  *journal*(5)
:  The journal of a workspace, and recovery from it.
:[
|  *lip-modorder*(5)
:  The load order of the mods of an instance of a launcher.
:[

Concepts (section 7):

[[ *Page*
:[ *Describes*
|  *lip-protocol*(7)
:  This page: the parts of the protocol and its conventions.
|  *lip-package*(7)
:  Archives, packages, sources, dependency kinds, game versions, the game, and resolution.
|  *lip-workspace*(7)
:  Workspaces, operations on them, and the programs run in them.
|  *lip-userspace*(7)
:  The per-user directories, the cache, the data directory, and the state directory.
|  *lip-uri*(7)
:  The links of the scheme *levimc*, how they are written, and the files, which open the interface to install a package.
|  *lip-catalog*(7)
:  The catalogue of mods of levimc.org: what its clients read, popularity, legacy client variants, compatibility, installing from it, and the versions of the client that levimc.org lists.
|  *lip-compatibility*(7)
:  Reading and migrating the files of formats 1 to 3 and the workspaces of linux-x64, and the packages that *lip* must install.
