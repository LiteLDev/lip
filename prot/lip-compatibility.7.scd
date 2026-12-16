lip-compatibility(7)

# NAME

lip-compatibility - the files of formats 1 to 3, workspaces of linux-x64, and the packages that lip must install

# DESCRIPTION

*lip* reads and migrates the files of formats 1 to 3, written by lip v0.x, and the state files of format 4 that record the platform *"linux-x64"*, as this page defines.

## Packages

*lip* must install the git archive at the highest version tag (*lip-package*(7), "Remote repositories") of each remote repository below, with every variant in every environment that variant applies to, and with its dependencies, by *lip install* in a workspace that has no game (*lip-setup*(1), "Terms"): *github.com/LiteLDev/LeviLamina* alone, and each other one together with *github.com/LiteLDev/LeviLamina*:

- *github.com/LiteLDev/LeviLamina*
- *github.com/LiteLDev/LegacyScriptEngine*
- *github.com/LiteLDev/LeviAntiCheat*

## `tooth.json`

An archive without a package file whose *tooth.json* at its root is a JSON <https://www.rfc-editor.org/info/rfc8259> object with *format\_version* 1, 2 or 3 is a package, read for an environment as the package file that this section derives from that *tooth.json*. Formats 1 and 2 are first read as format 3, as lip v0.37.0 reads them (tooth.json v3 <https://github.com/LiteLDev/lip/blob/v0.37.0/docs/concepts/package_manifest.md>: its package manifest <https://github.com/LiteLDev/lip/blob/v0.37.0/docs/concepts/package_manifest.md> and the JSON Schema <https://github.com/LiteLDev/lip/blob/v0.37.0/schemas/manifest.schema.json> of it).

A format 3 *tooth.json* T is read, for an environment (s, r), as a package file with *format* 4, the *tooth* of T as *id*, the version of the package as *version*, the *info* of T except that its *avatar\_url* becomes *logo* when it starts with *https://* and is dropped otherwise, and, for each label L of the variants of T:

- When s is *"server"* and L is *client*, or *client\_* followed by one or more characters, the result has no variant L: such a label holds the build for the client side, and the label *""*, or the one after *client\_*, the build for the server side.
- Otherwise, let V be the variants of T labeled L whose *platform*, a RID pattern of tooth.json v3 <https://github.com/LiteLDev/lip/blob/v0.37.0/docs/concepts/package_manifest.md>, is *""* or matches r as tooth.json v3 <https://github.com/LiteLDev/lip/blob/v0.37.0/docs/concepts/package_manifest.md> matches it. When V is empty, the result has no variant L.
- Otherwise, the result maps L to one entry with *"side": s*, *"platform": r*, and, from the variants of V merged as tooth.json v3 <https://github.com/LiteLDev/lip/blob/v0.37.0/docs/concepts/package_manifest.md> merges them:
	- *deps*: the *dependencies*, as they are;
	- *assets*: each asset with its *type* and *urls*, and with *place* converted from its *placements* as below. When an asset has the type *tar*, *tgz* or *uncompressed*, the result has no variant L;
	- *preserve*: each pattern P of *preserve\_files*, *\\* replaced by */*, as P when it contains */*, and as *\*\*/* followed by P otherwise;
	- *purge*: each pattern P of *remove\_files*, *\\* replaced by */*, as P, and also as P followed by */* when it does not end with */*;
	- *hooks*, whose *pre\_install* is *pre\_install*, *post\_install* is *install* followed by *post\_install*, *pre\_uninstall* is *pre\_uninstall* followed by *uninstall*, and *post\_uninstall* is *post\_uninstall*.

A placement (*type*, *src*, *dest*) becomes a member of *place* with, after *\\* is replaced by */* and empty and *.* segments are removed from both paths:

[[ *Placement*
:[ *src*
:[ *dest*
|  *type* *dir*
:  *src* followed by */*, unless empty.
:  *dest* followed by */*, unless empty.
|  *type* *file*, *src* containing *\**, *?* or *[*
:  *src*.
:  *dest* followed by */*, unless empty.
|  *type* *file* otherwise
:  *src*.
:  *dest*.

A converted glob or placement that is not valid in a package file (*lip.toml*(5)) is left out.

The version of such a package is the tag version of its git archive, when it has one, and otherwise the *version* of T. Installing such a package never writes its *tooth.json*.

## `tooth_lock.json`

A workspace without a state file whose root holds a *tooth\_lock.json* that is a JSON object with *format\_version* 3 and an array *packages*, each member an object with *manifest* (a *tooth.json* of format 1 to 3), *variant* (a string), *locked* (a boolean) and *files* (an array of strings), has the state file (*state.json*(5)) that this section derives from it, for the environment (s, r) the workspace gets (*lip*(1), "Environment").

That state file has *format* 4, *side* s, *platform* r and, for each member M of *packages* whose *manifest* "tooth.json" reads, for (s, r), with a variant *variant*, in installation order (*lip-workspace*(7), "Operations"), a package with:

[[ *Member*
:[ *Value*
|  *manifest*
:  The *manifest* of M as "tooth.json" reads it, its version being its *version*.
|  *variant*
:  The *variant* of M.
|  *explicit*
:  The *locked* of M.
|  *ref*
:  The *tooth* of the *manifest* of M, followed by *#* and the *variant* of M when that is not *""*.
|  *commit*
:  The commit that the tag *v<version>* of that remote repository points to; when a workspace operation cannot obtain it, it is a failure.
|  *files*
:  Each member of *files* of M that names a path below the workspace, relative to the workspace when not absolute, as that path relative to the workspace, */*-separated.

A workspace operation writes it as its state file (*lip-workspace*(7), "Carrying out an operation"), then deletes *tooth\_lock.json*.

## Packages of the server

Earlier versions of *lip* installed the server as a package of *github.com/LiteLDev/bds*. Wherever a program reads a state file (*state.json*(5)), each member P of its *packages* whose *ref* is a remote repository source (*lip-package*(7), "Sources") of the location *github.com/LiteLDev/bds*, compared ASCII case-insensitively, is not a package: the state file is read without P, and with the *game* that P stands for, unless it records one:

[[ *Member of game*
:[ *Value*
|  *build*
:  B, when the first of the *urls* of the first asset of the entry of the *manifest* of P for the variant of P ends with */bedrock-server-B.zip*, B a build (*lip-package*(7), "Game versions"); otherwise the *version* of the *manifest* of P.
|  *build\_hint*
:  *"linux"* when the variant of P is *"linux"*, and *"windows"* otherwise.

*lip* reads the *files* of P, other than those that another package owns, as the files of the server (*lip-package*(7), "The server"). A workspace operation writes the state file so read. A state file that records two such packages cannot be read, and a command that reads it fails.

## Workspaces of linux-x64

Earlier versions of *lip* installed packages for other platforms than *"win-x64"*. A state file (*state.json*(5)) whose *platform* is *"linux-x64"* is read, wherever *lip* reads a state file, as the state file with the *platform* *"win-x64"* in which each package P whose *ref* is a remote repository source of the location *github.com/LiteLDev/bds*, compared ASCII case-insensitively, without a variant, has the variant *"linux"*: it is read as "Packages of the server" reads a package of that variant, the game that it stands for having the build hint *"linux"*, and the *build* that the entry of its *variants[""]* whose *side* is *"server"* and whose *platform* is *"linux-x64"* gives as that section defines.

When such a state file records any other package, or such a package P whose *variants[""]* has no such entry, it cannot be read so: a command that reads it fails when it reads it, with a message that names the package and says that *lip* installs packages for *"win-x64"* only.

## `liprc.json`

When the config directory has no *config.toml* and has a *liprc.json* that is a JSON object whose *format\_version*, when present, is 3, the user configuration (*config.toml*(5)) is read from it: *github\_proxy* takes the value of its *github\_proxy* when that is a string. Before *lip* reads the configuration, it writes this configuration atomically as *config.toml*, then deletes *liprc.json*; a dry run (*lip*(1), "Dry run") reads the configuration from *liprc.json* the same way, but writes no *config.toml* and keeps *liprc.json*.

## `lip pkg migrate`

*lip pkg migrate* (*lip-pkg*(1)) writes atomically, as *lip.toml* in the current directory, a package file migrated from the *tooth.json* there, then deletes *tooth.json*. When *lip.toml* exists, or *tooth.json* is missing or is not one that "tooth.json" reads, the command fails and changes nothing.

The mapping is not defined here; it should agree with "tooth.json" for every environment, except for what *github.com/LiteLDev/LeviLamina* changed at version 26.60.8, the first with a package file, which has no variant *"client"* and has an entry for each side in its variant *""*:

- A dependency on *github.com/LiteLDev/LeviLamina#client*, or *#client\_<y>*, the package id compared ASCII case-insensitively, whose range admits a version of at least 26.60.8 becomes one on *github.com/LiteLDev/LeviLamina*, or *#<y>*, whose range admits exactly the versions of at least 26.60.8 that the original admits, unless the entry also depends on that. A dependency whose range admits no such version is kept.
- Then an entry for the client side of the variant *client*, or *client\_<y>*, with a dependency that became one on *github.com/LiteLDev/LeviLamina*, or *#<y>* with the same *<y>*, belongs to the variant *""*, or *<y>*, instead, unless that variant already has an entry for the client side and the same platform.

- A dependency on *github.com/LiteLDev/bds* without a variant, or with the variant *windows*, written in any form that "Dependency kinds" (*lip-package*(7)) reads as such, becomes one on *github.com/LiteLDev/minecraft* with the same range; one on *github.com/LiteLDev/bds#linux* is written so. So the game dependencies of the result are written as *lip.toml*(5) says.

*lip* tells the user about each such change.

A string of the result that is derived from a string of *tooth.json* holding a template (as tooth.json v3 <https://github.com/LiteLDev/lip/blob/v0.37.0/docs/concepts/package_manifest.md> renders it) should be written as a template (*lip.toml*(5), "Templates") that keeps it, with the variable *tooth*, or *path* in formats 1 and 2, renamed to *id*, when that template renders to the same string; any other string is written so that it renders to itself. When a value the output needs is missing or invalid, *lip* asks the user for it on the terminal until the answer is valid. When standard input or standard error is not a terminal, the command fails instead, naming the value it would ask for, and changes nothing.

# SEE ALSO

*lip-pkg*(1), *lip.toml*(5), *state.json*(5), *config.toml*(5), *lip-package*(7)
