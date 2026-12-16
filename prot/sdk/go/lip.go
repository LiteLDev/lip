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
// only documentation; the API is in its sub-packages, each with its own file
// next to this one:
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
// # Stable error codes
//
// The following ERR_* codes are stable: they keep their meaning in every
// release of this major version, and the launchers map them to their own
// texts. Each is the text of an error value, or the first word of it before
// ": ", or the value of a constant:
//
//	ERR_PKG_INDEX_TIMEOUT             catalog.ErrIndexTimeout
//	ERR_PKG_INDEX_UNAVAILABLE         catalog.ErrIndexUnavailable
//	ERR_PKG_NOT_FOUND                 catalog.ErrPackageNotFound
//	ERR_FETCH_LL_DB                   catalog.BlockLoaderDBUnavailable
//	ERR_PKG_GAME_VERSION_UNSUPPORTED  catalog.BlockGameUnsupported
//	ERR_PKG_QUERY_FAILED              catalog.BlockLoaderCheckFailed
//	ERR_LL_NO_COMPATIBLE_VERSION      catalog.BlockNoCompatibleLoader
//	ERR_LL_VERSION_UNSUPPORTED        catalog.BlockLoaderVersionInvalid
//	ERR_PKG_VERSION_NOT_FOUND         catalog.BlockVersionNotFound,
//	                                  catalog.ErrVersionNotFound
//	ERR_PKG_LOCAL_NOT_FOUND           localcontent.ErrLocalNotFound
//	ERR_PKG_LOCAL_NOT_A_PACKAGE       localcontent.ErrNotAPackage
//	ERR_NOT_A_MODPACK                 localcontent.ErrNotAModpack
//	ERR_PKG_INVALID_GITHUB_PROXY      config.ErrInvalidGithubProxy
//	ERR_PKG_VERSION_NOT_FOUND,        also engine.CodeVersionNotFound and
//	ERR_PKG_GAME_VERSION_UNSUPPORTED  engine.CodeGameVersionUnsupported, the
//	                                  engine.CodeOf of an engine error
//	ERR_MODCFG_PATH, ERR_MODCFG_READ, ERR_MODCFG_PARSE, ERR_MODCFG_VALUE,
//	ERR_MODCFG_WRITE                  modconfig.Code*, the Code of a
//	                                  *modconfig.Error
//
// Other error messages may change between releases; do not match their
// text.
package lip // import "github.com/LiteLDev/lip/sdk/go"
