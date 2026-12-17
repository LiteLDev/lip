// The public API of the Go SDK of lip: this file is normative. It declares
// every exported identifier of this package that the SDK promises, with its
// exact signature; an identifier of the package that is not declared here is
// not part of the API. What the declarations do is defined by the other pages
// of prot/, which the doc comments name.
//
// This is an interface stub, not code: every function and method body is
// { panic("stub") }, struct types list only their exported fields, and this
// file is not part of any Go build (prot/ has no go.mod).
// Package lip is the Go SDK of lip: the package format, the operations on a
// workspace (install, update, uninstall, list), the catalogue of levimc.org,
// modpacks, the load order of mods, the configuration files of mods and of
// lip, and levimc:// links. What the SDK does is what the lip protocol
// (prot/lip-protocol.7.scd and the pages it names) defines.
//
// The API is what the clients of the SDKs of lip need, by capability; the
// three SDKs (C#, Go, Java) provide the same capabilities. This package holds
// the error codes (Code*); the rest of the API is in its sub-packages, each
// with its own file next to this one:
//
//	engine        install, update, uninstall, list, plan and the cache of one
//	              workspace (Engine); the hook policy; CurseForge files
//	report        Progress: the progress bars the SDK gives host.Reporter
//	config        config.toml of both scopes (Store), the region rule
//	              (IsMainlandChina), the GitHub proxy choice and the
//	              reachability check of GitHub (ProbeGithub)
//	githubproxy   requests to GitHub through the GitHub proxy
//	catalog       the catalogue of levimc.org: client, cache, search,
//	              popularity, compatibility, the loader list, the versions
//	              of the game, setting up an instance, install plans, the
//	              mods of an instance in the catalogue
//	localcontent  local paths (LocalPackageArgument), content packages of
//	              mods, packs, add-ons and worlds
//	modpack       planning and writing modpacks
//	modorder      the load order of mods (prot/lip-modorder.5.scd)
//	modconfig     reading, checking, editing (Editor) and writing the
//	              configuration files of mods
//	serverfiles   server.properties and the player lists of the server
//	deeplink      levimc:// links
//	ids           dependency kinds (fake, short, virtual, normal), the game
//	              (MinecraftID and its alias BDSID), where versions are listed
//	versions      versions of the game (ParseGame), comparing versions
//	curseforge    CurseForge with the host's API key: the browsing feed,
//	              projects, file versions and groups
//	ref           package sources: ParsePackageSpec, PackageKey, Identity
//	packagefile   the package file and the state file, lip pkg init and
//	              lip pkg migrate, and the editor of a package file
//	pkgmodel      asset types and helpers of package ids
//	host          the host interfaces: Environment, Reporter, Confirmer,
//	              CommandRunner, GameProvider (below)
//	dirs, httpclient, gitproto
//	              the settings of the application (below)
//	archive, install, txn
//	              types and errors that the API above takes or returns
//
// # Versions
//
// The module path is github.com/LiteLDev/lip/sdk/go, a subdirectory of the
// lip repository, so its versions are the tags sdk/go/vX.Y.Z. They have the
// same version numbers as lip: the SDK of lip vX.Y.Z is the tag
// sdk/go/vX.Y.Z, made by the release of lip. A plain vX.Y.Z tag is not a
// version of this module. From version 2 on, the module path ends in /v2.
// The module needs Go 1.25 or later.
//
// # Settings of the application
//
// The SDK has no platform code: the application (the host) gives it the
// directories, the time zone and the locales of the user, the proxy and the
// HTTP transport through a host.Environment (lip-sdk(3), "Host interfaces").
// host.SetEnvironment, host.SetAppName and gitproto.SetUserAgent are
// process-wide: each one applies to every use of the SDK in the process,
// including other libraries that use it, and none can be scoped to one
// engine or client. Call each of them once at start-up, before the SDK does
// anything, and do not change them afterwards:
//
//	func init() {
//		host.SetEnvironment(myEnvironment{}) // CacheDir: <cache>/dirs.PackagesDirName
//		host.SetAppName("MyLauncher")
//		gitproto.SetUserAgent("git/2.0 (MyLauncher)")
//	}
//
// httpclient.Transport, the transport of the SDK's own HTTP clients, is the
// Environment's, or Go's with the Environment's proxy (httpclient.Proxy); a
// host that follows the proxy variables of lip(1), ENVIRONMENT, uses
// httpclient.EnvProxy in its Environment.ProxyFor. When dirs.CacheDir is ""
// (the host gives no cache directory), what needs the cache fails with
// dirs.ErrNoCacheDir.
//
// The catalogue client takes the HTTP client of the application
// (catalog.NewClientWithHTTP) and the environment that packages are offered
// for (catalog.Client.Side, catalog.Client.Platform); the catalogue keeps no
// mutable platform of its own.
//
// # Error codes
//
// Every failure of an operation has an error code, one of the constants
// Code* of this package (prot/lip-sdk.3.scd, "Errors";
// conformance/sdk/errors.json), CodeOperationFailed when no other names it.
// The codes are stable: they keep their meaning in every release of this
// major version, and the launchers map them to their own texts. The code of
// a failure is:
//
//	engine.CodeOf(err)                of an error of an operation of the
//	                                  engine (Engine and its methods)
//	the text of the error value, or   catalog.ErrIndexTimeout,
//	its first word before ": "        catalog.ErrIndexUnavailable,
//	                                  catalog.ErrPackageNotFound,
//	                                  catalog.ErrVersionNotFound,
//	                                  localcontent.ErrLocalNotFound,
//	                                  localcontent.ErrNotAPackage,
//	                                  localcontent.ErrNotAModpack,
//	                                  config.ErrInvalidGithubProxy, and the
//	                                  *modconfig.Error, whose Code is one of
//	                                  modconfig.Code*
//	the value of the constant         catalog.Block* (Plan.Blocker)
//
// Other error messages may change between releases; do not match their
// text.
package lip // import "github.com/LiteLDev/lip/sdk/go"

// The error codes of the SDK (prot/lip-sdk.3.scd, "Errors"): every failure
// of an operation has one of them, CodeOperationFailed when no other names
// it. They keep their meaning in every release of this major version; a host
// maps them to its own texts and must not match the text of a message.
const (
	// CodeTaskCancelled: the operation fails because it was cancelled
	// ("Cancellation").
	CodeTaskCancelled = "ERR_PKG_TASK_CANCELLED"
	// CodeIndexTimeout: the operation fails because index.json of the catalogue
	// was not received in time (lip-catalog(7), "Files").
	CodeIndexTimeout = "ERR_PKG_INDEX_TIMEOUT"
	// CodeIndexUnavailable: the operation fails because index.json of the
	// catalogue cannot be read, and the cache has none.
	CodeIndexUnavailable = "ERR_PKG_INDEX_UNAVAILABLE"
	// CodeNotFound: the operation fails because the catalogue has no file for
	// that id (lip-catalog(7), "Files"), or no mod of it.
	CodeNotFound = "ERR_PKG_NOT_FOUND"
	// CodeVersionNotFound: the operation fails because the version asked for is
	// not a version of the package.
	CodeVersionNotFound = "ERR_PKG_VERSION_NOT_FOUND"
	// CodeQueryFailed: the operation fails because whether the loader is
	// installed cannot be told (lip-catalog(7), "Installing from the
	// catalogue").
	CodeQueryFailed = "ERR_PKG_QUERY_FAILED"
	// CodeFetchLLDB: the operation fails because the loader list cannot be read
	// (lip-catalog(7), "Compatibility of the client").
	CodeFetchLLDB = "ERR_FETCH_LL_DB"
	// CodeGameVersionUnsupported: the operation fails because the version does
	// not run on the game of the workspace; or an operation needs a game that
	// the workspace does not have, and no build of the game satisfies it or the
	// host does not agree to install it (lip-workspace(7), "The game").
	CodeGameVersionUnsupported = "ERR_PKG_GAME_VERSION_UNSUPPORTED"
	// CodeLLNoCompatibleVersion: the operation fails because no loader choice
	// exists.
	CodeLLNoCompatibleVersion = "ERR_LL_NO_COMPATIBLE_VERSION"
	// CodeLLVersionUnsupported: the operation fails because the loader that was
	// asked for is not a loader choice.
	CodeLLVersionUnsupported = "ERR_LL_VERSION_UNSUPPORTED"
	// CodeNoAndroidBuild: the operation fails because the version has no client
	// entry for the platform of the instance, an Android platform.
	CodeNoAndroidBuild = "ERR_PKG_NO_ANDROID_BUILD"
	// CodeLocalNotFound: the operation fails because a local path names nothing.
	CodeLocalNotFound = "ERR_PKG_LOCAL_NOT_FOUND"
	// CodeLocalNotAPackage: the operation fails because a local path names no
	// package (lip-package(7), "Local paths").
	CodeLocalNotAPackage = "ERR_PKG_LOCAL_NOT_A_PACKAGE"
	// CodeNotAModpack: the operation fails because a modpack file is not that of
	// a modpack with a game dependency.
	CodeNotAModpack = "ERR_NOT_A_MODPACK"
	// CodeInvalidGithubProxy: the operation fails because a value of
	// github_proxy is not valid (config.toml(5)).
	CodeInvalidGithubProxy = "ERR_PKG_INVALID_GITHUB_PROXY"
	// CodeWorkspaceLocked: the operation fails because another process holds the
	// workspace lock (lip-workspace(7), "Workspace lock").
	CodeWorkspaceLocked = "ERR_PKG_WORKSPACE_LOCKED"
	// CodeInterrupted: the operation fails because recovering an interrupted
	// operation fails, and .lip/journal is kept (journal(5), "Recovery"). A dry
	// run that finds .lip/journal does not fail: it reports it and plans with
	// the workspace as it is (lip(1), "Dry run").
	CodeInterrupted = "ERR_PKG_INTERRUPTED"
	// CodeInvalidArgument: the operation fails because a package argument or a
	// request is not valid (lip(1), "Package arguments"; lip-package(7),
	// "Sources").
	CodeInvalidArgument = "ERR_PKG_INVALID_ARGUMENT"
	// CodeInvalidPackage: the operation fails because an archive is not a
	// package, or its package file is not valid (lip.toml(5); lip-package(7),
	// "Terms"), or a key of its deps is not valid (lip-package(7), "Dependency
	// kinds").
	CodeInvalidPackage = "ERR_PKG_INVALID_PACKAGE"
	// CodeInvalidState: the operation fails because the state file, or the
	// journal, cannot be read (state.json(5), journal(5)).
	CodeInvalidState = "ERR_PKG_INVALID_STATE"
	// CodeTOMLParse: the operation fails because a TOML file cannot be parsed
	// (lip-protocol(7), "Files").
	CodeTOMLParse = "ERR_TOML_PARSE"
	// CodeJSONParse: the operation fails because a JSON file cannot be parsed
	// (lip-protocol(7), "Files").
	CodeJSONParse = "ERR_JSON_PARSE"
	// CodeAlreadyInstalled: the operation fails because a requested package is
	// already explicitly installed, or two requests name the same identity (lip-
	// install(1)).
	CodeAlreadyInstalled = "ERR_PKG_ALREADY_INSTALLED"
	// CodeNotInstalled: the operation fails because a request of an update or an
	// uninstallation names no installed package (lip-update(1), lip-
	// uninstall(1)).
	CodeNotInstalled = "ERR_PKG_NOT_INSTALLED"
	// CodeUnresolved: the operation fails because a request or a dependency has
	// no candidate, or no set of packages is a valid state (lip-workspace(7),
	// "Valid states").
	CodeUnresolved = "ERR_PKG_UNRESOLVED"
	// CodeDownloadFailed: the operation fails because an archive, an asset or a
	// repository cannot be obtained (lip-workspace(7), "Installing and
	// uninstalling").
	CodeDownloadFailed = "ERR_PKG_DOWNLOAD_FAILED"
	// CodeFileConflict: the operation fails because a file to write is owned by
	// another package that it may not override, is below .lip, or has a path
	// that the platform forbids (lip-workspace(7), "Installing and
	// uninstalling").
	CodeFileConflict = "ERR_PKG_FILE_CONFLICT"
	// CodeHookFailed: the operation fails because a hook command exits with a
	// code other than 0, or cannot be started (lip-workspace(7), "Running
	// programs").
	CodeHookFailed = "ERR_PKG_HOOK_FAILED"
	// CodeOperationFailed: the operation fails because any other failure, such
	// as a file of a workspace that cannot be written, a workspace operation
	// that fails being undone (lip-workspace(7), "Atomicity").
	CodeOperationFailed = "ERR_PKG_OPERATION_FAILED"
	// CodeModcfgPath: the operation fails because a configuration file of a mod:
	// its path is not one of the mod (lip-tui(1), "Configuration").
	CodeModcfgPath = "ERR_MODCFG_PATH"
	// CodeModcfgRead: the operation fails because a configuration file of a mod:
	// it cannot be read (lip-tui(1), "Configuration").
	CodeModcfgRead = "ERR_MODCFG_READ"
	// CodeModcfgParse: the operation fails because a configuration file of a
	// mod: it cannot be parsed (lip-tui(1), "Configuration").
	CodeModcfgParse = "ERR_MODCFG_PARSE"
	// CodeModcfgValue: the operation fails because a configuration file of a
	// mod: a value is not valid (lip-tui(1), "Configuration").
	CodeModcfgValue = "ERR_MODCFG_VALUE"
	// CodeModcfgWrite: the operation fails because a configuration file of a
	// mod: it cannot be written (lip-tui(1), "Configuration").
	CodeModcfgWrite = "ERR_MODCFG_WRITE"
)
