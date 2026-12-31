lip-sdk(3)

# NAME

lip-sdk - the API of the lip SDKs for C#, Go and Java, in neutral terms

# SYNOPSIS

```
C#    dotnet add package Lip.Sdk              using Lip.Sdk.Engine;
Go    go get github.com/LiteLDev/lip/sdk/go   import "github.com/LiteLDev/lip/sdk/go/engine"
Java  com.github.LiteLDev:lip                 import org.levimc.lip.engine.Engine;
```

# DESCRIPTION

The lip SDKs for C# (*sdk/csharp*), Go (*sdk/go*) and Java (*sdk/java*) have one API. This page defines it in neutral terms: its 7 core modules, their operations and data types, its errors, its progress records and the interfaces of its host. *protocol/sdk/csharp/*, *protocol/sdk/go/* and *protocol/sdk/java/* declare it in the language of each SDK, as "Spelling" defines (*lip-protocol*(7), "Interfaces"). What an operation does is what the page that this page names for it defines.

The three SDKs have the same capabilities: every item of this page is declared by all three, and an SDK declares no public item that this page lacks, other than the forms that its language requires of a type, such as releasing its resources (*Dispose*, *Close*), its text form (*ToString*, *String*) and its equality (*Equals*, *hashCode*).

An SDK implements only the generic, game-agnostic core of the package manager: package identifiers, SemVer and game version matching, archives and Git remotes, *lip.toml* and *state.json*, configuration, host interfaces, and transactional workspace operations supporting built-in *"self"* and *"zip"* assets. All application- and game-specific behavior—handling *"mcmod"*, *"mcpack"*, *"mcaddon"*, *"mcworld"* or any other non-built-in asset type, resolving third-party sources (such as CurseForge) and local content packages, browsing the catalogue (*lip-catalog*(7)), editing mod configurations or server files, exporting modpacks and writing mod load order (*lip-modorder*(5))—belongs to the host application, integrating with the SDK through *host.AssetHandler* and *host.SourceProvider*.

## Terms

- *SDK*: One of the lip SDKs for C#, Go and Java.
- *host*: The program that embeds an SDK and gives it the interfaces of "Host interfaces": *lip*, which embeds the SDK for C#, and LeviLauncher and LeviLauncher for Android, the *launchers* (*lip-workspace*(7), "Workspaces of the client"). What depends on the system or on the host application is done by the host, never by an SDK: an SDK is the generic core of the protocol that is the same on every system.
- *module*: A named group of items, such as *engine*.
- *item*: An operation, a data type, a field, a constant or an interface of a module.
- *operation*: A function of a module, or a method of one of its data types.
- *I/O operation*: An operation that may read or write a file, the network or the host; marked *async* below. Every other operation is pure: it computes its result from its arguments alone.
- *absent*: The value of an optional field or result that has none.

## Notation

An operation is written *module.name(parameter: Type, ...) → Type*, a method *Type.name(...)*. *T?* is a *T* or absent; *[T]* a list of *T*, in its order; *{K: V}* a map from *K* to *V*; *string*, *bool*, *int* (a signed 64-bit integer), *number* (an IEEE 754 double), *bytes*, *jsonObject* (an opaque UTF-8 JSON object: *json.RawMessage* in Go, *JsonElement* in C#, *String* in Java), *path* (an absolute path of the local file system), *url* (an absolute URI) and *time* (an instant) are the plain types. An operation without *→* returns nothing. *"a" | "b"* is a string that is one of these.

A field is written *name: Type*. Its *JSON form*, where a data type has one, is a JSON <https://www.rfc-editor.org/info/rfc8259> object whose member of each field has the name of the field as written here, an absent field being left out.

## Spelling

Each SDK spells each item idiomatically, and keeps its words: the words of a name are the same in every language, only their case and the marks that the language requires differ. So the operation *ids.parseSpec* is *ids.ParseSpec* in Go, *Ids.ParseSpec* in C#, and *Ids.parseSpec* in Java; the field *identity* is *Identity*, *Identity* and *identity()*.

[[ *Item*
:[ *Go*
:[ *C#*
:[ *Java*
|  module *m*
:  the package *m*, *github.com/LiteLDev/lip/sdk/go/m* ("Module names")
:  the namespace *Lip.Sdk.M* ("Module names")
:  the package *org.levimc.lip.m* ("Module names")
|  operation *m.f* of a module
:  the function *f* of package *m*, in PascalCase
:  the static method *F* of the static class *M* of its namespace ("Module names")
:  the static method *f* of the final class *M* of its package ("Module names")
|  method *T.f*
:  the method *F* of *T*
:  the method *F* of *T*
:  the method *f* of *T*
|  data type *T*
:  the struct *T*
:  the class or record *T*
:  the record or final class *T*
|  field *f*
:  the exported field *F*, with the JSON tag *f*
:  the property *F*, with the JSON name *f*
:  the record component or accessor *f()*
|  constant *c*
:  the constant *C*
:  the constant *C*
:  the static final field *C*, in UPPER\_SNAKE\_CASE
|  interface *I*
:  the interface *I*
:  the interface *II*, *I* with the prefix *I*
:  the interface *I*
|  *async* operation
:  takes a *context.Context* as its first parameter
:  its name ends in *Async*; it returns a *Task* and takes a *CancellationToken* as its last parameter
:  takes a *Cancel* (*org.levimc.lip.Cancel*) as its last parameter
|  failure
:  returns a last result of type *error*, an *\*lip.Error* (package *github.com/LiteLDev/lip/sdk/go*) for the failures of "Errors"
:  throws *Lip.Sdk.LipException*
:  throws the checked *org.levimc.lip.LipException*
|  *T?*
:  a pointer, or a second result *ok bool* for a result
:  a nullable *T*
:  a *T* that may be *null*
|  *[T]*, *{K: V}*
:  *[]T*, *map[K]V*
:  *IReadOnlyList<T>*, *IReadOnlyDictionary<K, V>*
:  *List<T>*, *Map<K, V>*
|  *jsonObject*
:  *json.RawMessage*
:  *System.Text.Json.JsonElement*
:  *String*

An operation that a pure operation of this page never fails is declared without the failure. Options of an operation, written *options: XOptions*, are a data type of their own in every SDK.

*Module names*

Each module has these names; a data type of a module is in the package, or the namespace, of its module. The root package, or namespace, holds what belongs to no module: the failure and, in Java, *Cancel*.

[[ *Module*
:[ *Go package*
:[ *C# namespace and static class*
:[ *Java package and final class*
|  (root)
:  *lip*, *github.com/LiteLDev/lip/sdk/go*
:  *Lip.Sdk*
:  *org.levimc.lip*
|  *ids*
:  *ids*
:  *Lip.Sdk.Ids*, *Ids*
:  *org.levimc.lip.ids*, *Ids*
|  *versions*
:  *versions*
:  *Lip.Sdk.Versions*, *Versions*
:  *org.levimc.lip.versions*, *Versions*
|  *sources*
:  *sources*
:  *Lip.Sdk.Sources*, *Sources*
:  *org.levimc.lip.sources*, *Sources*
|  *packagefile*
:  *packagefile*
:  *Lip.Sdk.PackageFile*, *PackageFile*
:  *org.levimc.lip.packagefile*, *PackageFile*
|  *config*
:  *config*
:  *Lip.Sdk.Config*, *Config*
:  *org.levimc.lip.config*, *Config*
|  *host*
:  *host*
:  *Lip.Sdk.Host*, no static class: the module has no operation
:  *org.levimc.lip.host*, no class: the module has no operation
|  *engine*
:  *engine*
:  *Lip.Sdk.Engine*, *EngineFactory*
:  *org.levimc.lip.engine*, *EngineFactory*

A few names would collide with the class, namespace or type of their module, or with a reserved word of Java, and so differ:

- The data type *PackageFile*, the package file as a document and its editor, is *packagefile.Document* in Go and *PackageFileDocument* in C# and Java, so that the class *PackageFile* holds the operations of the module.
- The class of the module *engine* is *EngineFactory* in C# and Java, so that the data type *Engine* keeps its name; in Go it is *engine.Engine*, and the operations are functions of the package.
- The data type *Host* of the module *host* is *HostServices* in C#, so that it does not collide with the namespace *Lip.Sdk.Host*; in Go it is *host.Host*, and in Java *org.levimc.lip.host.Host*.
- In Java, fields whose names are reserved words of Java are spelled *isShort()* (for *short* on *DependencyKey*) and *pkg()* (for *package* on *Progress*).

Every other item is spelled as "Spelling" says.

## Errors

A failure of an operation has a *code*, one of the 30 codes below, and a message for people, which is not defined here. The codes are stable: they keep their meaning in every release of a major version, and a host maps them to its own texts. *tests/sdk/conformance/sdk/errors.json* holds failures with their codes.

[[ *Code*
:[ *The operation fails because*
|  *ERR\_PKG\_TASK\_CANCELLED*
:  it was cancelled ("Cancellation").
|  *ERR\_PKG\_NOT\_FOUND*
:  a requested resource, package, ref or file was not found.
|  *ERR\_PKG\_VERSION\_NOT\_FOUND*
:  the version asked for is not a version of the package.
|  *ERR\_FETCH\_LL\_DB*
:  the loader list cannot be read (*lip-setup*(1), "The loader").
|  *ERR\_PKG\_GAME\_VERSION\_UNSUPPORTED*
:  the version does not run on the game of the workspace; or an operation needs a game that the workspace does not have, and no build of the game satisfies it or the host does not agree to install it (*lip-workspace*(7), "The game").
|  *ERR\_LL\_NO\_COMPATIBLE\_VERSION*
:  no loader choice exists.
|  *ERR\_LL\_VERSION\_UNSUPPORTED*
:  the loader that was asked for is not a loader choice.
|  *ERR\_PKG\_LOCAL\_NOT\_FOUND*
:  a local path names nothing.
|  *ERR\_PKG\_LOCAL\_NOT\_A\_PACKAGE*
:  a local path names no package (*lip-package*(7), "Local paths").
|  *ERR\_NOT\_A\_MODPACK*
:  a modpack file is not that of a modpack with a game dependency.
|  *ERR\_PKG\_INVALID\_GITHUB\_PROXY*
:  a value of *github\_proxy* is not valid (*config.toml*(5)).
|  *ERR\_PKG\_WORKSPACE\_LOCKED*
:  another process holds the workspace lock (*lip-workspace*(7), "Workspace lock").
|  *ERR\_PKG\_INTERRUPTED*
:  recovering an interrupted operation fails, and *.lip/journal* is kept (*journal*(5), "Recovery"). A dry run that finds *.lip/journal* does not fail: it reports it and plans with the workspace as it is (*lip*(1), "Dry run").
|  *ERR\_PKG\_INVALID\_ARGUMENT*
:  a package argument or a request is not valid (*lip*(1), "Package arguments"; *lip-package*(7), "Sources").
|  *ERR\_PKG\_INVALID\_PACKAGE*
:  an archive is not a package, or its package file is not valid (*lip.toml*(5); *lip-package*(7), "Terms"), or a key of its *deps* is not valid (*lip-package*(7), "Dependency kinds").
|  *ERR\_PKG\_INVALID\_STATE*
:  the state file, or the journal, cannot be read (*state.json*(5), *journal*(5)).
|  *ERR\_TOML\_PARSE*
:  a TOML file cannot be parsed (*lip-protocol*(7), "Files").
|  *ERR\_JSON\_PARSE*
:  a JSON file cannot be parsed (*lip-protocol*(7), "Files").
|  *ERR\_PKG\_ALREADY\_INSTALLED*
:  a requested package is already explicitly installed, or two requests name the same identity (*lip-install*(1)).
|  *ERR\_PKG\_NOT\_INSTALLED*
:  a request of an update or an uninstallation names no installed package (*lip-update*(1), *lip-uninstall*(1)).
|  *ERR\_PKG\_UNRESOLVED*
:  a request or a dependency has no candidate, or no set of packages is a valid state (*lip-workspace*(7), "Valid states").
|  *ERR\_PKG\_CLIENT\_VARIANT\_IN\_TOML*
:  with *legacyRoleVariants*, a request for a legacy client variant (*"X#client"*, *"X#client\_<y>"*) found only *lip.toml* releases without that variant (*lip-workspace*(7), "Role variants").
|  *ERR\_PKG\_CLIENT\_VARIANT\_IN\_TOOTH*
:  with *legacyRoleVariants*, a request for a legacy client variant found only *tooth.json* releases without that label (*lip-workspace*(7), "Role variants").
|  *ERR\_PKG\_CLIENT\_BUILD\_IN\_ROLE*
:  with *legacyRoleVariants*, a request for *"X"* over an installed *lip.toml* *"X"* resolved to a *tooth.json* release whose client build is in *"X#client"* (*lip-workspace*(7), "Role variants").
|  *ERR\_PKG\_ROLE\_BUILD\_CLASH*
:  with *legacyRoleVariants*, resolution failed solely because a *tooth.json* *"X#client"* and a *lip.toml* *"X"* cannot both be installed (*lip-workspace*(7), "Role variants").
|  *ERR\_PKG\_DOWNLOAD\_FAILED*
:  an archive, an asset or a repository cannot be obtained (*lip-workspace*(7), "Installing and uninstalling").
|  *ERR\_PKG\_FILE\_CONFLICT*
:  a file to write is owned by another package that it may not override, is below *.lip*, or has a path that the platform forbids (*lip-workspace*(7), "Installing and uninstalling").
|  *ERR\_PKG\_HOOK\_FAILED*
:  a hook command exits with a code other than 0, or cannot be started (*lip-workspace*(7), "Running programs").
|  *ERR\_PKG\_UNSUPPORTED\_ASSET*
:  a package entry contains an asset whose type is not built into the core SDK (*"self"*, *"zip"*) and is not handled by the host's *AssetHandler* ("Host interfaces").
|  *ERR\_PKG\_OPERATION\_FAILED*
:  any other failure, such as a file of a workspace that cannot be written, a workspace operation that fails being undone (*lip-workspace*(7), "Atomicity").

Every failure of an operation of this page has one of these codes, *ERR\_PKG\_OPERATION\_FAILED* when no other names it, except a failure of the host's own interfaces, which keeps the code or the error that the host gave; a host must not match the text of a message. The spellings *ERR\_PACKAGE\_NOT\_FOUND* and *ERR\_PACKAGE\_VERSION\_NOT\_FOUND* are retired: no SDK reports them.

## Progress

An operation that reports progress reports *Progress* records (in module *host*) to the *Reporter* of its host ("Host interfaces"):

[[ *Field*
:[ *Value*
|  *id: string*
:  The bar: records of the same *id* replace each other.
|  *stage: ProgressStage*
:  What it measures, below: *"task"*, *"resolve"*, *"git\_fetch"*, *"download"*, *"extract"*, *"place"*, *"scripts"*, *"remove"* or *"cache\_clean"*.
|  *package: string?*
:  The package that it belongs to, as *<identity>@<version>*.
|  *unit: ProgressUnit*
:  What *current* and *total* count: *"packages"*, *"objects"*, *"blobs"*, *"bytes"*, *"files"* or *"commands"*.
|  *current: int*
:  How much is done.
|  *total: int*
:  How much there is; *0* when it is not known.
|  *done: bool*
:  Whether this is the last record of the bar, whether its work completed or was given up.

[[ *Stage*
:[ *Measures*
:[ *Unit*
|  *"task"*
:  The whole operation: the packages carried out of those that it installs and uninstalls; reported once it is decided.
:  *packages*
|  *"resolve"*
:  Resolving the requests and the dependencies: the package files read.
:  *packages*
|  *"git\_fetch"*
:  Receiving one pack of a git repository: its objects, or the blobs of a package.
:  *objects*, *blobs*
|  *"download"*
:  Downloading one URL: the bytes received of its *Content-Length*.
:  *bytes*
|  *"extract"*
:  Reading one archive: the bytes of it read.
:  *bytes*
|  *"place"*
:  Writing the files of one package: the bytes written, or the files written when their sizes are not known.
:  *bytes*, *files*
|  *"scripts"*
:  Running the hook commands of one hook of a package: the commands finished.
:  *commands*
|  *"remove"*
:  Deleting the files of one package: the files and directories deleted.
:  *files*
|  *"cache\_clean"*
:  Deleting the cache: the entries deleted of those found before deleting.
:  *files*

Every value is counted from work done, never from the time spent. *tests/sdk/conformance/sdk/progress.json* holds the fields, the stages and the units.

## Cancellation

Every I/O operation can be cancelled, as its language does it ("Spelling"). A cancelled operation fails with *ERR\_PKG\_TASK\_CANCELLED*; a workspace operation that is cancelled while it changes the workspace is undone (*lip-workspace*(7), "Atomicity").

## Local content

An SDK keeps the archive of a content package at *<workspace>/.lip/local/<sha256>* (*lip-workspace*(7), "Content packages"), and nowhere else.

## Dependency kinds

*ids.classifyDependency* classifies a key of *deps* with its value as *lip-package*(7), "Dependency kinds" defines, into a *DependencyKey*: *key* as written; *kind* its kind after a short key is expanded; *short* whether it was a short key; *expanded* the key after that expansion, *key* itself when it was not short; *id* the package id it depends on, *github.com/LiteLDev/minecraft* for every virtual key, *bds* included, absent for a fake or an ignored one; *variant* the variant of a normal key, *""* for the default one, absent otherwise; *buildHint* the build hint of a virtual key, its variant, *""* without one, absent otherwise; *canonical* the canonical form of a virtual key, *github.com/LiteLDev/minecraft* followed by *#* and its variant when it has one (*bds#linux* is *github.com/LiteLDev/minecraft#linux*, *BDS* is *github.com/LiteLDev/minecraft*), absent otherwise. Of the keys that start with *@*, only *@modpack* and *@library*, compared case-sensitively, with the value *"\*"*, are of the kind *"fake"*; every other one, whatever its value, *@Modpack* included, is of the kind *"ignored"*. An engine resolves only normal dependencies, asks the game provider of its host for the virtual ones ("The game and the transaction"), reads *@modpack* as the mark of a modpack and *@library* as that of a library, and ignores the ignored ones. By the transitional rule of *lip-package*(7), "Dependency kinds", an SDK reads every entry of a package whose id is one of *github.com/LiteLDev/LeviLamina*, *github.com/LiteLDev/CrashLogger*, *github.com/LiteLDev/bedrock-runtime-data*, *github.com/LiteLDev/PeEditor* and *github.com/LiteLDev/PreLoader*, compared as package ids are, as if it had *"@library" = "\*"*; the rule goes once their package files have it. *@library* is a mark only: no operation resolves, installs or orders packages by it. *tests/sdk/conformance/ids/depkinds.json* holds keys with their kinds, and keys that are not valid.

## Game versions

*versions.parseGame* reads a build of the game as *lip-package*(7), "Game versions" defines, one rule for the server and the client. For workspace operations and setup, the engine reads the builds list of the side over HTTPS (*lip-package*(7), "The server"; *lip-catalog*(7), "Versions of the client"). *tests/sdk/conformance/versions/game.json* holds builds with their release and patch, and the builds and the versions of the real files.

## Version lists

The versions of a package are those of its source (*lip-package*(7), "Resolution"): of a remote git repository, its version tags; of a source handled by the host's *SourceProvider* (such as CurseForge, *lip-package*(7), "CurseForge"), those returned by *SourceProvider.listVersions*. So it is for the packages of *github.com/LiteLDev/* too, LeviLamina included: no package id has a rule of its own. Only the game, *github.com/LiteLDev/minecraft* and *github.com/LiteLDev/bds*, has its versions from levimc.org, those of its builds ("Game versions"), and no program reads a repository of it.

## Modules

*ids*: package ids, package specs, dependency kinds and links.

[[ *Item*
:[ *Defined by*
|  *ids.isValidId(id: string) → bool*
:  *lip-package*(7), "Package ids". *tests/sdk/conformance/package-id/cases.json*.
|  *ids.isValidVariant(variant: string) → bool*
:  *lip-package*(7), "Terms", *variant*.
|  *ids.packageKey(id: string) → string*
:  The key that compares ids ASCII case-insensitively: *id* with *A*–*Z* replaced by *a*–*z*.
|  *ids.identity(id: string, variant: string) → string*
:  *lip-package*(7), "Resolution", *identity*.
|  *ids.displayId(id: string) → string*
:  The id without a leading *levimc.internal/* (*lip*(1), "Output").
|  *ids.parseSpec(spec: string) → PackageSpec?*
:  A remote repository source *<id>[#<variant>][@<version>]* (*lip-package*(7), "Sources"), the id expanded as a short key is.
|  *PackageSpec { id: string, variant: string, version: string? }*
:  A parsed spec; *variant* *""* for the default one.
|  *ids.classifyDependency(key: string, value: string) → DependencyKey*
:  "Dependency kinds". Fails with *ERR\_PKG\_INVALID\_ARGUMENT* for a key that is not valid.
|  *DependencyKey { key: string, kind: "fake" \| "ignored" \| "virtual" \| "normal", short: bool, expanded: string, id: string?, variant: string?, buildHint: string?, canonical: string? }*
:  "Dependency kinds".
|  *ids.parseLink(link: string) → DeepLink*
:  *lip-uri*(7), "Reading a link". Fails with *ERR\_PKG\_INVALID\_ARGUMENT* for a link that is not valid. *tests/sdk/conformance/deeplink/cases.json*.
|  *ids.formatLink(link: DeepLink) → string*
:  *lip-uri*(7), "Writing a link". Fails with *ERR\_PKG\_INVALID\_ARGUMENT* if the canonical URI is invalid (including longer than 2048 characters) or reading it back would change the module path, variant, version or side. On failure Go returns the empty string with the error.
|  *ids.isLink(argument: string) → bool*, *ids.linkFromArgs(arguments: [string]) → string?*
:  Whether an argument is a link of the scheme *levimc*; the link of an argument list *--uri <link>* or *<link>* (*lip*(1), OPTIONS).
|  *DeepLink { action: string, modulePath: string, version: string, variant: string, side: "server" \| "client" \| "" }*
:  The members of a link (*lip-uri*(7)); *side* *""* without one.
|  *DeepLink.packageArgument() → string*
:  The package argument of the link (*lip-uri*(7), "Opening a link").

*versions*: versions, ranges and game versions.

[[ *Item*
:[ *Defined by*
|  *versions.parse(version: string) → SemVer?*, *SemVer { major: int, minor: int, patch: int, prerelease: [string], build: [string] }*
:  SemVer <https://semver.org/spec/v2.0.0.html>, without a leading *v*.
|  *versions.compare(a: string, b: string) → int*
:  Precedence of SemVer: negative, 0 or positive.
|  *versions.isPrerelease(version: string) → bool*, *versions.isStable(version: string) → bool*
:  *lip-catalog*(7), "Versions and variants".
|  *versions.satisfies(version: string, range: string) → bool*
:  *lip-package*(7), "Terms", *range*. A range that is not a range is satisfied by no version.
|  *versions.parseGame(build: string) → GameVersion?*
:  "Game versions".
|  *versions.gameSatisfies(game: GameVersion, range: string) → bool*, *versions.gamesEqual(a: string, b: string) → bool*
:  *lip-package*(7), "Game versions".
|  *GameVersion { build: string, release: string, patch: string?, buildHint: string, preview: bool }*
:  A game: its build as listed, its release and its patch; its build hint (*lip-package*(7), "The game"), *""* from *parseGame*; and whether its file lists it as a preview ("Game versions").

*sources*: archives and git repositories (*lip-package*(7), "Terms", "Remote repositories").

[[ *Item*
:[ *Defined by*
|  *ArchiveSource* (extends *host.ArchiveReader*): *files() → [string]*, *async open(file: string) → bytes*; *sources.directory(path: path) → ArchiveSource*, *sources.zip(path: path) → ArchiveSource*
:  A directory archive and a ZIP archive.
|  *GitRemote { url: url, host: Host, githubProxy: string?, cache: ObjectCache? }*: *async listRefs(prefixes: [string]) → {string: string}*, *async listTree(commit: string) → [string]*, *async fetchBlobs(commit: string, paths: [string]) → {string: bytes}*
:  A git repository over HTTPS, Git protocol version 2, with the User-Agent *git/2.0 (<appName>)*, *<appName>* that of the *Environment* of the host. *listRefs* asks only for the refs that start with one of *prefixes* (*ls-refs*).
|  *ObjectCache*
:  The git objects that a *GitRemote* has fetched, kept in memory for the lifetime of the *ObjectCache*; it writes no file.

*packagefile*: the package file and the state file.

[[ *Item*
:[ *Defined by*
|  *packagefile.parse(text: bytes) → PackageFile*, *PackageFile.serialize() → bytes*
:  *lip.toml*(5), templates rendered. *tests/sdk/conformance/parse/*.
|  *PackageFile { format: int, id: string, version: string, info: Info?, variants: [VariantEntries] }*, *Info { name: string?, description: string?, tags: [string], logo: string? }*, *VariantEntries { name: string, entries: [Entry] }*, *Entry { side: string, platform: string, deps: [Dependency], modpack: bool, assets: [Asset], preserve: [string], purge: [string], hooks: Hooks }*, *Dependency { key: string, range: string }*, *Asset { type: string, urls: [string], src: string?, place: [Place] }*, *Place { src: string, dest: string }*, *Hooks { preInstall: [string], postInstall: [string], preUninstall: [string], postUninstall: [string] }*
:  *lip.toml*(5), "Keys".
|  *PackageFile.selectEntry(variant: string, side: string, platform: string) → Entry?*
:  *lip-package*(7), "Resolution", step 2.
|  *packagefile.readState(workspace: path) → StateFile?*, *StateFile { format: int, side: string, platform: string, game: StateGame?, packages: [StatePackage] }*, *StateGame { build: string, buildHint: "" \| "windows" \| "linux" }*, *StatePackage { manifest: PackageFile, variant: string, explicit: bool, ref: string, commit: string?, files: [string], assetData: {string: jsonObject}?, hooksConfirmed: string?, overrides: [Override] }*, *Override { path: string, owner: string, backup: string, executable: bool }*
:  *state.json*(5); the JSON form of the state file has the member names of *state.json*(5) (*build\_hint*, *asset\_data*, *hooks\_confirmed*), not those of these fields.
|  *packagefile.stateFileName*, *packagefile.journalFileName*, *packagefile.lockFileName*
:  *.lip/state.json*, *.lip/journal*, *.lip/lock* (*lip-workspace*(7), "The .lip directory").
|  *async packagefile.init(directory: path, options: InitOptions) → PackageFile*, *InitOptions { id: string }*
:  *lip-pkg*(1), "lip pkg init".
|  *async packagefile.migrate(directory: path, answer: Asker) → PackageFile*, *Asker { askValid(question: string, validate: (string) → string?) → string?, note(note: string) }*
:  *lip-compatibility*(7), "lip pkg migrate". *tests/sdk/conformance/migrate/derive.jsonl.gz*.

*config*: the configuration (*config.toml*(5)).

[[ *Item*
:[ *Defined by*
|  *Scope: "user" \| "workspace"*; *config.open(host: Host, workspace: path?) → ConfigStore*
:  The configuration files of the two scopes, the user one below the config directory that the host gives.
|  *async ConfigStore.get(scope: Scope, key: string) → string?*, *async ConfigStore.list(scope: Scope) → [Setting]*, *async ConfigStore.set(scope: Scope, key: string, value: string)*, *async ConfigStore.delete(scope: Scope, key: string)*; *Setting { key: string, value: string? }*
:  *lip-config*(1).
|  *config.language*, *config.runHooks*, *config.restart*, *config.githubProxy*
:  The keys *language*, *run\_hooks*, *restart* and *github\_proxy*.
|  *config.normalizeGithubProxy(value: string) → string*, *config.isValidGithubProxy(value: string) → bool*, *config.describeGithubProxy(value: string?, configured: bool) → string*, *config.effectiveGithubProxy(value: string?, configured: bool, inMainlandChina: bool) → string*, *config.rewrite(proxy: string, url: url) → url?*
:  *config.toml*(5), *github\_proxy*. *normalizeGithubProxy* fails with *ERR\_PKG\_INVALID\_GITHUB\_PROXY* for an invalid value.
|  *async config.probe(proxy: string, host: Host) → bool*
:  *lip-tui*(1), "GitHub reachability".
|  *config.isMainlandChina(timeZone: string, locales: [string]) → bool*
:  *config.toml*(5), "Region", from the time zone and the locales that the *Environment* of the host gives.
|  *config.proxyFromEnvironment(url: url, getEnv: Environment) → url?*
:  *lip*(1), ENVIRONMENT, from the variables that *Environment.getEnv* gives.

*host*: the interfaces and types of the host, below:

[[ *Item*
:[ *Defined by*
|  *ProgressStage*, *ProgressUnit*, *Progress { id: string, stage: ProgressStage, package: string?, unit: ProgressUnit, current: int, total: int, done: bool }*
:  "Progress".
|  *HookConfirmation { identity: string, version: string, uninstall: bool, commands: [string] }*
:  A package that needs a confirmation (*lip-workspace*(7), "Confirming hook commands"), as the *Confirmer* of the host is asked.
|  *ArchiveReader*: *files() → [string]*, *async open(file: string) → bytes*
:  Read-only archive interface exchanged between the SDK and host interfaces (*AssetHandler*, *SourceProvider*).
|  *StreamArchiveReader* (extends *ArchiveReader*): *async openStream(file: string) → stream*
:  An optional *ArchiveReader* that gives the content of a file as a stream of the same bytes that *open* returns (Go *io.ReadCloser*, C# *System.IO.Stream*, Java *java.io.InputStream*), which the caller closes. Every *ArchiveReader* that an SDK gives implements it, and an SDK reads a host's *StreamArchiveReader* through *openStream*.
|  *AssetPlanRequest { workspace: path, packageIdentity: string, packageVersion: string, assetType: string, assetHint: string, archive: ArchiveReader, existingState: jsonObject? }*, *PlannedWrite { dest: string, sourceArchive: ArchiveReader?, sourceKey: string?, content: bytes?, owned: bool, skipIfExists: bool }*, *AssetPlanResult { writes: [PlannedWrite], state: jsonObject? }*, *PackageAssetState { identity: string, files: [string], assetTypes: [string], assetData: {string: jsonObject}? }*, *AssetFinalizeRequest { workspace: path, installed: [PackageAssetState], uninstalled: [PackageAssetState] }*, *FileWrite { path: string, content: bytes }*, *UnownedScanRequest { workspace: path, side: string, platform: string, installed: [PackageAssetState] }*, *AdoptedContent { id: string, version: string, name: string, assetType: string, label: string, manifest: bytes, contentPath: path, contentFileName: string, files: [string], assetData: {string: jsonObject}? }*
:  Request and response types of *AssetHandler* ("Host interfaces").
|  *SourceQuery { location: string, variant: string, side: string, platform: string, gameVersion: GameVersion? }*, *ProvidedVersion { version: string }*, *ProvidedPackage { manifest: bytes, archive: ArchiveReader?, localStore: bool, contentType: string?, name: string? }*
:  Request and response types of *SourceProvider* ("Host interfaces").
|  *Host { gameProvider: GameProvider?, commandRunner: CommandRunner?, reporter: Reporter?, confirmer: Confirmer?, assetHandler: AssetHandler?, sourceProvider: SourceProvider?, environment: Environment }*
:  The bundle of host interfaces passed to operations; in C#, *HostServices*.
|  *GameProvider*, *CommandRunner*, *Reporter*, *Confirmer*, *AssetHandler*, *SourceProvider*, *Environment*, *Unattended*
:  "Host interfaces" and "Unattended hosts".

*engine*: the workspace operations of either side (*lip-workspace*(7)).

[[ *Item*
:[ *Defined by*
|  *engine.open(workspace: path, options: EngineOptions, host: Host) → Engine*, *EngineOptions { side: "server" \| "client", platform: string, githubProxy: string?, legacyRoleVariants: bool, protectedDirs: [string], concurrent: bool }*
:  The environment of the operations (*lip-workspace*(7), "Environment and layout"); *legacyRoleVariants* reads role variants as an instance does (*lip-workspace*(7), "Role variants"); *protectedDirs* names workspace-relative root directories (such as *["mods"]* for LeviMC hosts) that *purge* globs and empty-directory cleanup never delete; *concurrent* (default *false*) lets operations on one workspace overlap ("Concurrent operations").
|  *OperationOptions { dryRun: bool, ignoreScripts: bool, noDependencies: bool }*
:  A dry run (*lip*(1), "Dry run"); running no hook command (*lip-workspace*(7), "Confirming hook commands"); installing or uninstalling the requested packages without their dependencies. Whether an installation or an update may install or upgrade the game is the host's answer to *Confirmer.confirmGame* (*lip-workspace*(7), "The game").
|  *async Engine.plan(requests: [string], update: bool) → [PlannedPackage]*, *PlannedPackage { identity: string, version: string, action: "install" \| "uninstall" \| "replace" \| "mark", fromToothJson: bool, game: GameVersion? }*
:  What an operation would do: the packages that step 3 of *lip-workspace*(7), "Carrying out an operation" decides on ("Planning").
|  *async Engine.install(requests: [string], options: OperationOptions)*, *async Engine.update(requests: [string], options: OperationOptions)*, *async Engine.uninstall(requests: [string], options: OperationOptions)*
:  *lip-install*(1), *lip-update*(1), *lip-uninstall*(1), as *lip-workspace*(7) defines them for the environment of the engine.
|  *SetupRequest { game: string?, build: "" \| "windows" \| "linux", loader: bool, loaderVersion: string?, extraRequests: [string] }*, *SetupPlan { packages: [PlannedPackage], leftOut: [string] }*, *async Engine.planSetup(request: SetupRequest) → SetupPlan*, *async Engine.setup(request: SetupRequest, options: OperationOptions)*
:  Single-transaction atomic workspace setup (*lip-setup*(1); "Workspace setup").
|  *async Engine.list() → InstalledList*, *InstalledList { explicit: [string], implicit: [string] }*
:  *lip-list*(1).
|  *async Engine.packages() → [InstalledPackage]*, *InstalledPackage { identity: string, id: string, variant: string, version: string, name: string?, description: string?, logo: string?, tags: [string], explicit: bool, ref: string, files: [string], assetData: {string: jsonObject}? }*
:  The installed packages, from the state file.
|  *async Engine.game() → GameVersion?*
:  The game of the workspace (*lip-workspace*(7), "The game").
|  *async Engine.hasJournal() → bool*, *async Engine.recover()*
:  *journal*(5), "Recovery".
|  *async Engine.adopt() → [string]*
:  *lip-workspace*(7), "Adoption": delegates unowned content discovery to *Host.assetHandler.scanUnowned*, stores each archive in *.lip/local* and records it in *state.json*; returns the adopted identities (empty when *Host.assetHandler* is absent).
|  *async Engine.readLocal(path: path) → LocalPackage*, *LocalPackage { id: string, version: string, name: string, type: string, manifest: bytes }*, *async Engine.store(package: LocalPackage) → path*
:  *lip-package*(7), "Content packages", "Local paths": reads a local content package through *Host.sourceProvider.readLocal* (failing with *ERR\_PKG\_LOCAL\_NOT\_A\_PACKAGE* when *Host.sourceProvider* is absent or returns absent), and keeps its archive at *<workspace>/.lip/local/<sha256>* ("Local content").
|  *async Engine.releaseLocalOwner(pathPrefix: string) → bool*
:  "Local package ownership".
|  *async Engine.cacheClean()*, *async Engine.cacheSize() → int*
:  *lip-cache*(1); the bytes of the files of the cache.

*Planning*

*Engine.plan* and *Engine.planSetup* decide which packages an operation installs, replaces, uninstalls and marks, and which game it installs, and return that without obtaining or validating assets: they download no asset, call no *AssetHandler.planInstall* and check no file conflict. They fail with *ERR\_PKG\_UNSUPPORTED\_ASSET* when a package to install has an asset type that is neither built in nor handled, and report to the *Reporter* the planned changes and the hook commands that would need a confirmation. A dry run (*OperationOptions.dryRun*) still obtains and validates every asset.

*Concurrent operations*

With *EngineOptions.concurrent*, several operations may run on one workspace at the same time, from one engine or from several. *tests/sdk/conformance/engine/concurrency.json* holds cases of it.

. *Preparing.* Before it takes the workspace lock, *Engine.install*, *Engine.update* or *Engine.setup* reads the state file, resolves its requests and downloads the assets that it expects to need into the cache. Preparing writes nothing in the workspace and calls neither *Confirmer* nor *AssetHandler* nor *GameProvider.install*; it may report progress. It is skipped when *.lip/journal* exists and no operation of the same process holds the lock. A failure while preparing is discarded; only cancellation ends the call.
. *Waiting.* Every operation that takes the workspace lock, *Engine.uninstall*, *Engine.adopt*, *Engine.recover* and *Engine.releaseLocalOwner* included, waits while another operation holds it. Operations of one process get it in the order in which they began to wait. Cancelling a waiting call fails it with *ERR\_PKG\_TASK\_CANCELLED*.
. *Carrying out.* Holding the lock, the operation reads the state file again and does every step of *lip-workspace*(7), "Carrying out an operation". It may reuse the version tags, package files and archives that preparing read.

Each operation stays one atomic transaction: a failure or cancellation undoes only its own changes, and the outcome of concurrent operations is that of some serial order of them. *SourceProvider* and *GameProvider.installed* may then be called from several threads at once. Without *concurrent*, an operation that finds the lock held fails at once with *ERR\_PKG\_WORKSPACE\_LOCKED*. Dry runs and *Engine.plan* take no lock either way.

*Workspace setup*

*Engine.planSetup* and *Engine.setup* carry out *lip-setup*(1) as a single atomic workspace transaction. Given a *SetupRequest*, the engine chooses the game version and loader version per *lip-setup*(1) ("The loader", "The game version"), resolves all kept explicitly-installed packages together with *extraRequests*, and identifies in *SetupPlan.leftOut* any incompatible explicitly-installed kept packages that cannot coexist with the requested game, loader and *extraRequests*. *Engine.planSetup* changes nothing and calls neither *Confirmer.confirmGame* nor *Confirmer.confirmHooks*. *Engine.setup* never prompts about *leftOut* packages: a host that asks the user before dropping incompatible kept packages calls *Engine.planSetup* first, confirms *leftOut* with the user, and only then calls *Engine.setup*. When *Engine.setup* needs to install or change the game, it asks *Confirmer.confirmGame* before changing anything and installs the game through *GameProvider.install* before the package transaction; when declined, it fails with *ERR\_PKG\_GAME\_VERSION\_UNSUPPORTED*, changing nothing. Hook commands follow *options.ignoreScripts* and *Confirmer.confirmHooks*, and *options.dryRun* changes nothing without calling *Confirmer*.

*Local package ownership*

*Engine.releaseLocalOwner(pathPrefix)* lets a host detach the state record of a locally-sourced content package owning files under *pathPrefix* (a workspace-relative */*-separated directory prefix, such as *"mods/MyMod/"*) before the host modifies or deletes those files on its own. *pathPrefix* must be non-empty, relative, without *..*, *\\* or U+0000, and must not target *.lip*. The *owner* is the single installed package that owns files below *pathPrefix* (*state.json*(5), *files*), compared as paths of the workspace are. It may be dropped only when it is an explicitly installed package from a local *file:* source, has no dependencies, no hook commands, no *preserve* or *purge*, owns no file outside *pathPrefix*, and is needed by no other installed package. The operation acquires the workspace lock and first recovers an interrupted operation (*journal*(5), "Recovery"). It returns *false* and changes nothing when *pathPrefix* is invalid, when the state file is that of another side or platform, or when the files below *pathPrefix* belong to more than one package or to an owner that may not be dropped. Otherwise it atomically writes the state file without the owner's record, prunes unreferenced files from *.lip/local* ("Local content"), touches no workspace file outside *.lip*, and returns *true* (including when no package owns *pathPrefix* or the workspace has no state file, in which case it writes nothing).

## Host interfaces

A host implements these interfaces, and gives them to the SDK; an SDK has no implementation of them other than the plain ones that their rows name.

[[ *Interface*
:[ *Members*
:[ *Is*
|  *GameProvider*
:  *async installed(workspace: path) → GameVersion?*; *async install(workspace: path, version: GameVersion, build: string, progress: Reporter, cancel)*
:  The game of a workspace (*lip-package*(7), "The game"): which one it has, and installing a game, or upgrading the one it has to another, *build* being the build hint (*""*, *"windows"* or *"linux"*). There is no member to uninstall the game: an SDK never removes it. *lip* provides the server; a launcher, the client.
|  *CommandRunner*
:  *async run(directory: path, command: string, env: {string: string}, output: Reporter, cancel) → int*
:  Running a hook command in a workspace and returning its exit code (*lip-workspace*(7), "Running programs"); *lip* runs it with *sh*, *cmd* or Wine.
|  *Reporter*
:  *info(message: string)*, *success(message: string)*, *warning(message: string)*, *error(message: string)*, *progress(record: Progress)*
:  Messages for people, and "Progress". It must be safe to call from several threads.
|  *Confirmer*
:  *async confirmHooks(packages: [HookConfirmation]) → bool*; *async confirmGame(current: GameVersion?, wanted: GameVersion) → bool*
:  Whether the user lets the hook commands of these packages run (*lip-workspace*(7), "Confirming hook commands"); and whether the game *current* of the workspace, or none, may be replaced by the game *wanted*, installed or upgraded (*lip-workspace*(7), "The game").
|  *AssetHandler*
:  *handles(assetType: string) → bool*; *async planInstall(request: AssetPlanRequest) → AssetPlanResult*; *async finalizeAssets(request: AssetFinalizeRequest) → [FileWrite]*; *async scanUnowned(request: UnownedScanRequest) → [AdoptedContent]*
:  Two-phase transactional handler for all non-built-in asset types (any *asset.type* other than *"self"* and *"zip"*, such as *"mcmod"*, *"mcpack"*, *"mcaddon"* and *"mcworld"*). *planInstall* runs during early validation (including dry runs) over the archive mounted by the SDK and returns *PlannedWrite* entries (subject to the SDK's atomic journal, ownership, override and *preserve* rules when *owned* is true) plus an optional JSON object persisted in *state.json* under *asset\_data[assetType]* (receiving any *existingState* accumulated by earlier assets of the same type in the same package). *finalizeAssets* runs once per operation inside the active transaction after all package uninstalls and installs and before commit (skipped on dry runs); returned *FileWrite* entries (such as *world\_behavior\_packs.json*) are written through the SDK's journal so any error rolls back the entire transaction. *scanUnowned* discovers unowned host-managed content during *Engine.adopt*. When a package entry has a non-built-in asset type and *AssetHandler* is absent or *handles* returns *false*, the operation fails early with *ERR\_PKG\_UNSUPPORTED\_ASSET*, changing nothing.
|  *SourceProvider*
:  *handlesLocation(location: string) → bool*; *async listVersions(query: SourceQuery) → [ProvidedVersion]*; *async readPackage(query: SourceQuery, version: string) → ProvidedPackage*; *async readLocal(path: path, side: string, platform: string) → ProvidedPackage?*
:  Provider for third-party remote sources (such as *curseforge.com/<project>*) and local content packages (such as *.mcmod*, *.mcpack*, *.mcaddon*, *.mcworld*). For any remote location where *handlesLocation* returns *true*, the SDK queries *listVersions* and *readPackage* instead of a git remote and records no *commit* in *state.json*. For local paths that the SDK does not recognize as a local package file (*\*.toml*), modpack file (*\*.mcmodpack*) or LeviMC package (*lip.toml* or *tooth.json* at root), the SDK calls *readLocal*; when it returns a *ProvidedPackage* with *localStore* true, the SDK stores its archive in *.lip/local/<sha256>* ("Local content").
|  *Environment*
:  *appName: string*, *userAgent: string*, *platform: string*, *configDir: path*, *cacheDir: path*, *dataDir: path*, *stateDir: path*, *timeZone: string*, *locales: [string]*, *proxyFor(url: url) → url?*, *getEnv(name: string) → string?*, *transport*
:  What the SDK knows of the system through its host: the name of the host in messages, the User-Agent of its HTTP requests, the platform of the system, the directories of *lip-userspace*(7) or those of the host, the time zone and the locales of the user, the proxy of the system, the environment variables, and the HTTP transport (Go *http.RoundTripper*, C# *HttpMessageHandler*, Java *okhttp3.OkHttpClient*, since Android API 28, the lowest that the Java SDK supports, has no *java.net.http*) that sends every HTTP request of the SDK.

*Unattended hosts*

When the host can ask nobody, its *Confirmer.confirmGame* answers *false*, unless the user accepted the license of the game beforehand, as *--accept-eula* does for *lip* (*lip-setup*(1), "The license"): the license is never accepted on nobody's behalf, and so such an operation fails with *ERR\_PKG\_GAME\_VERSION\_UNSUPPORTED* before anything changes, as that page requires of *lip*. Its *Confirmer.confirmHooks* answers as the host's setting to assume yes says: *lip* assumes yes when the command was given *-y* or standard input or standard error is not a terminal, and whether hook commands then run follows *run\_hooks* (*lip-workspace*(7), "Confirming hook commands"). An SDK that provides a ready-made confirmer for such a host names it *Unattended* in Go and C# and *UNATTENDED* in Java: its *confirmGame* answers *false*, and its *confirmHooks* answers *true*, as a host that assumes yes does; a host that does not assume yes answers *confirmHooks* with *false* itself.

An SDK computes no directory of the system, reads no environment variable, setting, registry or file of the system, runs no program and starts no process: it asks its host. It sends every HTTP request through *Environment.transport*, through the proxy that the variables of *lip*(1), ENVIRONMENT, as *Environment.getEnv* gives them, name, and otherwise through the one that *Environment.proxyFor* gives.

*Packages that an operation uninstalls*

An SDK asks its host nothing about the packages that an operation uninstalls or replaces, such as those that the update of a modpack drops, other than whether their hook commands may run (*Confirmer.confirmHooks*). A host that wants the user to see them shows them first, from *Engine.plan*.

*The game and the transaction*

When an installation or an update needs a game that the workspace does not have, the SDK asks *Confirmer.confirmGame* with the game it has, or none, and the game it needs; when the host agrees, it calls *GameProvider.install* before the operation starts to change the workspace, and otherwise fails with *ERR\_PKG\_GAME\_VERSION\_UNSUPPORTED*, changing nothing (*lip-workspace*(7), "The game"). Installing the game is not part of the atomicity of the operation: when the operation fails after *install* succeeded, the new game stays, and the state file records it. No operation removes the game: uninstalling packages, every one of them included, leaves the game, its files and its record.

## Effects

*protocol/effects.yaml* marks with *host (lip)* the entries that only *lip*, as a host, may use. An SDK uses only the other entries, and those only through its host as "Host interfaces" defines. It never reads a git repository of *github.com/LiteLDev/minecraft* or *github.com/LiteLDev/bds* (*lip-package*(7), "The game"); it learns the versions of the game only from levimc.org ("Game versions"), and those of every package from its source ("Version lists").

# SEE ALSO

*lip*(1), *lip-setup*(1), *config.toml*(5), *lip.toml*(5), *state.json*(5), *lip-protocol*(7), *lip-package*(7), *lip-workspace*(7), *lip-userspace*(7)
