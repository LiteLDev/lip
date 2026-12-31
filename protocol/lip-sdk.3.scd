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

The lip SDKs for C# (*sdk/csharp*), Go (*sdk/go*) and Java (*sdk/java*) have one API. This page defines it in neutral terms; *protocol/sdk/csharp/*, *protocol/sdk/go/* and *protocol/sdk/java/* declare it in each language ("Spelling"). What an operation does is what the page that this page names for it defines.

Every item of this page is declared by all three, and an SDK declares no public item that this page lacks, other than the forms that its language requires of a type, such as releasing its resources (*Dispose*, *Close*), its text form (*ToString*, *String*) and its equality (*Equals*, *hashCode*).

An SDK is the generic core of the package manager, the same on every system and for every host. What depends on the system, on the game or on the application belongs to the host: every asset type other than *"self"* and *"zip"*, third-party sources and local content packages, the catalogue (*lip-catalog*(7)), the files of mods and of the server, modpack export, the load order of mods (*lip-modorder*(5)) and the storage of the configuration.

## Terms

- *SDK*: One of the lip SDKs for C#, Go and Java.
- *host*: The program that embeds an SDK and gives it the interfaces of "Host interfaces": *lip*, LeviLauncher or LeviLauncher for Android.
- *module*: A named group of items, such as *engine*.
- *item*: An operation, a data type, a field, a constant or an interface of a module.
- *operation*: A function of a module, or a method of one of its data types.
- *I/O operation*: An operation that may read or write a file, the network or the host; marked *async* below. Every other operation computes its result from its arguments alone.
- *absent*: The value of an optional field or result that has none.

## Notation

An operation is written *module.name(parameter: Type, ...) → Type*, a method *Type.name(...)*. *T?* is a *T* or absent; *[T]* a list of *T*, in its order; *{K: V}* a map from *K* to *V*; *string*, *bool*, *int* (a signed 64-bit integer), *number* (an IEEE 754 double), *bytes*, *jsonObject* (an opaque UTF-8 JSON object: *json.RawMessage* in Go, *JsonElement* in C#, *String* in Java), *path* (an absolute path of the local file system), *url* (an absolute URI) and *time* (an instant) are the plain types. An operation without *→* returns nothing. *"a" | "b"* is a string that is one of these.

A data type whose fields are not listed here has those that *protocol/sdk/<language>/* declares for it, the same in the three. The *JSON form* of a data type, where it has one, is a JSON <https://www.rfc-editor.org/info/rfc8259> object with a member for each field, by its neutral name, an absent field being left out.

## Spelling

*protocol/sdk/<language>/* is the authority for the exact name and signature of every item in its language. Each SDK keeps the words of a name and spells them idiomatically: the operation *ids.parseSpec* is *ids.ParseSpec* in Go, *Ids.ParseSpec* in C# and *Ids.parseSpec* in Java.

[[ *Item*
:[ *Go*
:[ *C#*
:[ *Java*
|  module *m*
:  the package *m*
:  the namespace *Lip.Sdk.M*, its operations on the static class *M*
:  the package *org.levimc.lip.m*, its operations on the final class *M*
|  *async* operation
:  takes a *context.Context* first
:  is named *...Async*, returns a *Task* and takes a *CancellationToken* last
:  takes a *Cancel* last
|  failure
:  a last result *error*, an *\*lip.Error*
:  throws *LipException*
:  throws the checked *LipException*
|  *T?*
:  a pointer, or a second result *ok bool*
:  a nullable *T*
:  a *T* that may be *null*

An operation that never fails is declared without the failure. Options of an operation are a data type of their own in every SDK. These names differ from the rule, because they would collide with another name or a reserved word: *packagefile.PackageFile* is *Document* in Go and *PackageFileDocument* in C# and Java; the class of the module *engine* is *EngineFactory* in C# and Java; *host.Host* is *HostServices* in C#; and in Java *DependencyKey.short* is *isShort()* and *Progress.package* is *pkg()*.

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
:  recovering an interrupted operation fails (*lip-workspace*(7), "Atomicity", rule 5).
|  *ERR\_PKG\_INVALID\_ARGUMENT*
:  a package argument or a request is not valid (*lip*(1), "Package arguments"; *lip-package*(7), "Sources"), or a key, a scope or a value of the configuration is not valid (*lip-config*(1)).
|  *ERR\_PKG\_INVALID\_PACKAGE*
:  an archive is not a package, or its package file is not valid (*lip.toml*(5); *lip-package*(7), "Terms"), or a key of its *deps* is not valid (*lip-package*(7), "Dependency kinds").
|  *ERR\_PKG\_INVALID\_STATE*
:  the state file, or what *.lip* records of an interrupted operation, cannot be read (*state.json*(5)).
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
:  any other failure.

Every failure has one of these codes, except a failure of the host's own interfaces, which keeps the code or the error that the host gave. A host must not match the text of a message.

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

The archive of a content package is kept at *<workspace>/.lip/local/<sha256>* (*lip-workspace*(7), "Content packages"), and nowhere else.

## Dependency kinds

*ids.classifyDependency* classifies a key of *deps* with its value as *lip-package*(7), "Dependency kinds" defines, into a *DependencyKey*:

- *key*: the key as written; *short* whether it was a short key; *expanded* the key after its expansion, *key* itself when it was not short;
- *kind*: its kind after the expansion, *"fake"*, *"ignored"*, *"virtual"* or *"normal"*;
- *id*: the package id it depends on, *github.com/LiteLDev/minecraft* for every virtual key, absent for a fake or an ignored one;
- *variant*: the variant of a normal key, *""* for the default one, absent otherwise;
- *buildHint*: the variant of a virtual key, *""* without one, absent otherwise;
- *canonical*: for a virtual key, *github.com/LiteLDev/minecraft* followed by *#* and its variant when it has one, absent otherwise.

*tests/sdk/conformance/ids/depkinds.json* holds keys with their kinds, and keys that are not valid.

## Game versions

*versions.parseGame* reads a build of the game as *lip-package*(7), "Game versions" defines. The engine reads the builds list of its side over HTTPS (*lip-package*(7), "The server"; *lip-catalog*(7), "Versions of the client"). *tests/sdk/conformance/versions/game.json* holds cases.

## Version lists

The versions of a package are those of its source (*lip-package*(7), "Resolution"): the version tags of a git repository, or what *SourceProvider.listVersions* of the host returns.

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
|  *DependencyKey*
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
:  A git repository over HTTPS. *listRefs* gives only the refs that start with one of *prefixes*.
|  *ObjectCache*
:  What a *GitRemote* has fetched, kept for the lifetime of the *ObjectCache*; it writes no file.

*packagefile*: the package file and the state file.

[[ *Item*
:[ *Defined by*
|  *packagefile.parse(text: bytes) → PackageFile*, *PackageFile.serialize() → bytes*
:  *lip.toml*(5), templates rendered. *tests/sdk/conformance/parse/*.
|  *PackageFile*, *Info*, *VariantEntries*, *Entry*, *Dependency*, *Asset*, *Place*, *Hooks*
:  *lip.toml*(5), "Keys".
|  *PackageFile.selectEntry(variant: string, side: string, platform: string) → Entry?*
:  *lip-package*(7), "Resolution", step 2.
|  *packagefile.readState(workspace: path) → StateFile?*, *StateFile*, *StateGame*, *StatePackage*, *Override*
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
:  The configuration of the two scopes, as *Host.configProvider* stores it ("Configuration of the host"); without a *workspace*, only that of the user.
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
|  *ProgressStage*, *ProgressUnit*, *Progress*
:  "Progress".
|  *HookConfirmation { identity: string, version: string, uninstall: bool, commands: [string] }*
:  A package that needs a confirmation (*lip-workspace*(7), "Confirming hook commands"), as the *Confirmer* of the host is asked.
|  *ArchiveReader*: *files() → [string]*, *async open(file: string) → bytes*
:  An archive (*lip-package*(7), "Terms").
|  *StreamArchiveReader* (extends *ArchiveReader*): *async openStream(file: string) → stream*
:  An optional *ArchiveReader* that gives the content of a file as a stream of the same bytes that *open* returns, which the caller closes. Every *ArchiveReader* that an SDK gives is one.
|  *AssetPlanRequest*, *PlannedWrite*, *AssetPlanResult*, *PackageAssetState*, *AssetFinalizeRequest*, *FileWrite*, *UnownedScanRequest*, *AdoptedContent*
:  Request and response types of *AssetHandler* ("Host interfaces").
|  *SourceQuery*, *ProvidedVersion*, *ProvidedPackage*
:  Request and response types of *SourceProvider* ("Host interfaces").
|  *Host*
:  The interfaces of "Host interfaces", each but *Environment* optional, as passed to operations.
|  *GameProvider*, *CommandRunner*, *Reporter*, *Confirmer*, *AssetHandler*, *SourceProvider*, *ConfigProvider*, *Environment*, *Unattended*
:  "Host interfaces" and "Unattended hosts".

*engine*: the workspace operations of either side (*lip-workspace*(7)).

[[ *Item*
:[ *Defined by*
|  *engine.open(workspace: path, options: EngineOptions, host: Host) → Engine*, *EngineOptions { side: "server" \| "client", platform: string, githubProxy: string?, legacyRoleVariants: bool, protectedDirs: [string], concurrent: bool }*
:  The environment of the operations (*lip-workspace*(7), "Environment and layout"); *legacyRoleVariants* reads role variants as an instance does (*lip-workspace*(7), "Role variants"); *protectedDirs* names workspace-relative root directories (such as *["mods"]* for LeviMC hosts) that *purge* globs and empty-directory cleanup never delete; *concurrent* (default *false*) lets operations on one workspace overlap ("Concurrent operations").
|  *OperationOptions { dryRun: bool, ignoreScripts: bool, noDependencies: bool }*
:  A dry run (*lip*(1), "Dry run"); running no hook command (*lip-workspace*(7), "Confirming hook commands"); installing or uninstalling the requested packages without their dependencies.
|  *async Engine.plan(requests: [string], update: bool) → [PlannedPackage]*, *PlannedPackage { identity: string, version: string, action: "install" \| "uninstall" \| "replace" \| "mark", fromToothJson: bool, game: GameVersion? }*
:  What an operation would do: the packages that step 3 of *lip-workspace*(7), "Carrying out an operation" decides on ("Planning").
|  *async Engine.install(requests: [string], options: OperationOptions)*, *async Engine.update(requests: [string], options: OperationOptions)*, *async Engine.uninstall(requests: [string], options: OperationOptions)*
:  *lip-install*(1), *lip-update*(1), *lip-uninstall*(1), as *lip-workspace*(7) defines them for the environment of the engine.
|  *SetupRequest { game: string?, build: "" \| "windows" \| "linux", loader: bool, loaderVersion: string?, extraRequests: [string] }*, *SetupPlan { packages: [PlannedPackage], leftOut: [string] }*, *async Engine.planSetup(request: SetupRequest) → SetupPlan*, *async Engine.setup(request: SetupRequest, options: OperationOptions)*
:  *lip-setup*(1), as "Workspace setup" says.
|  *async Engine.list() → InstalledList*, *InstalledList { explicit: [string], implicit: [string] }*
:  *lip-list*(1).
|  *async Engine.packages() → [InstalledPackage]*, *InstalledPackage*
:  The installed packages, from the state file.
|  *async Engine.game() → GameVersion?*
:  The game of the workspace (*lip-workspace*(7), "The game").
|  *async Engine.hasJournal() → bool*, *async Engine.recover()*
:  Whether an interrupted operation needs recovery, and recovering it (*lip-workspace*(7), "Atomicity", rule 5).
|  *async Engine.adopt() → [string]*
:  *lip-workspace*(7), "Adoption"; the identities adopted, none without an *AssetHandler*.
|  *async Engine.readLocal(path: path) → LocalPackage*, *LocalPackage { id: string, version: string, name: string, type: string, manifest: bytes }*, *async Engine.store(package: LocalPackage) → path*
:  Reads a local content package as *SourceProvider.readLocal* gives it (*lip-package*(7), "Local paths"), failing with *ERR\_PKG\_LOCAL\_NOT\_A\_PACKAGE* when it gives none; and keeps its archive ("Local content").
|  *async Engine.releaseLocalOwner(pathPrefix: string) → bool*
:  "Local package ownership".
|  *async Engine.cacheClean()*, *async Engine.cacheSize() → int*
:  *lip-cache*(1); the bytes of the files of the cache.

*Configuration of an operation*

*Engine.plan*, *Engine.install*, *Engine.update*, *Engine.uninstall*, *Engine.planSetup* and *Engine.setup* follow the user configuration as it is when they start; the other operations do not read it. When it cannot be read, they fail, changing nothing.

- *github\_proxy*: *EngineOptions.githubProxy* takes its place when it is present, *""* being direct. When it is absent, GitHub requests are sent as *config.toml*(5), *github\_proxy* defines, or directly when *Host.configProvider* is absent.
- *run\_hooks*: with *false*, no hook command runs, as with *ignoreScripts*.

*Planning*

*Engine.plan* and *Engine.planSetup* return which packages an operation installs, replaces, uninstalls and marks, and which game it installs, without changing the workspace or calling *Confirmer*. They download no asset, call no *AssetHandler.planInstall* and check no file conflict. They fail with *ERR\_PKG\_UNSUPPORTED\_ASSET* when a package to install has an asset type that is neither built in nor handled, and report to the *Reporter* the planned changes and the hook commands that would need a confirmation. A dry run (*OperationOptions.dryRun*) still obtains and validates every asset.

*Concurrent operations*

With *EngineOptions.concurrent*, several operations may run on one workspace at the same time, from one engine or from several. *tests/sdk/conformance/engine/concurrency.json* holds cases of it.

. *Preparing.* Before it takes the workspace lock, *Engine.install*, *Engine.update* or *Engine.setup* resolves its requests and downloads the assets that it expects to need into the cache, so that downloads of several operations overlap. Preparing writes nothing in the workspace and calls neither *Confirmer* nor *AssetHandler* nor *GameProvider.install*; it may report progress. It is skipped when an interrupted operation needs recovery. A failure while preparing is discarded; only cancellation ends the call.
. *Waiting.* Every operation that takes the workspace lock, *Engine.uninstall*, *Engine.adopt*, *Engine.recover* and *Engine.releaseLocalOwner* included, waits while another operation holds it. Operations of one process get it in the order in which they began to wait. Cancelling a waiting call fails it with *ERR\_PKG\_TASK\_CANCELLED*.
. *Carrying out.* Holding the lock, the operation decides again from the state file as it is then.

Each operation stays atomic by itself: a failure or cancellation undoes only its own changes, and the outcome of concurrent operations is that of some serial order of them. *SourceProvider* and *GameProvider.installed* may be called from several threads at once. Without *concurrent*, an operation that finds the lock held fails at once with *ERR\_PKG\_WORKSPACE\_LOCKED*. Dry runs and *Engine.plan* take no lock either way.

*Workspace setup*

*Engine.planSetup* and *Engine.setup* carry out *lip-setup*(1) for a *SetupRequest* as one operation. *SetupPlan.leftOut* names the explicitly installed packages that cannot stay with the requested game, loader and *extraRequests*. *Engine.setup* never asks about them: a host that wants the user to decide calls *Engine.planSetup* first.

*Local package ownership*

*Engine.releaseLocalOwner(pathPrefix)* removes the record of the content package that owns the files below *pathPrefix*, a directory such as *"mods/MyMod/"*, so that the host may change or delete those files itself. It touches no file outside *.lip*. The *owner* is the single installed package that owns files below *pathPrefix*, compared as paths of the workspace are. It may be dropped only when it is explicitly installed from a local *file:* source, has no dependencies, hook commands, *preserve* or *purge*, owns no file outside *pathPrefix*, and is needed by no other installed package. The operation takes the workspace lock and first recovers an interrupted operation. It returns *false*, changing nothing, when *pathPrefix* is empty, absolute, contains *..*, *\\* or U+0000 or names *.lip*, when the state file is that of another side or platform, or when the files belong to several packages or to an owner that may not be dropped; otherwise *true*, also when there is no owner or no state file.

## Host interfaces

A host implements these interfaces, and gives them to the SDK.

[[ *Interface*
:[ *Members*
:[ *Is*
|  *GameProvider*
:  *async installed(workspace: path) → GameVersion?*; *async install(workspace: path, version: GameVersion, build: string, progress: Reporter, cancel)*
:  The game of a workspace (*lip-package*(7), "The game"): which one it has, and installing a game, or upgrading the one it has to another, *build* being the build hint (*""*, *"windows"* or *"linux"*).
|  *CommandRunner*
:  *async run(directory: path, command: string, env: {string: string}, output: Reporter, cancel) → int*
:  Running a hook command in a workspace and returning its exit code (*lip-workspace*(7), "Running programs").
|  *Reporter*
:  *info(message: string)*, *success(message: string)*, *warning(message: string)*, *error(message: string)*, *progress(record: Progress)*
:  Messages for people, and "Progress". It must be safe to call from several threads.
|  *Confirmer*
:  *async confirmHooks(packages: [HookConfirmation]) → bool*; *async confirmGame(current: GameVersion?, wanted: GameVersion) → bool*
:  Whether the user lets the hook commands of these packages run (*lip-workspace*(7), "Confirming hook commands"); and whether the game *current* of the workspace, or none, may be replaced by the game *wanted*, installed or upgraded (*lip-workspace*(7), "The game").
|  *AssetHandler*
:  *handles(assetType: string) → bool*; *async planInstall(request: AssetPlanRequest) → AssetPlanResult*; *async finalizeAssets(request: AssetFinalizeRequest) → [FileWrite]*; *async scanUnowned(request: UnownedScanRequest) → [AdoptedContent]*
:  Handles the asset types other than *"self"* and *"zip"*. *planInstall* runs before the operation changes anything (including in a dry run) and returns the writes of the asset, which are subject to the atomicity of the operation and, when *owned* is true, to its ownership, override and *preserve* rules, plus an optional JSON object persisted in *state.json* under *asset\_data[assetType]* (*existingState* being what earlier assets of the same type in the same package gave). *finalizeAssets* runs once per operation, after all packages were uninstalled and installed and before the operation commits (not in a dry run); the *FileWrite* entries it returns, such as *world\_behavior\_packs.json*, are undone with the operation. *scanUnowned* finds unowned content for *Engine.adopt*.
|  *SourceProvider*
:  *handlesLocation(location: string) → bool*; *async listVersions(query: SourceQuery) → [ProvidedVersion]*; *async readPackage(query: SourceQuery, version: string) → ProvidedPackage*; *async readLocal(path: path, side: string, platform: string) → ProvidedPackage?*
:  The remote sources that are no git repository, such as *curseforge.com/<project>*, and the local paths that the SDK reads no package from (*lip-package*(7), "Local paths"). A location that *handlesLocation* accepts is read through *listVersions* and *readPackage*, and its packages have no commit. The archive of a *ProvidedPackage* of *readLocal* with *localStore* is kept as "Local content" says.
|  *ConfigProvider*
:  *async get(workspace: path?, key: string) → string?*; *async list(workspace: path?) → {string: string}*; *async set(workspace: path?, key: string, value: string)*; *async delete(workspace: path?, key: string)*
:  The configuration as the host stores it: that of the user when *workspace* is absent, and otherwise that of the workspace *workspace* ("Configuration of the host"). *get* returns absent for a key without a stored value, and *delete* of such a key succeeds. It must be safe to call from several threads.
|  *Environment*
:  *appName: string*, *userAgent: string*, *platform: string*, *cacheDir: path*, *dataDir: path*, *stateDir: path*, *timeZone: string*, *locales: [string]*, *proxyFor(url: url) → url?*, *getEnv(name: string) → string?*, *transport*
:  What the SDK knows of the system through its host: the name of the host in messages, the User-Agent of its HTTP requests, the platform of the system, the directories of *lip-userspace*(7) or those of the host, the time zone and the locales of the user, the proxy of the system, the environment variables, and the HTTP transport that sends every HTTP request of the SDK.

*Configuration of the host*

An SDK reads and changes the configuration only through *Host.configProvider*; it uses no configuration file. The keys, their scopes, values and defaults are those of *config.toml*(5), a boolean being *"true"* or *"false"*.

- A key that is not one of the scope, a value that is not valid, and the workspace scope without a workspace fail before the *ConfigProvider* is called: with *ERR\_PKG\_INVALID\_GITHUB\_PROXY* for a value of *github\_proxy*, and otherwise with *ERR\_PKG\_INVALID\_ARGUMENT*.
- A stored value that is not valid counts as none, and the *Reporter* gets a warning that names the key and not the value. Stored keys that are not keys of the scope are ignored.
- When *Host.configProvider* is absent, no key has a stored value, and *ConfigStore.set* and *ConfigStore.delete* fail with *ERR\_PKG\_OPERATION\_FAILED*.

*tests/sdk/conformance/config/cases.json* holds these cases, and those of *github\_proxy* in "Configuration of an operation".

*Unattended hosts*

When the host can ask nobody, its *Confirmer.confirmGame* answers *false*, unless the user accepted the license of the game beforehand (*lip-setup*(1), "The license"), and its *Confirmer.confirmHooks* answers as its setting to assume yes says. The ready-made confirmer of an SDK, *Unattended* in Go and C# and *UNATTENDED* in Java, answers *false* to *confirmGame* and *true* to *confirmHooks*.

An SDK computes no directory of the system, reads no environment variable, setting, registry or file of the system, runs no program and starts no process: it asks its host. It sends every HTTP request through *Environment.transport*, with the proxy that *lip*(1), ENVIRONMENT names, and otherwise the one that *Environment.proxyFor* gives.

An SDK asks its host nothing about the packages that an operation uninstalls or replaces, other than whether their hook commands may run. A host that wants the user to see them shows them first, from *Engine.plan*.

## Effects

An SDK uses only the entries of *protocol/effects.yaml* that are not marked *host (lip)*, and those only through its host ("Host interfaces").

# SEE ALSO

*lip*(1), *lip-setup*(1), *config.toml*(5), *lip.toml*(5), *state.json*(5), *lip-protocol*(7), *lip-package*(7), *lip-workspace*(7), *lip-userspace*(7)
