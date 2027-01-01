// Package engine carries out the workspace operations of the LeviMC package
// protocol (protocol/lip-workspace.7.scd, protocol/lip-package.7.scd, "Resolution",
// protocol/lip.1.scd, "Package arguments", protocol/lip-install.1.scd,
// protocol/lip-uninstall.1.scd, protocol/lip-update.1.scd, protocol/lip-list.1.scd,
// protocol/lip-compatibility.7.scd) on top of the other packages of the SDK:
//
//	New(host) -> an engine that the workspaces of a host share
//	At(workspace) -> the engine of a workspace
//	Install(packages, dryRun, ignoreScripts, noDependencies)
//	Update(packages, dryRun, ignoreScripts)
//	Uninstall(packages, dryRun, ignoreScripts, noDependencies)
//	List() -> explicit, implicit "<identity>@<version>"
//	Packages() -> []InstalledPackage
//	CacheClean()
//
// An operation takes the workspace lock (.lip/lock) and first finishes or
// undoes an interrupted operation (txn), reads the state file
// (.lip/state.json, or the one protocol/lip-compatibility.7.scd, "tooth_lock.json"
// derives from a tooth_lock.json), resolves the requests (the resolver of this
// package), solves the package set (graph), plans every uninstall and install
// against one view of the workspace (install), then applies the plans in one
// transaction and writes the state file at the commit point.
//
// The engine follows the protocol exactly, with one parameter: the side of
// the workspaces it manages. lip manages server workspaces; the launchers'
// instances are client workspaces (host.Profile.Side;
// protocol/lip-workspace.7.scd, "Workspaces of the client"), with every other
// protocol rule unchanged. The role variants of client workspaces are
// opt-in: host.Profile.LegacyRoleVariants, for tooth.json dependencies on
// "X#client" (protocol/lip-workspace.7.scd, "Role variants";
// compat_legacy_variants.go).
//
// Archives: remote repositories are read through the git smart-HTTP protocol
// (gitproto.RemoteClient, packs written to the cache directory), URLs and
// assets are downloaded into the cache (fetch.HTTPCache, validated as ZIP
// archives, through the GitHub proxy first when one is set), local ZIP files
// are read into memory and local directories are read where they are.
//
// Errors keep their user-facing message in Error() and the cause in Unwrap;
// FormatError renders an error as the command line reports it.
//
// Measured progress: a resolve bar over the requested packages and an
// indeterminate one over the package files read while solving, a task bar
// over the packages applied, git_fetch bars over the objects of every pack
// received, download bars (fetch) and the place, remove and scripts bars of
// the installer.
package engine
