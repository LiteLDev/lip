lip-package(7)

# NAME

lip-package - archives, packages, sources and resolution

# DESCRIPTION

## Terms

- *ASCII case-insensitive*: Two strings are equal ASCII case-insensitively when equal after *A*–*Z* is replaced by *a*–*z* in both.
- *archive*: A tree of regular files and directories, each named by its path from the root; one of:
	- *ZIP archive*: a file in the ZIP format (APPNOTE <https://pkware.cachefly.net/webdocs/casestudies/APPNOTE.TXT>), by content, whatever its name. Each entry must be a regular file or directory; entry paths are decoded as UTF-8, must be */*-separated, and must not be empty, start with */*, or contain a *..* segment or *\\*.
	- *directory archive*: a directory, taken as the archive of its contents. The name of each file and directory below it must not contain *\\*.
	- *git archive*: the tree of a git commit (Git objects <https://git-scm.com/book/en/v2/Git-Internals-Git-Objects>), with only its regular files (modes *100644* and *100755*) and trees. The name of each entry of each of its trees must not be empty, *.* or *..*, or contain */* or *\\*.
- *package file*: The TOML file *lip.toml* at the root of an archive, read with its templates rendered (*lip.toml*(5)).
- *package*: An archive whose package file is valid (*lip.toml*(5)), or one that *lip-compatibility*(7), "tooth.json" reads as such, or one that "CurseForge" defines.
- *package id*: The *id* of a package: a string that "Package ids" accepts, compared ASCII case-insensitively.
- *version*: A SemVer <https://semver.org/spec/v2.0.0.html> version, without a leading *v*.
- *version of a package*: The *version* of its package file.
- *range*: A string that *SemVersionRange.Parse* <https://github.com/WalkerCodeRanger/semver/tree/v3.0.0> of Semver for .NET 3.0.0 accepts with its default options, with the matching semantics of that range. A version satisfies a range that matches it.
- *variant*: *""*, or a string matching *^[a-z0-9\_]+(/[a-z0-9\_]+)?$*.
- *side*: *"server"* or *"client"*.
- *platform*: A .NET runtime identifier (RID <https://learn.microsoft.com/dotnet/core/rid-catalog>).
- *environment*: A pair (side, platform) for which packages are resolved.
- *host*: The program that carries out the operations on a workspace with an SDK, and provides its game (*lip-sdk*(3), "Host interfaces"): *lip* for a workspace of the server, a launcher for an instance (*lip-workspace*(7), "Workspaces of the client").

## Package ids

A string P is a *package id* when all of these hold:

. P is not empty, does not start with *-* or end with */*, and does not contain *//*.
. Each *element* of P, a part of P between two */* or at either end, is valid:
	- it consists only of the ASCII letters, the digits and the characters *-*, *.*, *\_* and *~*;
	- it does not start or end with *.*, and is not made only of dots;
	- its *stem*, the part of it before its first *.* (all of it without one), is not, ASCII case-insensitively, one of *CON*, *PRN*, *AUX*, *NUL*, *COM1* to *COM9* and *LPT1* to *LPT9*;
	- when its stem contains *~* not as its last character, the characters after the last *~* of the stem are not all digits.
. The first element of P contains *.*, does not start with *-*, and consists only of *a*–*z*, the digits and the characters *-* and *.*.
. When P starts with *gopkg.in/*, it ends with *.v* followed by one or more digits N, optionally followed by *-unstable*, where N is *0* or does not start with *0*.
. Otherwise, when P ends with */v* followed by a string D of one or more characters each a digit or *.*, D contains no *.*, does not start with *0*, and is not *1*.

These are the rules that CheckPath of golang.org/x/mod 0.37.0 <https://pkg.go.dev/golang.org/x/mod@v0.37.0/module#CheckPath> applies to a module path; a later change of that function does not change them.

## Sources

A *source* is a string naming packages, in one of four forms:

[[ *Form*
:[ *Syntax*
:[ *Names*
|  Remote repository
:  *<repo>[#<variant>][@<ref>]*
:  A git repository; a git archive per selected commit
|  URL
:  *<url>[#<variant>]*
:  A ZIP archive downloaded over HTTPS
|  Local file
:  *<local-path>[#<variant>]*
:  A ZIP archive, the archive of a package file, or the archive of a content package, on the local file system
|  Local directory
:  *<local-path>[#<variant>]*
:  A directory archive, or the archive of a content package, on the local file system

[[ *Placeholder*
:[ *Value*
|  *<repo>*
:  A package id; see "Remote repositories".
|  *<url>*
:  *https://* followed by the rest of an absolute URI (RFC 3986 <https://www.rfc-editor.org/info/rfc3986>).
|  *<local-path>*
:  A path on the local file system; its syntax is not defined here.
|  *<variant>*
:  A variant other than *""*.
|  *<ref>*
:  *<version>*, *branch:<name>*, *tag:<name>* or *rev:<commit>*.
|  *<version>*
:  A version.
|  *<name>*
:  A git ref name; see "Remote repositories".
|  *<commit>*
:  40 hexadecimal digits.

The *location* of a source is the part before its *#* (and before its *@*, for a remote repository). By the first match: a location starting with *https://* is a URL; one that is a local path is a local file or local directory, by what it names; any other is a remote repository.

The *variant of the source* is the part after the *#*, or *""* without *#*; a *#* followed by nothing is invalid. A remote repository is split first at its first *@*, then the part before it at its first *#*. A URL is split at its first *#*; a local path at its last *#*.

A source with any other URI scheme is invalid.

## Remote repositories

A *remote repository* names the git repository at *https://<repo>.git*. *<repo>* must be a package id ("Package ids"), and is compared ASCII case-insensitively.

A *version tag* is a tag named *v* followed by a version.

The *ref* after *@* selects commits:

[[ *Ref*
:[ *Selects*
|  none
:  The commit of every version tag
|  *<version>*
:  The commit of the tag *v<version>*
|  *branch:<name>*
:  The commit *refs/heads/<name>* points to
|  *tag:<name>*
:  The commit *refs/tags/<name>* points to
|  *rev:<commit>*
:  The commit with that id, compared case-insensitively

An annotated tag is peeled to its commit. *<name>* must be a valid ref name (git-check-ref-format <https://git-scm.com/docs/git-check-ref-format>). Any other ref is invalid.

A commit selected through the tag *vV* (with no ref, the ref *V*, or the ref *tag:vV*) has the *tag version* V; any other selected commit has none.

The git archive of each selected commit must be a package whose package id equals *<repo>*. When it has a tag version, the version of the package must equal it.

## Dependency kinds

Each key of the *deps* of an entry (*lip.toml*(5)), with its value, is classified by the first of these rules that applies. The *location* of a key is the part of it before its first *#*, and its *variant* the part after that *#*, *""* without one; locations are compared ASCII case-insensitively. A key that does not start with *@* and has a *#* with nothing after it, such as *LeviLamina#*, is not valid: the default variant is written without the *#*.

. *Fake dependency*: the key *@modpack* or *@library*, compared exactly, case-sensitively. It names nothing, and is never resolved:
	- *@modpack*, whose value must be *"\*"*, marks the entry as that of a modpack ("Resolution");
	- *@library*, whose value must be *"\*"*, marks the package as a *library*, a package that other packages need, such as a loader or a runtime; it changes nothing that a program does with the package, and a client of the catalogue or a launcher may show it as such (*lip-catalog*(7), "Members"). By a transitional rule, every entry of a package whose id is one of *github.com/LiteLDev/LeviLamina*, *github.com/LiteLDev/CrashLogger*, *github.com/LiteLDev/bedrock-runtime-data*, *github.com/LiteLDev/PeEditor* and *github.com/LiteLDev/PreLoader* (compared as package ids are) is read as if it had *"@library" = "\*"*, whether its package file has it or not; the rule is to be removed once their package files have it;
. *Ignored key*: any other key that starts with *@*, whatever its value, such as *@foo* or *@Modpack*. It names nothing, is never resolved, and is ignored.
. *Short dependency*: a key whose location contains no */*. It stands for *github.com/LiteLDev/* followed by the key, its variant kept, which these rules classify again: *LeviLamina#lua* is the normal dependency *github.com/LiteLDev/LeviLamina#lua*, and *minecraft* and *bds#linux* are virtual dependencies.
. *Virtual dependency*: a key whose location is *github.com/LiteLDev/minecraft*, the canonical name, or *github.com/LiteLDev/bds*, a legacy alias, read as *github.com/LiteLDev/minecraft* with the same variant: *bds#linux* is *minecraft#linux*. Its variant must be *""*, *"windows"* or *"linux"*: it is the *build hint* of the dependency, the build of the server that it needs; a dependency of an entry of the side *"client"* takes only *""*. Its value is a range. It depends on the game of the workspace ("The game"), and is never read from a repository.
. *Normal dependency*: any other key: *<id>* or *<id>#<variant>*, *<id>* a package id and *<variant>* a variant other than *""*, whose value is a range. It depends on the packages of the remote repository source that the key is ("Resolution").

A key that none of these rules accepts, a virtual dependency with another variant, and *@modpack* or *@library* with another value, are not valid. Every program classifies a key so, wherever it reads one: in a package file, in the catalogue (*lip-catalog*(7), "Members"), and in a *tooth.json* (*lip-compatibility*(7), "tooth.json"). A program that writes a game dependency, or a game request, writes it as *github.com/LiteLDev/minecraft*, with *#windows* or *#linux* when it names a build; it reads *github.com/LiteLDev/bds* as well. *tests/sdk/conformance/ids/depkinds.json* holds keys with their kinds, and keys that are not valid.

## Game versions

A *build* of the game is a string of three or four decimal numbers separated by *.*, optionally after *v* or *V*, such as *1.21.50.07*. Of a build *a.b.c.d*, the numbers read without their leading zeros, the *release* is *a.b.c* and the *patch* is *a.b.c-patch.d*; a build *a.b.c* has the release *a.b.c* and no patch. When c is 1000 or more, whether the build has three numbers or four, its release is *a.b.c'* and its patch *a.b.c'-patch.d'* instead, c' being c / 100 rounded down and d' the rest of that division, whatever the fourth number is: *1.21.13001.0* and *1.21.13001* have the release *1.21.130* and the patch *1.21.130-patch.1*. The *game versions* of a build are its release and its patch, which are versions ("Terms").

A build *satisfies* a range when its release does, or when the range contains *-patch* and its patch does; its patch is compared with no other range. A string that is not a build satisfies no range. Two builds are *equal* when they have as many numbers and each number of one equals that of the other as a number: *1.21.132.1* equals *1.21.132.01*, and does not equal *1.21.132*.

The builds of the server and those of the client follow this one rule. *tests/sdk/conformance/versions/game.json* holds builds with their release and patch, and *tests/sdk/conformance/catalog/clientgame.json* builds and ranges with whether each build satisfies each range.

## The game

The *game* of a workspace is the program of Minecraft that its packages are for: in a workspace of the server, the Bedrock Dedicated Server ("The server"); in an instance, the client of the game ("The client game"). It is not a package. *github.com/LiteLDev/minecraft* and *github.com/LiteLDev/bds* name no git repository and no archive, no program reads a repository of either, and Resolve of a source whose location is either is empty.

The host provides the game: its *game provider* (*lip-sdk*(3), "Host interfaces") tells which game a workspace has, and installs a game into it, replacing the one it has. No program that this protocol describes uninstalls the game: uninstalling packages leaves the game, its files and its record in place. A game has a build and a *build hint*: *""* for the client; for the server, *"windows"* or *"linux"*, the build of the server (*lip-setup*(1), "Terms"), a recorded *""* being read as *"windows"*. The game of a workspace is the one that its game provider reports; the state file records it as well (*state.json*(5), *game*). A workspace without one *has no game*.

A game dependency (k, R) with the build hint h is *satisfied* by a game when the build of the game satisfies R ("Game versions"), and:

- for the side *"server"*: the build hint of the game is *"linux"* when h is *"linux"*, and *"windows"* when h is *""* or *"windows"*; so *minecraft* in a workspace of the server depends on the Windows server, as *bds* did;
- for the side *"client"*: h is *""*.

How an operation installs or upgrades the game, outside its transaction, is defined by *lip-workspace*(7), "The game".

*The server*

*lip* is the game provider of its workspaces, whose side is *"server"*. This section binds *lip* as a host; the SDKs provide no game (*lip-sdk*(3)).

The *builds list* is the response body of an HTTPS GET of *https://levimc.org/api/v5/mc/bds/versions/index.json*, following redirects: a JSON <https://www.rfc-editor.org/info/rfc8259> object. Its members *server/win-x64* and *server/linux-x64*, when they are arrays, hold the builds of the server of the build hints *"windows"* and *"linux"*: each string of them that is a build ("Game versions"), in their order. Anything else in the builds list is ignored. A builds list that cannot be obtained, or is not a JSON object, has no builds. The *game versions of* a build hint are the releases and the patches of its builds, each once, from the highest SemVer <https://semver.org/spec/v2.0.0.html> precedence to the lowest, and the *build of* such a version V is the first of its builds whose release or patch is V. *tests/sdk/conformance/server/packages.json* holds the versions that the builds list *tests/sdk/conformance/server/bds-versions.json* names, from the highest to the lowest, with the build of each: those of the build hint *"windows"* as its variants *""* and *"windows"*, and those of *"linux"* as its variant *"linux"*.

*Installing the server* of a build B with the build hint h into a workspace is, in order:

. Download the ZIP archive *https://www.minecraft.net/bedrockdedicatedserver/bin-win/bedrock-server-B.zip* when h is *"windows"*, and the same with *bin-linux* for *bin-win* when h is *"linux"*, over HTTPS, following redirects. When it cannot be obtained, it is a failure, and nothing changes.
. Remove the server that the workspace has, if any, as below.
. Write each file of the archive at its path in the workspace, except that *server.properties*, *allowlist.json* and *permissions.json*, the *preserved files*, are kept when they exist.
. When *lip* does not run on Windows, give the file *bedrock\_server* that the archive of *"linux"* wrote the mode 0755 (*chmod*(2) <https://man7.org/linux/man-pages/man2/chmod.2.html>). On Windows its mode is not defined here.

The files that it wrote are the *files of the server*; *lip* records them below *.lip*, in a way that is not defined here. A file of the server that a package then writes is no longer one (*lip-workspace*(7), "Installing and uninstalling").

*Removing the server*, which only installing another one does, deletes each file of the server other than the preserved files, and each path below the workspace that matches one of these globs (*lip.toml*(5), "Globs") and that no package owns: *bedrock\_server.exe.bak* (only for the build hint *"windows"*), *packet-statistics.txt*, *valid\_known\_packs.json*, *behavior\_packs/*, *config/*, *definitions/*, *development\_behavior\_packs/*, *development\_resource\_packs/*, *development\_skin\_packs/*, *resource\_packs/* and *world\_templates/*; then each directory that it left empty.

The game that *lip* reports for a workspace is the build and the build hint of the server that it installed last into it, as the state file records them (*state.json*(5), *game*).

*The client game*

A launcher is the game provider of its instances, whose side is *"client"*. It installs into an instance the client of one of the versions of the client of the platform of the instance (*lip-catalog*(7), "Versions of the client"); how is not defined here. The build hint of a game of the client is *""*.

## CurseForge

This section binds hosts that resolve CurseForge projects (*lip* and launchers providing a *host.SourceProvider*, *lip-sdk*(3), "Host interfaces"); the Core SDK has no built-in CurseForge integration.

A source whose location is *curseforge.com/<project>*, compared ASCII case-insensitively, *<project>* a decimal number without leading zeros, names the files of the project *<project>* of CurseForge <https://www.curseforge.com/minecraft-bedrock>. It names no git repository: the host defines its packages itself, from the CurseForge API, and they are in no archive.

*lip* reads the API with HTTPS GET requests that have the header *x-api-key*, whose value is not defined here, following redirects. The *project* is the member *data* of the JSON <https://www.rfc-editor.org/info/rfc8259> response to *https://api.curseforge.com/v1/mods/<project>*. Its *files* are the members of the arrays *data* of the responses to *https://api.curseforge.com/v1/mods/<project>/files?index=<index>&pageSize=50*, *<index>* being 0, 50, 100 and so on, until a response has fewer than 50 of them. When a response cannot be obtained or is not of this form, or the *gameId* of the project is not 78022 (Minecraft Bedrock), the source names no package.

A file F is *installable* when its *isAvailable* is *true*, its *downloadUrl* is a string starting with *https://*, and its *fileName* ends with *.mcaddon*, *.mcpack* or *.mcworld*, compared ASCII case-insensitively. The source names one package for each installable file, without a tag version and without a commit. Its version is *<id>.0.0* when the *releaseType* of F is 1 (release), *<id>.0.0-beta* when it is 2 (beta), and *<id>.0.0-alpha* otherwise, *<id>* being the *id* of F. Its package file has *format* 4, the *id* *curseforge.com/<project>*, that version, an *info* that is not defined here, and one variant, *""*, with one entry:

[[ *Key*
:[ *Value*
|  *side*
:  *"server"*
|  *platform*
:  *"win-x64"*
|  *deps*
:  For each member of the *dependencies* of each file of the release of F whose *relationType* is 3 (a required dependency), the key *curseforge.com/<modId>*, *<modId>* the *modId* of that member, with the value *"\*"*; and, when F has a game line, the key *github.com/LiteLDev/bds* with the game range of F.
|  *assets*
:  For each file G of the release of F, ordered by *id*, one asset, whose *type* is the extension of the *fileName* of G without its *.* and in lowercase (*"mcaddon"*, *"mcpack"* or *"mcworld"*), and whose *urls* is *[<downloadUrl>]*, *<downloadUrl>* the *downloadUrl* of G.

Many projects publish the behavior pack and the resource pack of one release as two files. Two installable files F and G are *released together* when all of these hold:

- the *fileName* of each ends with *.mcpack*, compared ASCII case-insensitively;
- they have the same *releaseType*, and their *gameVersions* have the same set of strings;
- each has a *fileDate* that is an RFC 3339 <https://www.rfc-editor.org/info/rfc3339> date-time, and these are at most 30 minutes apart;
- their *base names* are equal and not empty. The base name of a file is its *fileName* without *.mcpack*, in ASCII lowercase, split into words at every character that is not an ASCII letter or digit, without the words *b*, *r*, *bp*, *rp*, *beh*, *res*, *behavior*, *behaviour*, *behaviors*, *resource*, *resources* and *pack* and without the words that match *v?[0-9]+*, the remaining words joined with one space.

The *release* of F is F and every installable file that is connected to F through a chain of files released together. For example, *Frontline\_BP\_v1.2.mcpack* and *Frontline\_RP\_v1.2.mcpack* uploaded together are one release, so installing either version installs both packs; *Furniture Lite.mcpack* and *Furniture Full.mcpack* are not.

The *game lines* of F are read from the strings of its *gameVersions*. A string that is two or three decimal numbers separated by *.*, each read without its leading zeros, names a game version: *1.B.C* for *1.B* and *1.B.C*, and *1.A.B* for *A.B* and *A.B.C* when A is not 1 (CurseForge names the game *1.26.60* as *26.60*). Every other string is ignored. The game line of a game version *1.X.P* is *>=1.X.L <1.X.M*, L being P rounded down to a multiple of 10 and M being L + 10: the version and its hotfixes, such as *1.26.60* to *1.26.69* for *26.60* and *26.62*. The *game range* of F is its distinct game lines, from the highest to the lowest, joined with * || *; for example *>=1.26.60 <1.26.70 || >=1.21.130 <1.21.140*.

Without a ref, the source names these packages from the highest version to the lowest; with the ref *<version>*, the package of that version; with any other ref, none. Where a page names the archive of such a package, it is an archive without files.

## URLs

A *URL* names the ZIP archive in the response body of an HTTPS GET of the location, following redirects; the location must be an absolute URI (RFC 3986 <https://www.rfc-editor.org/info/rfc3986>) with a non-empty host.

## Internal packages

The package ids whose first element is *levimc.internal*, compared ASCII case-insensitively, name *internal packages*: packages that *lip* and the launchers define themselves, and that come from no repository. A remote repository source whose location is such a package id names no git repository, and no program reads the network for it.

Wherever a program shows a package id or an identity to the user, it leaves out a leading *levimc.internal/* (*lip*(1), "Output").

*Content packages*

Content packages are defined by hosts through *host.SourceProvider.readLocal* and *host.AssetHandler.scanUnowned* (*lip-sdk*(3), "Host interfaces"); the Core SDK recognizes no content type itself and treats a content package as an ordinary local package stored in *.lip/local/<sha256>* (*lip-workspace*(7), "Content packages").

A *content package* is an internal package whose id is *levimc.internal/<type>/<key>*, *<type>* one of the types of assets *mcmod*, *mcpack*, *mcaddon* and *mcworld*, that *lip* and the launchers define for *content* read from a local path ("Local paths"): an archive that is a mod, a pack, an addon or a world. The *name* of the content is the name of its file without its last extension, or the name of its directory.

[[ *<type>*
:[ *The content is*
:[ *<key>*
:[ *Version*
|  *mcmod*
:  a mod: an archive whose root has a *mod manifest*, a file *manifest.json* that is a JSON <https://www.rfc-editor.org/info/rfc8259> object whose *name* is a mod name ("Resolution")
:  the mod name
:  the version of the member *version* of the mod manifest
|  *mcpack*
:  a pack: an archive of which the *"mcpack"* asset type reads a pack (*lip-workspace*(7), "Bedrock content")
:  its pack id
:  the version of the member *header.version* of its *manifest.json*
|  *mcaddon*
:  an addon: an archive of which the *"mcaddon"* asset type reads packs
:  the slug of the name of the content
:  the highest version of its packs, by SemVer <https://semver.org/spec/v2.0.0.html> precedence, or *0.0.0* without one
|  *mcworld*
:  a world: an archive of which the *"mcworld"* asset type reads a world
:  the slug of the first line of the *levelname.txt* of the world, without leading and trailing white space, or of the name of the content when that is empty or the file is missing
:  *0.0.0*

The *version* of a member is a.b.c when it is an array of three non-negative integers a, b and c; V when it is a string that is a version V; and *0.0.0* otherwise, or when it is missing.

The *slug* of a string is the string with *A*–*Z* replaced by *a*–*z*, with each run of characters other than *a*–*z* and *0*–*9* replaced by *-* and without leading and trailing *-*; *content* when that is empty. It is followed by *-* when it matches *^v[0-9]+$* or is a name that Windows reserves (*con*, *prn*, *aux*, *nul*, *com1* to *com9*, *lpt1* to *lpt9*), so that it is an element of a valid package id.

When *levimc.internal/<type>/<key>* is not a valid package id, such as for a mod named *con*, the archive is not content.

The *archive of a content package* has two files: *lip.toml*, a package file that *lip* defines, and the *content file* *<n>.<type>*, *<n>* the name of the content with each *\\*, *\**, *?* and *[* replaced by *\_*, or *content* when that is empty. The content file is a ZIP archive with the files of the content: the bytes of a local file that is a ZIP archive, or a ZIP archive of the files of a local directory, each at its path relative to the directory. The package file has:

[[ *Key*
:[ *Value*
|  *format*
:  *4*
|  *id*
:  *levimc.internal/<type>/<key>*
|  *version*
:  The version of the table above.
|  *variants*
:  *""* with one entry: *side* *"server"*, *platform* *"win-x64"*, and *assets* with one asset, whose *type* is *<type>* and whose *src* is the content file. A launcher defines it with the side and the platform of its instance instead.

Resolve of a remote repository source whose location is the id of a content package is empty, and reads nothing: a content package is taken only from what is installed in a workspace (*lip-workspace*(7), "Content packages").

## Local paths

The Core SDK natively reads local package files (*\*.toml*), modpack files (*\*.mcmodpack*), and ZIP or directory archives that have *lip.toml* or *tooth.json* at their root. Any other local file or directory is delegated to the host's *SourceProvider.readLocal* (*lip-sdk*(3), "Host interfaces"). LeviMC hosts apply the full rules below.

A *local file* is a local path naming a file, and a *local directory* one naming a directory. A local path is read by the name of the file, compared ASCII case-insensitively:

[[ *Name*
:[ *The local path is*
:[ *It names*
|  ends with *.toml*
:  a *local package file*
:  The archive whose only file is *lip.toml*, holding the bytes of the file.
|  ends with *.mcmodpack*
:  a *modpack file*
:  The ZIP archive that the file must be. It names only modpacks ("Resolution").
|  ends with *.mcmod*
:  a ZIP archive, which it must be
:  The archive of the file when it has *lip.toml* or *tooth.json* at its root (a *LeviMC package*); otherwise the archive of the content package of the mod that it must be.
|  ends with *.mcpack*, *.mcaddon* or *.mcworld*
:  a ZIP archive, which it must be
:  The archive of the content package of the pack, the addon or the world that it must be, by its extension.
|  any other local file, or a local directory
:  a ZIP archive, which a file must be, or a directory archive
:  By the first of the rules below that applies.

. It has *lip.toml* or *tooth.json* at its root: the archive itself, a LeviMC package.
. It is a mod: the archive of the content package of the mod.
. It has a file *level.dat*: the archive of the content package of the world.
. The *manifest.json* at its root is that of a pack: the archive of the content package of the pack.
. The *"mcaddon"* asset type reads two or more packs of it, or one that is a *.mcpack* file: the archive of the content package of the addon.
. The *"mcpack"* asset type reads a pack of it: the archive of the content package of the pack.
. The *"mcaddon"* asset type reads one pack of it: the archive of the content package of the addon.
. Otherwise it names no package.

## Resolution

Resolve(source, range, environment) is the ordered sequence of *candidates* that *source* names for *environment*. A candidate is a package together with one of its entries, the *selected entry*. An omitted *range* matches every version.

. Archives. The archives that *source* names, in this order:
	- a remote repository without a ref: the commit of each version tag whose version satisfies *range*, from highest to lowest SemVer <https://semver.org/spec/v2.0.0.html> precedence, and at equal precedence the lexicographically greater tag name first;
	- any other source: its single archive.

	An archive that cannot be obtained, or is not a package, contributes no candidate.

. Entries. A package is a candidate, with the entry of *variants[v]* (v the variant of the source) whose *side* and *platform* equal the corresponding components of *environment*, when such an entry exists and the version of the package satisfies *range*. Otherwise it contributes no candidate. Of a modpack file ("Local paths"), a package whose entry is not that of a modpack with a game dependency contributes no candidate either.

The *identity* of a candidate is its package id, followed by *#* and the variant of the source when that is not *""*.

A member (key k, range R) of the *deps* of the selected entry whose key is a normal dependency ("Dependency kinds") is a *dependency*; it names the candidates of Resolve(k, R, environment), k expanded as a short dependency is. A member whose key is a virtual dependency is a *game dependency*: it names no candidate, and the game of the workspace satisfies it or not ("The game"). The fake dependency names nothing.

A candidate is a *modpack* when the *deps* of its selected entry has the fake dependency *@modpack*.

The *game dependency of a modpack* is the game dependency in the *deps* of its selected entry. A modpack is set up from it (*lip-install*(1), "Setting up"); a launcher sets up the game of a modpack whose entry has the side *"client"* as that section sets up the server of a pack, with the versions of the client that it can set up (*lip-catalog*(7), "Setting up an instance") for the game versions of the build hint.

A candidate is a *mod* when its selected entry has an asset of type *"mcmod"*. The archive of each such asset must have at its root a *manifest.json* that is a JSON <https://www.rfc-editor.org/info/rfc8259> object whose *name* matches *^[A-Za-z0-9][A-Za-z0-9.\_-]\*$*: the *mod name* of the asset, compared ASCII case-insensitively. The *mod names* of a mod are those of its assets of type *"mcmod"*, which must differ from each other; the entry of a modpack may have any number of them (*lip.toml*(5)), any other entry at most one.

# SEE ALSO

*lip-sdk*(3), *lip.toml*(5), *state.json*(5), *lip-workspace*(7), *lip-catalog*(7), *lip-compatibility*(7)
