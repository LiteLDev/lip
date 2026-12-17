package lip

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
