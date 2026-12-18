lip-sdk(3)

# NAME

lip-sdk - the API of the lip SDKs for C#, Go and Java, in neutral terms

# SYNOPSIS

```
C#    dotnet add package Lip.Sdk              using Lip.Sdk.Catalog;
Go    go get github.com/LiteLDev/lip/sdk/go   import "github.com/LiteLDev/lip/sdk/go/catalog"
Java  com.github.LiteLDev.lip:lip-sdk         import org.levimc.lip.catalog.Catalog;
```

# DESCRIPTION

The lip SDKs for C# (*sdk/csharp*), Go (*sdk/go*) and Java (*sdk/java*) have one API. This page defines it in neutral terms: its modules, their operations and data types, its errors, its progress records and the interfaces of its host. *prot/sdk/csharp/*, *prot/sdk/go/* and *prot/sdk/java/* declare it in the language of each SDK, as "Spelling" defines (*lip-protocol*(7), "Interfaces"). What an operation does is what the page that this page names for it defines.

The three SDKs have the same capabilities: every item of this page is declared by all three, and an SDK declares no public item that this page lacks, other than the forms that its language requires of a type, such as releasing its resources (*Dispose*, *Close*), its text form (*ToString*, *String*) and its equality (*Equals*, *hashCode*). So *lip* and LeviLauncher could each be written on any of them.

## Terms

- *SDK*: One of the lip SDKs for C#, Go and Java.
- *host*: The program that embeds an SDK and gives it the interfaces of "Host interfaces": *lip*, which embeds the SDK for C#, and LeviLauncher and LeviLauncher for Android, the *launchers* (*lip-workspace*(7), "Workspaces of the client"). What depends on the system that the host runs on is done by the host, never by an SDK: an SDK is the part of the protocol that is the same on every system.
- *module*: A named group of items, such as *catalog*.
- *item*: An operation, a data type, a field, a constant or an interface of a module.
- *operation*: A function of a module, or a method of one of its data types.
- *I/O operation*: An operation that may read or write a file, the network or the host; marked *async* below. Every other operation is pure: it computes its result from its arguments alone.
- *absent*: The value of an optional field or result that has none.

## Notation

An operation is written *module.name(parameter: Type, ...) → Type*, a method *Type.name(...)*. *T?* is a *T* or absent; *[T]* a list of *T*, in its order; *{K: V}* a map from *K* to *V*; *string*, *bool*, *int* (a signed 64-bit integer), *number* (an IEEE 754 double), *bytes*, *path* (an absolute path of the local file system), *url* (an absolute URI) and *time* (an instant) are the plain types. An operation without *→* returns nothing. *"a" | "b"* is a string that is one of these.

A field is written *name: Type*. Its *JSON form*, where a data type has one, is a JSON <https://www.rfc-editor.org/info/rfc8259> object whose member of each field has the name of the field as written here, an absent field being left out.

## Spelling

Each SDK spells each item idiomatically, and keeps its words: the words of a name are the same in every language, only their case and the marks that the language requires differ. So the operation *catalog.search* is *catalog.Search* in Go, *Catalog.Search* (or *Catalog.SearchAsync*, an I/O operation) in C#, and *Catalog.search* in Java; the field *identifier* is *Identifier*, *Identifier* and *identifier()*.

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
|  *catalog*
:  *catalog*
:  *Lip.Sdk.Catalog*, *Catalog*
:  *org.levimc.lip.catalog*, *Catalog*
|  *curseforge*
:  *curseforge*
:  *Lip.Sdk.CurseForge*, *CurseForge*
:  *org.levimc.lip.curseforge*, *CurseForge*
|  *packagefile*
:  *packagefile*
:  *Lip.Sdk.PackageFile*, *PackageFile*
:  *org.levimc.lip.packagefile*, *PackageFile*
|  *engine*
:  *engine*
:  *Lip.Sdk.Engine*, *EngineFactory*
:  *org.levimc.lip.engine*, *EngineFactory*
|  *config*
:  *config*
:  *Lip.Sdk.Config*, *Config*
:  *org.levimc.lip.config*, *Config*
|  *modconfig*
:  *modconfig*
:  *Lip.Sdk.ModConfig*, *ModConfig*
:  *org.levimc.lip.modconfig*, *ModConfig*
|  *serverfiles*
:  *serverfiles*
:  *Lip.Sdk.ServerFiles*, *ServerFiles*
:  *org.levimc.lip.serverfiles*, *ServerFiles*
|  *modpack*
:  *modpack*
:  *Lip.Sdk.Modpack*, *Modpack*
:  *org.levimc.lip.modpack*, *Modpack*
|  *modorder*
:  *modorder*
:  *Lip.Sdk.ModOrder*, *ModOrder*
:  *org.levimc.lip.modorder*, *ModOrder*
|  *sources*
:  *sources*
:  *Lip.Sdk.Sources*, *Sources*
:  *org.levimc.lip.sources*, *Sources*
|  *host*
:  *host*
:  *Lip.Sdk.Host*, no static class: the module has no operation
:  *org.levimc.lip.host*, no class: the module has no operation

A few names would collide with the class, namespace or type of their module, or with a reserved word of Java, and so differ:

- The data type *PackageFile*, the package file as a document and its editor, is *packagefile.Document* in Go and *PackageFileDocument* in C# and Java, so that the class *PackageFile* holds the operations of the module.
- The class of the module *engine* is *EngineFactory* in C# and Java, so that the data type *Engine* keeps its name; in Go it is *engine.Engine*, and the operations are functions of the package.
- The data type *Host* of the module *host* is *HostServices* in C#, so that it does not collide with the namespace *Lip.Sdk.Host*; in Go it is *host.Host*, and in Java *org.levimc.lip.host.Host*.
- In Go, the operations *catalog.setupTarget*, *catalog.facets* and *packagefile.draft* are *catalog.FindSetupTarget*, *catalog.CollectFacets* and *packagefile.OpenDraft*, so that they do not collide with the structs *catalog.SetupTarget*, *catalog.Facets* and *packagefile.Draft* in the same package.
- In Java, fields whose names are reserved words of Java are spelled *isShort()* (for *short* on *DependencyKey*) and *pkg()* (for *package* on *Progress* and *PlanInput*).

Every other item is spelled as "Spelling" says.

## Errors

A failure of an operation has a *code*, one of the codes below, and a message for people, which is not defined here. The codes are stable: they keep their meaning in every release of a major version, and a host maps them to its own texts. *conformance/sdk/errors.json* holds failures with their codes.

[[ *Code*
:[ *The operation fails because*
|  *ERR\_PKG\_TASK\_CANCELLED*
:  it was cancelled ("Cancellation").
|  *ERR\_PKG\_INDEX\_TIMEOUT*
:  *index.json* of the catalogue was not received in time (*lip-catalog*(7), "Files").
|  *ERR\_PKG\_INDEX\_UNAVAILABLE*
:  *index.json* of the catalogue cannot be read, and the cache has none.
|  *ERR\_PKG\_NOT\_FOUND*
:  the catalogue has no file for that id (*lip-catalog*(7), "Files"), or no mod of it.
|  *ERR\_PKG\_VERSION\_NOT\_FOUND*
:  the version asked for is not a version of the package.
|  *ERR\_PKG\_QUERY\_FAILED*
:  whether the loader is installed cannot be told (*lip-catalog*(7), "Installing from the catalogue").
|  *ERR\_FETCH\_LL\_DB*
:  the loader list cannot be read (*lip-catalog*(7), "Compatibility of the client").
|  *ERR\_PKG\_GAME\_VERSION\_UNSUPPORTED*
:  the version does not run on the game of the workspace; or an operation needs a game that the workspace does not have, and no build of the game satisfies it or the host does not agree to install it (*lip-workspace*(7), "The game").
|  *ERR\_LL\_NO\_COMPATIBLE\_VERSION*
:  no loader choice exists.
|  *ERR\_LL\_VERSION\_UNSUPPORTED*
:  the loader that was asked for is not a loader choice.
|  *ERR\_PKG\_NO\_ANDROID\_BUILD*
:  the version has no client entry for the platform of the instance, an Android platform.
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
|  *ERR\_PKG\_OPERATION\_FAILED*
:  any other failure, such as a file of a workspace that cannot be written, a workspace operation that fails being undone (*lip-workspace*(7), "Atomicity").
|  *ERR\_MODCFG\_PATH*, *ERR\_MODCFG\_READ*, *ERR\_MODCFG\_PARSE*, *ERR\_MODCFG\_VALUE*, *ERR\_MODCFG\_WRITE*
:  a configuration file of a mod: its path is not one of the mod, it cannot be read, it cannot be parsed, a value is not valid, it cannot be written (*lip-tui*(1), "Configuration").

Every failure of an operation of this page has one of these codes, *ERR\_PKG\_OPERATION\_FAILED* when no other names it, except a failure of the host's own interfaces, which keeps the code or the error that the host gave; a host must not match the text of a message. The spellings *ERR\_PACKAGE\_NOT\_FOUND*, *ERR\_PACKAGE\_QUERY\_FAILED* and *ERR\_PACKAGE\_VERSION\_NOT\_FOUND* are retired: no SDK reports them.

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

Every value is counted from work done, never from the time spent. *conformance/sdk/progress.json* holds the fields, the stages and the units.

## Cancellation

Every I/O operation can be cancelled, as its language does it ("Spelling"). A cancelled operation fails with *ERR\_PKG\_TASK\_CANCELLED*; a workspace operation that is cancelled while it changes the workspace is undone (*lip-workspace*(7), "Atomicity").

## Local content

An SDK keeps the archive of a content package at *<workspace>/.lip/local/<sha256>* (*lip-workspace*(7), "Content packages"), and nowhere else.

## Dependency kinds

*ids.classifyDependency* classifies a key of *deps* with its value as *lip-package*(7), "Dependency kinds" defines, into a *DependencyKey*: *key* as written; *kind* its kind after a short key is expanded; *short* whether it was a short key; *expanded* the key after that expansion, *key* itself when it was not short; *id* the package id it depends on, *github.com/LiteLDev/minecraft* for every virtual key, *bds* included, absent for a fake or an ignored one; *variant* the variant of a normal key, *""* for the default one, absent otherwise; *buildHint* the build hint of a virtual key, its variant, *""* without one, absent otherwise; *canonical* the canonical form of a virtual key, *github.com/LiteLDev/minecraft* followed by *#* and its variant when it has one (*bds#linux* is *github.com/LiteLDev/minecraft#linux*, *BDS* is *github.com/LiteLDev/minecraft*), absent otherwise. Of the keys that start with *@*, only *@modpack* and *@library*, compared case-sensitively, with the value *"\*"*, are of the kind *"fake"*; every other one, whatever its value, *@Modpack* included, is of the kind *"ignored"*. An engine resolves only normal dependencies, asks the game provider of its host for the virtual ones ("The game and the transaction"), reads *@modpack* as the mark of a modpack and *@library* as that of a library, and ignores the ignored ones. By the transitional rule of *lip-package*(7), "Dependency kinds", an SDK reads every entry of a package whose id is one of *github.com/LiteLDev/LeviLamina*, *github.com/LiteLDev/CrashLogger*, *github.com/LiteLDev/bedrock-runtime-data*, *github.com/LiteLDev/PeEditor* and *github.com/LiteLDev/PreLoader*, compared as package ids are, as if it had *"@library" = "\*"*; the rule goes once their package files have it. *@library* is a mark only: no operation resolves, installs or orders packages by it. *conformance/ids/depkinds.json* holds keys with their kinds, and keys that are not valid.

## Game versions

*versions.parseGame* reads a build of the game as *lip-package*(7), "Game versions" defines, one rule for the server and the client, and *CatalogClient.gameVersions(side, platform)* gives the builds of the game of a side for a platform, in the order of their file, each as a *GameVersion*: for the side *"server"* the builds list (*lip-package*(7), "The server"), *server/win-x64* for the platform *"win-x64"* and *server/linux-x64* for *"linux-x64"*; for the side *"client"* the versions of the client (*lip-catalog*(7), "Versions of the client"). The SDK reads these files over HTTPS, as it reads the files of the catalogue (*lip-catalog*(7), "Files"). *conformance/versions/game.json* holds builds with their release and patch, and the builds and the versions of the real files.

## Version lists

The versions of a package are those of its source (*lip-package*(7), "Resolution"): of a remote repository, its version tags; of a project of CurseForge, its files (*lip-package*(7), "CurseForge"). So it is for the packages of *github.com/LiteLDev/* too, LeviLamina included: no package id has a rule of its own. Only the game, *github.com/LiteLDev/minecraft* and *github.com/LiteLDev/bds*, has its versions from levimc.org, those of its builds ("Game versions"), and no program reads a repository of it.

*CatalogClient.versionList(id)* is a read of the catalogue for a user interface: the *version* of each member of the *versions* of the file of the mod *id* (*lip-catalog*(7), "Files", "Members"), in its order; *ERR\_PKG\_NOT\_FOUND* when the catalogue has no file for it, and any other failure as *CatalogClient.detail* has. No operation resolves packages by it. *conformance/catalog/versionlist.json* holds files of the catalogue with the versions that they list.

## Modules

*ids*: package ids, package specs, dependency kinds and links.

[[ *Item*
:[ *Defined by*
|  *ids.isValidId(id: string) → bool*
:  *lip-package*(7), "Package ids". *conformance/package-id/cases.json*.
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
:  *lip-uri*(7), "Reading a link". Fails with *ERR\_PKG\_INVALID\_ARGUMENT* for a link that is not valid. *conformance/deeplink/cases.json*.
|  *ids.formatLink(link: DeepLink) → string*
:  *lip-uri*(7), "Writing a link".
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

*catalog*: the catalogue of levimc.org (*lip-catalog*(7)).

[[ *Item*
:[ *Defined by*
|  *CatalogOptions { baseUrl: url?, side: "server" \| "client", platform: string, maxAge: int }*; *catalog.open(options: CatalogOptions, host: Host) → CatalogClient*; *CatalogClient { baseUrl: url, side: "server" \| "client", platform: string, maxAge: int }*
:  A client of the catalogue for an environment, which keeps the files that it reads in the cache of its host (*lip-catalog*(7), "Files"); *baseUrl* defaults to *https://levimc.org/api/v5/mods/*, *maxAge* in seconds, 600 by default.
|  *async CatalogClient.load(refresh: bool) → CatalogIndex*, *CatalogIndex { packages: [Package], fetched: time, stale: bool }*
:  *index.json* and the files of its mods, as the client reads them; *stale* when a file was read from the cache because it could not be read again.
|  *async CatalogClient.detail(id: string) → Detail*
:  The file of the mod *id* (*ERR\_PKG\_NOT\_FOUND* without one).
|  *async CatalogClient.stats() → {string: Stats}*, *Stats { stars: int, downloads: int?, percentile: number, heat: int }*
:  *lip-catalog*(7), "Popularity". *conformance/catalog/heat.json*, *heat-edge.json*.
|  *async CatalogClient.versionList(id: string) → [string]*
:  "Version lists": the versions that the catalogue lists, for a user interface.
|  *async CatalogClient.gameVersions(side: string, platform: string) → [GameVersion]*
:  "Game versions". *conformance/mc/clientversions.json*.
|  *async CatalogClient.loaderList() → LoaderList*, *LoaderList { versions(game: string) → [string], games() → [string] }*
:  *lip-catalog*(7), "Compatibility of the client". *conformance/catalog/loaderlist.json*.
|  *Package { identifier: string, name: string, description: string, owner: string, url: string, license: string?, licenseFamily: string, tags: [string], side: [string], platform: [string], deps: {string: string}, stars: int, downloads: int?, percentile: number, heat: int, updated: string, created: string, requiredBy: int, kinds: [string], modpack: bool, games: Games?, versions: [string], variants: [Variant], preferredVariant: string, readmes: [Readme] }*
:  A mod as a client of the catalogue reads it (*lip-catalog*(7), "Members").
|  *Detail { id: string, name: string, description: string, owner: string, url: string, repository: string, license: string?, tags: [string], side: [string], platform: [string], deps: {string: string}, stars: int, downloads: int?, updated: string, created: string, requiredBy: int, kinds: [string], games: Games?, latest: DetailLatest?, dependencies: {string: DetailDependency}, versions: [DetailVersion], readmes: [Readme] }*, *DetailLatest { version: string, variant: string }*, *DetailDependency { id: string, name: string, owner: string, url: string }*
:  The file of a mod (*lip-catalog*(7), "Members").
|  *DetailVersion { version: string, format: int?, released: string, variants: {string: [Entry]}, games: Games?, clientBuilds: [string] }*, *Entry { side: string, platform: string, deps: {string: string} }*, *Games { server: [string]?, client: [string]? }*, *Readme { lang: string, text: string }*, *Variant { key: string, packageArgument: string, versions: [VariantVersion] }*, *VariantVersion { version: string, prerelease: bool, deps: {string: string}, loaderRanges: [string], gameRanges: [string], games: [string]?, modpack: bool }*
:  A version, an entry, *games*, a README, and an offered variant with its versions (*lip-catalog*(7), "Members", "Offered variants").
|  *catalog.search(packages: [Package], query: Query) → [Package]*, *Query { text: string, category: [string], gameVersions: [string], tags: Facet, license: [string], deps: [string], authors: [string], loaderVersion: string?, loaders: LoaderList?, sort: string }*, *Facet { include: [string], exclude: [string] }*
:  Search and filter, as levimc.org does; not defined here.
|  *catalog.sorts*: *"relevance"*, *"popularity"*, *"updated"*, *"newest"*
:  The orders of a search: that of *index.json*, "Popularity", *updated* and *created*, each the newest first.
|  *catalog.facets(packages: [Package]) → Facets*, *Facets { category: [string], gameVersions: [string], tags: [string], license: [LicenseFacet], deps: [string], authors: [string] }*, *LicenseFacet { family: string, ids: [string] }*, *catalog.featuredTags*, *FeaturedTag { id: string, aliases: [string], labels: {string: string} }*, *catalog.categories(package: Package) → [string]*, *catalog.licenseFamily(license: string) → string*
:  The values that a search can filter by: tags, featured tags with their labels (*"en"*, *"zh-Hans"*, *"zh-Hant"*), categories (*mod*, *modpack*, *addon*, *world* and *library*, from *kinds*, *lip-catalog*(7), "Members") and licence families; not defined here.
|  *catalog.offeredVariants(version: DetailVersion, side: string, platform: string) → [string]*
:  *lip-catalog*(7), "Offered variants". *conformance/catalog/offered.json*.
|  *catalog.installVariant(detail: Detail, version: string, variant: string) → string*, *catalog.legacyClientBase(variant: string) → string?*
:  *lip-catalog*(7), "Legacy client variants". *conformance/catalog/installvariant.json*.
|  *catalog.fits(version: DetailVersion, variant: string, game: GameVersion?, loader: string?) → bool*
:  *lip-catalog*(7), "Compatibility of the server". *conformance/catalog/compat.json*.
|  *catalog.runsOn(version: DetailVersion, variant: string, game: GameVersion, loaders: LoaderList?) → bool*
:  *lip-catalog*(7), "Compatibility of the client". *conformance/catalog/clientgame.json*.
|  *catalog.decide(input: PlanInput) → InstallPlan*
:  *lip-catalog*(7), "Installing from the catalogue": *PlanInput { variant: Variant, version: string?, game: GameVersion?, loaders: LoaderList?, loader: InstallState, package: InstallState, loaderVersion: string? }*, *InstallState { installed: bool, explicit: bool, version: string?, error: string? }*, *InstallPlan { version: string?, needsLoader: bool, loaderChoices: [string], loaderVersion: string?, loaderDowngrade: bool, action: "install" \| "upgrade" \| "downgrade" \| "mark" \| "reinstall", blocker: string? }*, *blocker* a code of "Errors".
|  *catalog.setupTarget(loaderRanges: [string], gameRanges: [string], loaders: LoaderList?, games: [GameVersion]) → SetupTarget?*, *SetupTarget { game: GameVersion, loader: string? }*
:  *lip-catalog*(7), "Setting up an instance"; and, for the side *"server"*, *lip-setup*(1), "The game version".

*curseforge*: CurseForge (*lip-package*(7), "CurseForge"; *lip-tui*(1), "CurseForge"). The host gives the API key.

[[ *Item*
:[ *Defined by*
|  *CurseForgeClient { apiKey: string }*; *curseforge.open(apiKey: string, host: Host) → CurseForgeClient*
:  A client of the API of CurseForge with the key that the host gives.
|  *async CurseForgeClient.packages(project: int) → [string]*
:  The versions of the packages that *curseforge.com/<project>* names.
|  *curseforge.fileVersion(fileId: int, releaseType: int) → string*, *curseforge.fileGroups(files: [CurseForgeFile]) → {int: [int]}*, *CurseForgeFile { id: int, fileName: string, releaseType: int, gameVersions: [string], fileDate: time }*
:  The version of a file, and the releases of files released together.
|  *CurseForgeFeed { items: [CurseForgeProject], total: int }*, *CurseForgeProject { id: string, name: string, summary: string, owner: string, tags: [string], gameVersions: [string], downloads: int?, updated: string, created: string, url: string }*; *async CurseForgeClient.browse(search: string?, sort: int, index: int) → CurseForgeFeed*
:  *lip-tui*(1), "CurseForge": pages of 50 projects, at most 10000.

*packagefile*: the package file and the state file.

[[ *Item*
:[ *Defined by*
|  *packagefile.parse(text: bytes) → PackageFile*, *PackageFile.serialize() → bytes*
:  *lip.toml*(5), templates rendered. *conformance/parse/*.
|  *PackageFile { format: int, id: string, version: string, info: Info?, variants: [VariantEntries] }*, *Info { name: string?, description: string?, tags: [string], logo: string? }*, *VariantEntries { name: string, entries: [Entry] }*, *Entry { side: string, platform: string, deps: [Dependency], modpack: bool, assets: [Asset], preserve: [string], purge: [string], hooks: Hooks }*, *Dependency { key: string, range: string }*, *Asset { type: string, urls: [string], src: string?, place: [Place] }*, *Place { src: string, dest: string }*, *Hooks { preInstall: [string], postInstall: [string], preUninstall: [string], postUninstall: [string] }*
:  *lip.toml*(5), "Keys".
|  *PackageFile.selectEntry(variant: string, side: string, platform: string) → Entry?*
:  *lip-package*(7), "Resolution", step 2.
|  *packagefile.readState(workspace: path) → StateFile?*, *StateFile { format: int, side: string, platform: string, game: StateGame?, packages: [StatePackage] }*, *StateGame { build: string, buildHint: "" \| "windows" \| "linux" }*, *StatePackage { manifest: PackageFile, variant: string, explicit: bool, ref: string, commit: string?, files: [string], hooksConfirmed: string?, overrides: [Override] }*, *Override { path: string, owner: string, backup: string, executable: bool }*
:  *state.json*(5); the JSON form of the state file has the member names of *state.json*(5) (*build\_hint*, *hooks\_confirmed*), not those of these fields.
|  *packagefile.stateFileName*, *packagefile.journalFileName*, *packagefile.lockFileName*
:  *.lip/state.json*, *.lip/journal*, *.lip/lock* (*lip-workspace*(7), "The .lip directory").
|  *async packagefile.init(directory: path, options: InitOptions) → PackageFile*, *InitOptions { id: string }*
:  *lip-pkg*(1), "lip pkg init".
|  *async packagefile.migrate(directory: path, answer: Asker) → PackageFile*, *Asker { askValid(question: string, validate: (string) → string?) → string?, note(note: string) }*
:  *lip-compatibility*(7), "lip pkg migrate". *conformance/migrate/derive.jsonl.gz*.
|  *packagefile.draft(text: bytes?) → Draft*, *Draft*, *Draft.check() → [Issue]*, *Draft.set(key: string, value: string?)*, *Draft.save() → bytes*, *Issue { key: string, message: string }*
:  The editor of a package file: *lip-tui*(1), "Package file". *draft* opens an existing *lip.toml* or a new draft when *text* is absent.

*engine*: the workspace operations of either side (*lip-workspace*(7)).

[[ *Item*
:[ *Defined by*
|  *engine.open(workspace: path, options: EngineOptions, host: Host) → Engine*, *EngineOptions { side: "server" \| "client", platform: string, githubProxy: string?, legacyRoleVariants: bool, bedrockLayout: BedrockLayout?, curseForgeApiKey: string? }*, *BedrockLayout { behaviorPacks: string, resourcePacks: string, skinPacks: string, worlds: string, worldsUnavailableReason: string?, targetWorlds: [string], activatesLevel: bool, unavailableReason: string? }*
:  The environment of the operations (*lip-workspace*(7), "Environment and layout"); *legacyRoleVariants* reads role variants as an instance does (*lip-workspace*(7), "Role variants"); *bedrockLayout* the directories of Bedrock content of an instance (when *targetWorlds* is non-empty, packs activate in those worlds; otherwise, when *activatesLevel* is true, the server world of *level-name* in *server.properties* activates); *curseForgeApiKey* the API key used when resolving *curseforge.com/<project>* packages (*lip-package*(7), "CurseForge").
|  *OperationOptions { dryRun: bool, ignoreScripts: bool, noDependencies: bool }*
:  A dry run (*lip*(1), "Dry run"); running no hook command (*lip-workspace*(7), "Confirming hook commands"); installing or uninstalling the requested packages without their dependencies. Whether an installation or an update may install or upgrade the game is the host's answer to *Confirmer.confirmGame* (*lip-workspace*(7), "The game").
|  *async Engine.plan(requests: [string], update: bool) → [PlannedPackage]*, *PlannedPackage { identity: string, version: string, action: "install" \| "uninstall" \| "replace" \| "mark", fromToothJson: bool, game: GameVersion? }*
:  What an operation would do: step 3 of *lip-workspace*(7), "Carrying out an operation".
|  *async Engine.install(requests: [string], options: OperationOptions)*, *async Engine.update(requests: [string], options: OperationOptions)*, *async Engine.uninstall(requests: [string], options: OperationOptions)*
:  *lip-install*(1), *lip-update*(1), *lip-uninstall*(1), as *lip-workspace*(7) defines them for the environment of the engine.
|  *SetupRequest { game: string?, build: "" \| "windows" \| "linux", loader: bool, loaderVersion: string?, extraRequests: [string] }*, *SetupPlan { packages: [PlannedPackage], leftOut: [string] }*, *async Engine.planSetup(request: SetupRequest) → SetupPlan*, *async Engine.setup(request: SetupRequest, options: OperationOptions)*
:  Single-transaction atomic workspace setup (*lip-setup*(1); "Workspace setup").
|  *async Engine.list() → InstalledList*, *InstalledList { explicit: [string], implicit: [string] }*
:  *lip-list*(1).
|  *async Engine.packages() → [InstalledPackage]*, *InstalledPackage { identity: string, id: string, variant: string, version: string, name: string?, description: string?, logo: string?, tags: [string], explicit: bool, ref: string, files: [string], worlds: [string] }*
:  The installed packages, from the state file.
|  *async Engine.game() → GameVersion?*
:  The game of the workspace (*lip-workspace*(7), "The game").
|  *async Engine.hasJournal() → bool*, *async Engine.recover()*
:  *journal*(5), "Recovery".
|  *async Engine.adopt() → [string]*
:  *lip-workspace*(7), "Adoption": the identities adopted.
|  *async engine.readLocal(path: path, side: string, platform: string) → LocalPackage*, *LocalPackage { id: string, version: string, name: string, type: string, manifest: bytes }*, *async Engine.store(package: LocalPackage) → path*
:  *lip-package*(7), "Content packages", "Local paths"; the archive kept as "Local content" says.
|  *async Engine.importLocalMod(path: path) → string*, *async Engine.releaseLocalMod(identity: string)*
:  Installing the content package of a local mod and uninstalling it, by the package argument of its archive in *.lip/local* (*lip-workspace*(7), "Content packages").
|  *async Engine.importModFolder(folder: string, directory: path, replace: (string) → bool) → bool*, *async Engine.releaseModFolder(folder: string) → bool*
:  "Mod folders".
|  *async Engine.cacheClean()*, *async Engine.cacheSize() → int*
:  *lip-cache*(1); the bytes of the files of the cache.

*Workspace setup*

*Engine.planSetup* and *Engine.setup* carry out *lip-setup*(1) as a single atomic workspace transaction. Given a *SetupRequest*, the engine chooses the game version and loader version per *lip-setup*(1) ("The loader", "The game version"), resolves all kept explicitly-installed packages together with *extraRequests*, and identifies in *SetupPlan.leftOut* any incompatible explicitly-installed kept packages that cannot coexist with the requested game, loader and *extraRequests*. *Engine.planSetup* changes nothing and calls neither *Confirmer.confirmGame* nor *Confirmer.confirmHooks*. *Engine.setup* never prompts about *leftOut* packages: a host that asks the user before dropping incompatible kept packages calls *Engine.planSetup* first, confirms *leftOut* with the user, and only then calls *Engine.setup*. When *Engine.setup* needs to install or change the game, it asks *Confirmer.confirmGame* before changing anything and installs the game through *GameProvider.install* before the package transaction; when declined, it fails with *ERR\_PKG\_GAME\_VERSION\_UNSUPPORTED*, changing nothing. Hook commands follow *options.ignoreScripts* and *Confirmer.confirmHooks*, and *options.dryRun* changes nothing without calling *Confirmer*.

*Mod folders*

*importModFolder* and *releaseModFolder* let a host treat the folder *mods/<folder>/* of a workspace as a mod that the user put there. *folder* must be one name: not empty, not *.* or *..*, and without */*, *\\* or U+0000. The *owner* of the folder is the one installed package that owns files below *mods/<folder>/* (*state.json*(5), *files*), compared as paths of the workspace are. It may be dropped only when it is an explicitly installed content package of a local mod (*lip-workspace*(7), "Content packages"): from a local path, its entry with one asset of type *"mcmod"*, no dependency, no hook command, no *preserve* or *purge*, owning no file outside *mods/<folder>/*, and needed by no other installed package. Each operation holds the workspace lock and first recovers an interrupted operation (*journal*(5), "Recovery"). It returns *false* and changes nothing when *folder* is not one name, when the state file is that of another side or platform, or when the files below the folder belong to more than one package or to an owner that may not be dropped.

*importModFolder* copies every file below *directory*, recursively, to *mods/<folder>/<relative path>*. A file that exists there is replaced only when *replace* answers *true* for its relative path, written with */*. When *mods/<folder>/manifest.json.close* exists, the mod is disabled and stays so: the file *manifest.json* of *directory* is written as *manifest.json.close*, which it always replaces, and a *mods/<folder>/manifest.json* that exists is deleted. In the same transaction (*lip-workspace*(7), "Atomicity") it writes the state file without the record of the owner, or, when the workspace has no state file, a new one of the side and platform of the engine. The files of the folder then belong to no package, and the next operation adopts them (*lip-workspace*(7), "Adoption"). It returns *true*.

*releaseModFolder* is called before the user deletes the whole folder. It writes the state file without the record of the owner, so that the state file records no file that is gone, and changes no file below *mods/*. It returns *true*: also when no package owns the folder, or the workspace has no state file; then it writes nothing.

In both, the archive of the dropped content package in *.lip/local* ("Local content") is no longer recorded as a source. Like every file of *.lip/local* that the state file does not record, it is deleted when an operation on the workspace completes, this one included (*lip-workspace*(7), "Content packages").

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

*modconfig*: the configuration files of mods (*lip-tui*(1), "Configuration", "Schemas").

[[ *Item*
:[ *Defined by*
|  *modconfig.files(modDirectory: path) → [string]*
:  The configuration files of a mod.
|  *async modconfig.read(source: SchemaSource, file: string) → ReadResult*, *async modconfig.check(source: SchemaSource, file: string, before: Node, after: Node, location: string) → CheckResult*, *async modconfig.save(source: SchemaSource, file: string, value: Node)*
:  Reading, validating and saving a file. *SchemaSource { modDirectory: path, host: Host }*; *Node { type: "object" \| "array" \| "string" \| "number" \| "boolean" \| "null", text: string, bool: bool, keys: [string], children: [Node] }*; *ReadResult { format: "json" \| "toml", value: Node, schemaRef: string?, schemaError: string?, report: Report? }*; *CheckResult { reason: string?, report: Report? }*; *Report { titles: {string: string}, descriptions: {string: string}, errors: {string: [Issue]} }*; *Issue { key: string, message: string }*.
|  *modconfig.edit(source: SchemaSource, file: string, read: ReadResult) → ConfigEditor*, *ConfigEditor { value: Node, report: Report? }*: *set(location: string, value: Node)*, *addMember(location: string, key: string)*, *addElement(location: string)*, *remove(location: string)*, *isReadOnly(location: string) → bool*
:  The changes that a user makes to a value; an invalid edit fails with *ERR\_MODCFG\_VALUE*.

*serverfiles*: the files of the server (*lip-tui*(1), "Configuration"). Pure text: they read and write no file.

[[ *Item*
:[ *Defined by*
|  *serverfiles.parseProperties(text: string) → ServerProperties*, *ServerProperties.get(key: string) → string?*, *ServerProperties.set(key: string, value: string)*, *ServerProperties.serialize() → string*
:  A *property* of *server.properties*; saving changes no other character.
|  *serverfiles.properties*: *PropertyType { key: string, type: "string" \| "bool" \| "int" \| "enum", values: [string] }*
:  The typed properties that the interface edits; not defined here.
|  *serverfiles.addPlayer(text: string, list: "allowlist" \| "permissions", player: Player) → string*, *serverfiles.removePlayer(text: string, list: "allowlist" \| "permissions", name: string) → string*, *Player { name: string, xuid: string?, permission: string? }*
:  Edits of *allowlist.json* and *permissions.json*.

*modpack*: modpacks (*lip-pkg*(1), "lip pkg export").

[[ *Item*
:[ *Defined by*
|  *Kind: "dependency" \| "mod" \| "behaviorPack" \| "resourcePack" \| "skinPack" \| "world" \| "config" \| "file"*; *ModpackItem { id: string, kind: Kind, name: string, detail: string?, size: int, files: [string], required: bool, owner: string? }*
:  What a modpack can hold. Remote package dependencies are items of kind *"dependency"* (*id* *"dependency:<identity>"*), marked *required* when they are the loader.
|  *PlanOptions { behaviorPacks: string, resourcePacks: string, skinPacks: string, worlds: string }*; *async modpack.plan(workspace: path, state: StateFile, game: GameVersion, options: PlanOptions?) → ModpackPlan*, *ModpackPlan { items: [ModpackItem], game: GameVersion, loader: string? }*
:  The content of the workspace and what it needs. Empty fields in *options* (or absent *options*) default to *behavior\_packs*, *resource\_packs*, *skin\_packs* and *worlds* below *workspace*.
|  *ModpackPlan.manifest(excluded: [string], meta: ModpackMeta, platform: string) → bytes*, *ModpackMeta { id: string, version: string, name: string, description: string }*
:  The package file of the modpack; its game dependency is written *github.com/LiteLDev/minecraft* (*lip-package*(7), "Dependency kinds"). The selection is the set of the ids of the items left out.
|  *async ModpackPlan.write(workspace: path, excluded: [string], meta: ModpackMeta, output: path, reporter: Reporter?)*
:  The archive of the modpack, reporting byte progress to *reporter* when provided.

*modorder*: the load order of mods (*lip-modorder*(5)). *conformance/modorder/cases.json*.

[[ *Item*
:[ *Defined by*
|  *async modorder.compute(instance: path, preferred: [string]?) → [string]*, *async modorder.write(instance: path, preferred: [string]?)*, *async modorder.load(instance: path) → [string]*, *modorder.legacyPreferred(modsDirectory: path) → [string]*
:  *lip-modorder*(5), "Writing", "Reading", "Preferred order".

*sources*: archives and git repositories (*lip-package*(7), "Terms", "Remote repositories").

[[ *Item*
:[ *Defined by*
|  *ArchiveSource*: *files() → [string]*, *async open(file: string) → bytes*; *sources.directory(path: path) → ArchiveSource*, *sources.zip(path: path) → ArchiveSource*
:  A directory archive and a ZIP archive.
|  *GitRemote { url: url, host: Host, githubProxy: string?, cache: ObjectCache? }*: *async listRefs(prefixes: [string]) → {string: string}*, *async listTree(commit: string) → [string]*, *async fetchBlobs(commit: string, paths: [string]) → {string: bytes}*
:  A git repository over HTTPS, Git protocol version 2, with the User-Agent *git/2.0 (<appName>)*, *<appName>* that of the *Environment* of the host. *listRefs* asks only for the refs that start with one of *prefixes* (*ls-refs*).
|  *ObjectCache*
:  The git objects that a *GitRemote* has fetched, kept in memory for the lifetime of the *ObjectCache*; it writes no file.

*host*: the interfaces and types of the host, below:

[[ *Item*
:[ *Defined by*
|  *ProgressStage*, *ProgressUnit*, *Progress { id: string, stage: ProgressStage, package: string?, unit: ProgressUnit, current: int, total: int, done: bool }*
:  "Progress".
|  *HookConfirmation { identity: string, version: string, uninstall: bool, commands: [string] }*
:  A package that needs a confirmation (*lip-workspace*(7), "Confirming hook commands"), as the *Confirmer* of the host is asked.
|  *Host { gameProvider: GameProvider?, commandRunner: CommandRunner?, reporter: Reporter?, confirmer: Confirmer?, environment: Environment }*
:  The bundle of host interfaces passed to operations; in C#, *HostServices*.
|  *GameProvider*, *CommandRunner*, *Reporter*, *Confirmer*, *Environment*, *Unattended*
:  "Host interfaces" and "Unattended hosts".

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

*prot/effects.yaml* marks with *host (lip)* the entries that only *lip*, as a host, may use. An SDK uses only the other entries, and those only through its host as "Host interfaces" defines. It never reads a git repository of *github.com/LiteLDev/minecraft* or *github.com/LiteLDev/bds* (*lip-package*(7), "The game"); it learns the versions of the game only from levimc.org ("Game versions"), and those of every package from its source ("Version lists").

# SEE ALSO

*lip*(1), *lip-setup*(1), *config.toml*(5), *lip.toml*(5), *state.json*(5), *lip-protocol*(7), *lip-package*(7), *lip-workspace*(7), *lip-catalog*(7), *lip-userspace*(7)
