// Package install is the package installer: planning and applying the files
// of packages, file ownership, the view of the workspace, and running hook
// commands (protocol/lip-workspace.7.scd, "Environment and layout", "Installing
// and uninstalling", "Atomicity" and "The .lip directory").
//
// Built-in asset types are "self" and "zip" only; every other asset type is
// delegated to host.AssetHandler in two transactional phases (PlanInstall and
// FinalizeAssets). Protected directories (EngineOptions.ProtectedDirs) are
// never matched by purge globs or removed by empty-directory cleanup.
package install
