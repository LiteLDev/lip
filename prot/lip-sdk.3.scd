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
:  the package *m*, *github.com/LiteLDev/lip/sdk/go/m*
:  the namespace *Lip.Sdk.M*
:  the package *org.levimc.lip.m*
|  operation *m.f* of a module
:  the function *f* of package *m*, in PascalCase
:  the static method *F* of the static class *M* of its namespace
:  the static method *f* of the final class *M* of its package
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
:  the catalogue has no mod of that id.
|  *ERR\_PKG\_VERSION\_NOT\_FOUND*
:  the version asked for is not a version of the package; or a package id below *github.com/LiteLDev/* has no file of the catalogue, and so no versions (*lip-package*(7), "Remote repositories").
|  *ERR\_PKG\_QUERY\_FAILED*
:  whether the loader is installed cannot be told (*lip-catalog*(7), "Installing from the catalogue").
|  *ERR\_FETCH\_LL\_DB*
:  the loader list cannot be read (*lip-catalog*(7), "Compatibility of the client").
|  *ERR\_PKG\_GAME\_VERSION\_UNSUPPORTED*
:  the version does not run on the game of the workspace.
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
|  *ERR\_MODCFG\_PATH*, *ERR\_MODCFG\_READ*, *ERR\_MODCFG\_PARSE*, *ERR\_MODCFG\_VALUE*, *ERR\_MODCFG\_WRITE*
:  a configuration file of a mod: its path is not one of the mod, it cannot be read, it cannot be parsed, a value is not valid, it cannot be written (*lip-tui*(1), "Configuration").

A failure that none of these names, such as a failure of a workspace operation (*lip-workspace*(7), "Atomicity"), has no code; a host must not match the text of its message. The spellings *ERR\_PACKAGE\_NOT\_FOUND*, *ERR\_PACKAGE\_QUERY\_FAILED* and *ERR\_PACKAGE\_VERSION\_NOT\_FOUND* are retired: no SDK reports them.

## Progress

An operation that reports progress reports *Progress* records to the *Reporter* of its host ("Host interfaces"):

[[ *Field*
:[ *Value*
|  *id: string*
:  The bar: records of the same *id* replace each other.
|  *stage: string*
:  What it measures, below.
|  *package: string?*
:  The package that it belongs to, as *<identity>@<version>*.
|  *unit: string*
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

*ids.classifyDependency* classifies a key of *deps* with its value as *lip-package*(7), "Dependency kinds" defines, into a *DependencyKey*: *key* as written; *kind* its kind after a short key is expanded; *short* whether it was a short key; *expanded* the key after that expansion, *key* itself when it was not short; *id* the package id it depends on, *github.com/LiteLDev/minecraft* for every virtual key, absent for the fake one; *variant* the variant of a normal key, *""* for the default one, absent otherwise; *buildHint* the build hint of a virtual key, absent otherwise. An engine resolves only normal dependencies, asks the game provider of its host for the virtual ones ("The game and the transaction"), and reads the fake one as the mark of a modpack. *conformance/ids/depkinds.json* holds keys with their kinds, and keys that are not valid.

## Game versions

*versions.parseGame* reads a build of the game as *lip-package*(7), "Game versions" defines, one rule for the server and the client, and *CatalogClient.gameVersions(side, platform)* gives the builds of the game of a side for a platform, in the order of their file, each as a *GameVersion*: for the side *"server"* the builds list (*lip-package*(7), "The server"), *server/win-x64* for the platform *"win-x64"* and *server/linux-x64* for *"linux-x64"*; for the side *"client"* the versions of the client (*lip-catalog*(7), "Versions of the client"). The SDK reads these files over HTTPS, as it reads the files of the catalogue (*lip-catalog*(7), "Files"). *conformance/versions/game.json* holds builds with their release and patch, and the builds and the versions of the real files.

## Version lists

*CatalogClient.versionList(id)*, and every operation that needs the versions of a package id below *github.com/LiteLDev/* (*lip-package*(7), "Remote repositories"), takes them from the file of the catalogue *https://levimc.org/api/v5/mods/<id>/index.json*: the *version* of each member of its *versions*, in its order, and nothing else. An id that the catalogue has no file for has no versions, and asking for a version of it fails with *ERR\_PKG\_VERSION\_NOT\_FOUND*. The SDK never lists the refs or the tags of a repository below *github.com/LiteLDev/* to learn its versions; it still obtains the archive of a version from the repository. The versions of an id of another owner are its version tags, even when the catalogue has a file for it. *github.com/LiteLDev/minecraft* and *github.com/LiteLDev/bds* have the versions of the game ("Game versions"). *conformance/catalog/versionlist.json* holds ids with where their versions come from.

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
:  "Dependency kinds". Fails, without a code, for a key that is not valid.
|  *DependencyKey { key: string, kind: "fake" | "virtual" | "normal", short: bool, expanded: string, id: string?, variant: string?, buildHint: string? }*
:  "Dependency kinds".
|  *ids.parseLink(link: string) → DeepLink* (fails without a code)
:  *lip-uri*(7), "Reading a link". *conformance/deeplink/cases.json*.
|  *ids.formatLink(link: DeepLink) → string*
:  *lip-uri*(7), "Writing a link".
|  *ids.isLink(argument: string) → bool*, *ids.linkFromArgs(arguments: [string]) → string?*
:  Whether an argument is a link of the scheme *levimc*; the link of an argument list *--uri <link>* or *<link>* (*lip*(1), OPTIONS).
|  *DeepLink { action: string, modulePath: string, version: string, variant: string, side: "server" | "client" | "" }*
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
|  *CatalogClient { baseUrl: url, side: "server" | "client", platform: string, maxAge: int }*; *catalog.open(options: CatalogClient, host: Host) → CatalogClient*
:  A client of the catalogue for an environment, which keeps the files that it reads in the cache of its host (*lip-catalog*(7), "Files"); *maxAge* in seconds, 600 by default.
|  *async CatalogClient.load(refresh: bool) → CatalogIndex*, *CatalogIndex { packages: [Package], fetched: time, stale: bool }*
:  *index.json* and the files of its mods, as the client reads them; *stale* when a file was read from the cache because it could not be read again.
|  *async CatalogClient.detail(id: string) → Detail*
:  The file of the mod *id* (*ERR\_PKG\_NOT\_FOUND* without one).
|  *async CatalogClient.stats() → {string: Stats}*, *Stats { stars: int, downloads: int?, percentile: number, heat: int }*
:  *lip-catalog*(7), "Popularity". *conformance/catalog/heat.json*, *heat-edge.json*.
|  *async CatalogClient.versionList(id: string) → [string]*
:  "Version lists".
|  *async CatalogClient.gameVersions(side: string, platform: string) → [GameVersion]*
:  "Game versions". *conformance/mc/clientversions.json*.
|  *async CatalogClient.loaderList() → LoaderList*, *LoaderList { versions(game: string) → [string], games() → [string] }*
:  *lip-catalog*(7), "Compatibility of the client". *conformance/catalog/loaderlist.json*.
|  *Package*
:  A mod as a client of the catalogue reads it (*lip-catalog*(7), "Members"): *identifier*, *name*, *description*, *owner*, *url*, *license*, *licenseFamily*, *tags: [string]*, *side: [string]*, *platform: [string]*, *deps: {string: string}*, *stars*, *downloads: int?*, *percentile*, *heat*, *updated*, *created*, *requiredBy*, *kinds: [string]*, *modpack: bool*, *games: Games?*, *versions: [string]*, *variants: [Variant]*, *preferredVariant*, *readmes: [Readme]*.
|  *Detail*, *DetailVersion*, *Entry*, *Games*, *Readme*, *Variant*
:  The file of a mod, a version, an entry, *games*, a README and an offered variant with its versions, with the members that *lip-catalog*(7), "Members" names, each a field of the same name.
|  *catalog.search(packages: [Package], query: Query) → [Package]*, *Query { text, category: [string], gameVersions: [string], tags: Facet, license: [string], deps: [string], authors: [string], loaderVersion: string?, sort }*, *Facet { include: [string], exclude: [string] }*
:  Search and filter, as levimc.org does; not defined here.
|  *catalog.sorts*: *"relevance"*, *"popularity"*, *"updated"*, *"newest"*
:  The orders of a search: that of *index.json*, "Popularity", *updated* and *created*, each the newest first.
|  *catalog.facets(packages: [Package]) → Facets*, *catalog.featuredTags*, *FeaturedTag { id, aliases: [string], labels: {"en" \| "zh-Hans" \| "zh-Hant": string} }*, *catalog.categories(package: Package) → [string]*, *catalog.licenseFamily(license: string) → string*
:  The values that a search can filter by: tags, featured tags with their labels, categories (*mod*, *modpack*, *addon*, *world*, from *kinds*) and licence families; not defined here.
|  *catalog.offeredVariants(version: DetailVersion, side: string, platform: string) → [string]*
:  *lip-catalog*(7), "Offered variants". *conformance/catalog/offered.json*.
|  *catalog.installVariant(detail: Detail, version: string, variant: string) → string*, *catalog.legacyClientBase(variant: string) → string?*
:  *lip-catalog*(7), "Legacy client variants". *conformance/catalog/installvariant.json*.
|  *catalog.fits(version: DetailVersion, variant: string, game: GameVersion?, loader: string?) → bool*
:  *lip-catalog*(7), "Compatibility of the server". *conformance/catalog/compat.json*.
|  *catalog.runsOn(version: DetailVersion, variant: string, game: GameVersion, loaders: LoaderList?) → bool*
:  *lip-catalog*(7), "Compatibility of the client". *conformance/catalog/clientgame.json*.
|  *catalog.decide(input: PlanInput) → InstallPlan*
:  *lip-catalog*(7), "Installing from the catalogue": *PlanInput { variant: Variant, version: string?, game: GameVersion?, loaders: LoaderList?, loader: InstallState, package: InstallState, loaderVersion: string? }*, *InstallState { installed: bool, explicit: bool, version: string?, error: string? }*, *InstallPlan { version, needsLoader, loaderChoices: [string], loaderVersion: string?, loaderDowngrade: bool, action: "install" | "upgrade" | "downgrade" | "mark" | "reinstall", blocker: string? }*, *blocker* a code of "Errors".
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
|  *CurseForgeFeed { items: [CurseForgeProject], total: int }*; *async CurseForgeClient.browse(search: string?, sort: int, index: int) → CurseForgeFeed*
:  *lip-tui*(1), "CurseForge": pages of 50 projects, at most 10000.

*packagefile*: the package file and the state file.

[[ *Item*
:[ *Defined by*
|  *packagefile.parse(text: bytes) → PackageFile*, *PackageFile.serialize() → bytes*
:  *lip.toml*(5), templates rendered. *conformance/parse/*.
|  *PackageFile { format, id, version, info: Info?, variants: [VariantEntries] }*, *Entry { side, platform, deps: [Dependency], modpack: bool, assets: [Asset], preserve: [string], purge: [string], hooks: Hooks }*, *Dependency { key, range }*, *Asset { type, urls: [string], src: string?, place: [Place] }*, *Hooks { preInstall, postInstall, preUninstall, postUninstall }*
:  *lip.toml*(5), "Keys".
|  *PackageFile.selectEntry(variant: string, side: string, platform: string) → Entry?*
:  *lip-package*(7), "Resolution", step 2.
|  *packagefile.readState(workspace: path) → StateFile?*, *StateFile { format, side, platform, game: StateGame?, packages: [StatePackage] }*, *StateGame { build: string, buildHint: string }*, *StatePackage { manifest, variant, explicit, ref, commit: string?, files: [string], hooksConfirmed: string?, overrides: [Override] }*, *Override { path, owner, backup, executable: bool }*
:  *state.json*(5); the JSON form of the state file has the member names of *state.json*(5) (*build\_hint*, *hooks\_confirmed*), not those of these fields.
|  *packagefile.stateFileName*, *packagefile.journalFileName*, *packagefile.lockFileName*
:  *.lip/state.json*, *.lip/journal*, *.lip/lock* (*lip-workspace*(7), "The .lip directory").
|  *async packagefile.init(directory: path, options: InitOptions) → PackageFile*
:  *lip-pkg*(1), "lip pkg init".
|  *async packagefile.migrate(directory: path, answer: Asker) → PackageFile*
:  *lip-compatibility*(7), "lip pkg migrate". *conformance/migrate/derive.jsonl.gz*.
|  *Draft*, *Draft.check() → [Issue]*, *Draft.set(key: string, value: string?)*, *Draft.save() → bytes*
:  The editor of a package file: *lip-tui*(1), "Package file".

*engine*: the workspace operations of either side (*lip-workspace*(7)).

[[ *Item*
:[ *Defined by*
|  *engine.open(workspace: path, options: EngineOptions, host: Host) → Engine*, *EngineOptions { side: "server" | "client", platform: string, githubProxy: string?, legacyRoleVariants: bool, bedrockLayout: BedrockLayout? }*
:  The environment of the operations (*lip-workspace*(7), "Environment and layout"); *legacyRoleVariants* reads role variants as an instance does (*lip-workspace*(7), "Role variants"); *bedrockLayout* the directories of Bedrock content of an instance.
|  *OperationOptions { dryRun: bool, ignoreScripts: bool, noDependencies: bool, mayChangeGame: bool }*
:  A dry run (*lip*(1), "Dry run"); running no hook command (*lip-workspace*(7), "Confirming hook commands"); installing or uninstalling the requested packages without their dependencies; and whether the operation may change the game (*lip-workspace*(7), "The game").
|  *async Engine.plan(requests: [string], update: bool) → [PlannedPackage]*, *PlannedPackage { identity, version, action: "install" \| "uninstall" \| "replace" \| "mark", fromToothJson: bool, game: GameVersion? }*
:  What an operation would do: step 3 of *lip-workspace*(7), "Carrying out an operation".
|  *async Engine.install(requests: [string], options: OperationOptions)*, *async Engine.update(requests: [string], options: OperationOptions)*, *async Engine.uninstall(requests: [string], options: OperationOptions)*
:  *lip-install*(1), *lip-update*(1), *lip-uninstall*(1), as *lip-workspace*(7) defines them for the environment of the engine.
|  *async Engine.list() → InstalledList*, *InstalledList { explicit: [string], implicit: [string] }*
:  *lip-list*(1).
|  *async Engine.packages() → [InstalledPackage]*, *InstalledPackage { identity, id, variant, version, name, description, logo, tags: [string], explicit: bool, ref, files: [string] }*
:  The installed packages, from the state file.
|  *async Engine.game() → GameVersion?*
:  The game of the workspace (*lip-workspace*(7), "The game").
|  *async Engine.hasJournal() → bool*, *async Engine.recover()*
:  *journal*(5), "Recovery".
|  *async Engine.adopt() → [string]*
:  *lip-workspace*(7), "Adoption": the identities adopted.
|  *async engine.readLocal(path: path, side: string, platform: string) → LocalPackage*, *LocalPackage { id, version, name, type, manifest: bytes }*, *async Engine.store(package: LocalPackage) → path*
:  *lip-package*(7), "Content packages", "Local paths"; the archive kept as "Local content" says.
|  *async Engine.importLocalMod(path: path) → string*, *async Engine.releaseLocalMod(identity: string)*
:  Installing the content package of a local mod and uninstalling it, by the package argument of its archive in *.lip/local* (*lip-workspace*(7), "Content packages").
|  *async Engine.cacheClean()*, *async Engine.cacheSize() → int*
:  *lip-cache*(1); the bytes of the files of the cache.
|  *HookConfirmation { identity, version, uninstall: bool, commands: [string] }*
:  A package that needs a confirmation (*lip-workspace*(7), "Confirming hook commands"), as the *Confirmer* of the host is asked.

*config*: the configuration (*config.toml*(5)).

[[ *Item*
:[ *Defined by*
|  *Scope: "user" \| "workspace"*; *config.open(host: Host, workspace: path?) → ConfigStore*
:  The configuration files of the two scopes, the user one below the config directory that the host gives.
|  *async ConfigStore.get(scope, key) → string?*, *list(scope) → [Setting]*, *set(scope, key, value)*, *delete(scope, key)*; *Setting { key, value: string? }*
:  *lip-config*(1).
|  *config.language*, *config.runHooks*, *config.restart*, *config.githubProxy*
:  The keys *language*, *run\_hooks*, *restart* and *github\_proxy*.
|  *config.normalizeGithubProxy(value: string) → string*, *config.isValidGithubProxy(value: string) → bool*, *config.describeGithubProxy(value: string?, configured: bool) → string*, *config.effectiveGithubProxy(value: string?, configured: bool, inMainlandChina: bool) → string*, *config.rewrite(proxy: string, url: url) → url?*
:  *config.toml*(5), *github\_proxy*.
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
|  *async modconfig.read(source: SchemaSource, file: string) → ReadResult*, *async modconfig.check(source, file, before: Node, after: Node, location: string) → CheckResult*, *async modconfig.save(source, file, value: Node)*
:  Reading, validating and saving a file. *SchemaSource { modDirectory: path, host: Host }*; *Node { type, text, bool, keys: [string], children: [Node] }*; *ReadResult { format, value: Node, schemaRef, schemaError: string?, report: Report? }*; *CheckResult { reason: string?, report: Report? }*; *Report { titles: {string: string}, descriptions: {string: string}, errors: {string: [Issue]} }*; *Issue { key, message }*.
|  *ConfigEditor*: *set(location, value: Node)*, *addMember(location, key)*, *addElement(location)*, *remove(location)*, *isReadOnly(location) → bool*
:  The changes that a user makes to a value.

*serverfiles*: the files of the server (*lip-tui*(1), "Configuration"). Pure text: they read and write no file.

[[ *Item*
:[ *Defined by*
|  *serverfiles.parseProperties(text: string) → ServerProperties*, *ServerProperties.get(key) → string?*, *ServerProperties.set(key, value)*, *ServerProperties.serialize() → string*
:  A *property* of *server.properties*; saving changes no other character.
|  *serverfiles.properties*: *PropertyType { key, type: "string" \| "bool" \| "int" \| "enum", values: [string] }*
:  The typed properties that the interface edits; not defined here.
|  *serverfiles.addPlayer(text: string, list: "allowlist" \| "permissions", player: Player) → string*, *serverfiles.removePlayer(text, list, name) → string*, *Player { name, xuid: string?, permission: string? }*
:  Edits of *allowlist.json* and *permissions.json*.

*modpack*: modpacks (*lip-pkg*(1), "lip pkg export").

[[ *Item*
:[ *Defined by*
|  *Kind: "mod" \| "behaviorPack" \| "resourcePack" \| "skinPack" \| "world" \| "config" \| "file"*; *ModpackItem { id, kind, name, detail: string?, size: int, files: [string], required: bool, owner: string? }*
:  What a modpack can hold.
|  *async modpack.plan(workspace: path, state: StateFile, game: GameVersion) → ModpackPlan*, *ModpackPlan { items: [ModpackItem], game: GameVersion, loader: string? }*
:  The content of the workspace and what it needs.
|  *ModpackPlan.manifest(excluded: [string], meta: ModpackMeta, platform: string) → bytes*, *ModpackMeta { id, version, name, description }*
:  The package file of the modpack; its game dependency is written *github.com/LiteLDev/minecraft* (*lip-package*(7), "Dependency kinds"). The selection is the set of the ids of the items left out.
|  *async ModpackPlan.write(workspace: path, excluded: [string], meta: ModpackMeta, output: path)*
:  The archive of the modpack.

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
|  *GitRemote { url: url, host: Host, githubProxy: string? }*: *async listRefs(prefixes: [string]) → {string: string}*, *async listTree(commit: string) → [string]*, *async fetchBlobs(commit: string, paths: [string]) → {string: bytes}*
:  A git repository over HTTPS, Git protocol version 2, with the User-Agent *git/2.0 (<appName>)*, *<appName>* that of the *Environment* of the host. *listRefs* asks only for the refs that start with one of *prefixes* (*ls-refs*).
|  *ObjectCache*
:  The git objects kept in the cache of the host (*lip-userspace*(7), "Cache").

*host*: the interfaces of the host, below, and *Host { gameProvider: GameProvider, commandRunner: CommandRunner, reporter: Reporter, confirmer: Confirmer, environment: Environment }*.

## Host interfaces

A host implements these interfaces, and gives them to the SDK; an SDK has no implementation of them other than the plain ones that their rows name.

[[ *Interface*
:[ *Members*
:[ *Is*
|  *GameProvider*
:  *async installed(workspace: path) → GameVersion?*; *async install(workspace: path, version: GameVersion, buildHint: string, progress: Reporter, cancel)*; *async uninstall(workspace: path, progress: Reporter, cancel)*
:  The game of a workspace (*lip-package*(7), "The game"): which one it has, installing a game, and uninstalling it. *lip* provides the server; a launcher, the client.
|  *CommandRunner*
:  *async run(directory: path, command: string, env: {string: string}, output: Reporter, cancel) → int*
:  Running a hook command in a workspace and returning its exit code (*lip-workspace*(7), "Running programs"); *lip* runs it with *sh*, *cmd* or Wine.
|  *Reporter*
:  *info(message: string)*, *success(message: string)*, *warning(message: string)*, *error(message: string)*, *progress(record: Progress)*
:  Messages for people, and "Progress". It must be safe to call from several threads.
|  *Confirmer*
:  *async confirmHooks(packages: [HookConfirmation]) → bool*
:  Whether the user lets the hook commands of these packages run (*lip-workspace*(7), "Confirming hook commands").
|  *Environment*
:  *appName: string*, *userAgent: string*, *platform: string*, *configDir: path*, *cacheDir: path*, *dataDir: path*, *stateDir: path*, *timeZone: string*, *locales: [string]*, *proxyFor(url: url) → url?*, *getEnv(name: string) → string?*, *transport*
:  What the SDK knows of the system through its host: the name of the host in messages, the User-Agent of its HTTP requests, the platform of the system, the directories of *lip-userspace*(7) or those of the host, the time zone and the locales of the user, the proxy of the system, the environment variables, and the HTTP transport (Go *http.RoundTripper*, C# *HttpMessageHandler*, Java *java.net.http.HttpClient*) that sends every HTTP request of the SDK.

An SDK computes no directory of the system, reads no environment variable, setting, registry or file of the system, runs no program and starts no process: it asks its host. It sends every HTTP request through *Environment.transport*, through the proxy that the variables of *lip*(1), ENVIRONMENT, as *Environment.getEnv* gives them, name, and otherwise through the one that *Environment.proxyFor* gives.

*The game and the transaction*

The SDK calls *GameProvider.install* when an operation installs the game or changes its version, before the operation starts to change the workspace, and *GameProvider.uninstall* when it uninstalls the game, after the operation completes (*lip-workspace*(7), "The game"). Neither is part of the atomicity of the operation: when the operation fails after *install* succeeded, the new game stays, and the state file records it.

## Effects

*prot/effects.yaml* marks with *host (lip)* the entries that only *lip*, as a host, may use. An SDK uses only the other entries, and those only through its host as "Host interfaces" defines. It never reads a git repository of *github.com/LiteLDev/minecraft* or *github.com/LiteLDev/bds* (*lip-package*(7), "The game"), and learns the versions of a package id below *github.com/LiteLDev/* only from levimc.org (*lip-package*(7), "Remote repositories").

# SEE ALSO

*lip*(1), *config.toml*(5), *lip.toml*(5), *state.json*(5), *lip-protocol*(7), *lip-package*(7), *lip-workspace*(7), *lip-catalog*(7), *lip-userspace*(7)
