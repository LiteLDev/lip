// The public API of the Go SDK of lip: this file is normative. It declares
// every exported identifier of this package that the SDK promises, with its
// exact signature; an identifier of the package that is not declared here is
// not part of the API. What the declarations do is defined by the other pages
// of prot/, which the doc comments name.
//
// This is an interface stub, not code: every function and method body is
// { panic("stub") }, struct types list only their exported fields, and this
// file is not part of any Go build (prot/ has no go.mod).

// Package engine carries out the workspace operations of the LeviMC package
// protocol (prot/lip-workspace.7.scd, prot/lip-package.7.scd, "Resolution",
// prot/lip.1.scd, "Package arguments", prot/lip-install.1.scd,
// prot/lip-uninstall.1.scd, prot/lip-update.1.scd, prot/lip-list.1.scd,
// prot/lip-compatibility.7.scd) on top of the other packages of the SDK:
//
//	New(dir, Options{GithubProxy, HTTPClient, Side, Platform}, reporter)
//	Install(packages, dryRun, ignoreScripts, noDependencies)
//	Update(packages, dryRun, ignoreScripts)
//	Uninstall(packages, dryRun, ignoreScripts, noDependencies)
//	List() -> explicit, implicit "<identity>@<version>"
//	Packages() -> []InstalledPackage
//	CacheClean()
//
// An operation takes the workspace lock (.lip/lock) and first finishes or
// undoes an interrupted operation (txn), reads the state file
// (.lip/state.json, or the one prot/lip-compatibility.7.scd, "tooth_lock.json"
// derives from a tooth_lock.json), resolves the requests (the resolver of this
// package), solves the package set (graph), plans every uninstall and install
// against one view of the workspace (install), then applies the plans in one
// transaction and writes the state file at the commit point.
//
// The engine follows the protocol exactly, with one parameter: the side of
// the workspaces it manages. lip manages server workspaces; the launchers'
// instances are client workspaces (Options.Side defaults to "client";
// prot/lip-workspace.7.scd, "Workspaces of the client"), with every other
// protocol rule unchanged. The role variants of client workspaces are
// opt-in: Options.LegacyRoleVariants, for tooth.json dependencies on
// "X#client" (prot/lip-workspace.7.scd, "Role variants";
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
package engine // import "github.com/LiteLDev/lip/sdk/go/engine"

import (
	"context"
	"errors"
	"net/http"
	"time"

	"github.com/LiteLDev/lip/sdk/go/graph"
	"github.com/LiteLDev/lip/sdk/go/install"
	"github.com/LiteLDev/lip/sdk/go/report"
)

// ErrClientVariantNotInPackageToml matches (errors.Is), with the layer on, the
// ErrNoPackageFound of a request for a role variant ("X#client",
// "X#client_<y>") when every release looked at is read from a lip.toml
// without an entry of that variant for the environment: the release keeps
// the client build in "X" ("X#<y>").
var ErrClientVariantNotInPackageToml = errors.New("engine: the lip.toml release has no client variant")

// ErrClientVariantNotInToothJSON is ErrClientVariantNotInPackageToml for
// releases read from a tooth.json without that label: their "" may well be
// a server build.
var ErrClientVariantNotInToothJSON = errors.New("engine: the tooth.json release has no client label")

// ErrClientBuildInRoleVariant matches (errors.Is) the failure of a request
// "X" ("X#<y>") over an installed lip.toml "X" whose candidate is a release
// read from a tooth.json with an entry of "X#client" ("X#client_<y>"):
// request that instead (checkClientBuild).
var ErrClientBuildInRoleVariant = errors.New("engine: the tooth.json release keeps its client build in a client variant")

// ErrRoleBuildClash matches (errors.Is) a failure to solve with a
// requirement whose every candidate was refused only because a tooth.json
// "X#client" and a lip.toml "X" cannot both be installed (graph's
// clashKeyer): dropping the "X#client" that blocked them lets the
// requirement have its lip.toml "X".
var ErrRoleBuildClash = graph.ErrBuildClash

// ErrAlreadyExplicitlyInstalled matches (errors.Is) the failure of an install
// that requests a package already explicitly installed ("... is already
// explicitly installed ... run '... update ...' instead").
var ErrAlreadyExplicitlyInstalled = errors.New("engine: package already explicitly installed")

// ErrNoPackageFound matches (errors.Is) the failure of an operation because
// a package argument resolves to no package that can be installed in the
// workspace ("No package found for '...' that can be installed in this
// workspace ...").
var ErrNoPackageFound = errors.New("engine: no package found for a package argument")

// CurseForgeFileVersion is the version of the package of the file fileID
// of a CurseForge project, whose release type (1 release, 2 beta, 3 alpha)
// is releaseType.
func CurseForgeFileVersion(fileID, releaseType int64) string { panic("stub") }

// CurseForgeFileGroups are the files released together as the behavior pack
// and the resource pack of one add-on: two .mcpack files of the same release
// type and game versions, uploaded at most 30 minutes apart, whose names are
// the same but for the word that says which half each is (BP and RP, B and
// R, Behavior and Resource, ...) and version numbers. It maps the id of each
// file of such a pair to the ids of both, in ascending order; files of no
// pair are not in it. A name matching more than one file of each half makes
// no pair, as which files belong together is unclear.
func CurseForgeFileGroups(files []CurseForgeFileInfo) map[int64][]int64 { panic("stub") }

// CurrentPlatform returns the platform of this process, its .NET runtime
// identifier (RuntimeInformation.RuntimeIdentifier), e.g. "win-x64",
// "linux-arm64".
func CurrentPlatform() string { panic("stub") }

// FormatError tells why an operation failed in plain words: the message of each
// failure followed by the messages of its causes that add something
// ("caused by: ..."), with credentials in URLs masked, then a line
// "hint: ..." for every hint that applies.
func FormatError(err error) string { panic("stub") }

// WithHookPolicy returns ctx carrying p for the package operations run with
// it.
func WithHookPolicy(ctx context.Context, p HookPolicy) context.Context { panic("stub") }

// SkipHooks reports whether an operation run with ctx runs no hook command
// (the ignoreScripts argument of Install, Update and Uninstall): run_hooks
// (prot/config.toml.5.scd) is false, or the policy of ctx says NoHooks.
// runHooks is the value of run_hooks, true by default.
func SkipHooks(ctx context.Context, runHooks bool) bool { panic("stub") }

// ConfirmHooksFor returns the Options.ConfirmHooks of an operation run with
// ctx: the Confirm of its policy, else fallback (such as the application's
// window asking its user). With neither it returns nil, which answers yes, as
// lip does without a terminal.
func ConfirmHooksFor(ctx context.Context, fallback ConfirmHooksFunc) func(context.Context, []HookConfirmation) (bool, error) {
	panic("stub")
}

// PlannedPackage is a package of the state file an operation would write
// (Plan): an InstalledPackage, and whether it is read from a tooth.json.
type PlannedPackage struct {
	InstalledPackage
	FromToothJSON bool
}

// CurseForgeReader reads a URL of the CurseForge API (with its API key).
type CurseForgeReader func(ctx context.Context, url string) ([]byte, error)

// CurseForgeFileInfo is what CurseForgeFileGroups reads of a file of a
// CurseForge project.
type CurseForgeFileInfo struct {
	ID           int64
	FileName     string
	ReleaseType  int64
	GameVersions []string
	FileDate     time.Time
}

// Options configure an Engine.
type Options struct {
	// RunCommand adapts package hooks to the selected Windows runtime.
	RunCommand install.CommandRunner
	// GithubProxy is the github_proxy setting (prot/config.toml.5.scd);
	// "" means none. The caller resolves the configuration and any override.
	GithubProxy string
	// HTTPClient carries git requests and downloads; nil is the default
	// client with httpclient.CheckRedirect.
	HTTPClient *http.Client
	// Side is the side of the workspace; "" is "client", the side of the
	// launchers' instances (prot/lip-workspace.7.scd, "Workspaces of the
	// client").
	Side string
	// Platform overrides the platform (a .NET runtime identifier) of the
	// environment (the --platform option); "" is the platform the state file
	// records, else CurrentPlatform().
	Platform string
	// LegacyRoleVariants turns on the role variants of client workspaces
	// for tooth.json dependencies on "X#client" (prot/lip-workspace.7.scd,
	// "Role variants"; client workspaces only; see
	// compat_legacy_variants.go). Off by default: every dependency is read as
	// it is written.
	LegacyRoleVariants bool
	// BedrockLayout is where the assets of the types "mcpack", "mcaddon" and
	// "mcworld" go and which worlds activating packs changes; nil is the
	// server layout (install.ServerLayout). An application that manages
	// client workspaces sets its client layout.
	BedrockLayout *install.BedrockLayout
	// ReadCurseForge reads a URL of the CurseForge API with the application's
	// API key, for the packages of curseforge.com/<project> (curseforge.go);
	// nil means they cannot be read.
	ReadCurseForge CurseForgeReader
	// GameVersion is the game version of the instance (e.g. "1.21.130.3"),
	// which selects the files of CurseForge made for it and satisfies or
	// rejects the game dependency (pkgmodel.MinecraftID, the client game,
	// never read from a repository) of a client entry; "" selects all files
	// and satisfies every such dependency.
	GameVersion string
	// ConfirmHooks asks the user, once for all of them, whether to run the
	// hook commands of the packages that need a confirmation (lip's
	// prot/lip-workspace.7.scd, "Confirming hook commands"); false skips
	// their hook commands and the operation goes on. nil answers yes, as lip
	// does without a terminal. It is never called in a dry run or when the
	// operation runs no hooks (ignoreScripts).
	ConfirmHooks func(ctx context.Context, packages []HookConfirmation) (bool, error)
}

// HookConfirmation is a package whose hook commands need a confirmation:
// installed with hook commands not confirmed before, or uninstalled with
// uninstall hook commands not confirmed before.
type HookConfirmation struct {
	// Identity is the package id, then '#' and the variant when not "".
	Identity string `json:"identity"`
	Version  string `json:"version"`
	// Uninstall is true for a package that the operation uninstalls.
	Uninstall bool `json:"uninstall"`
	// Commands are the hook commands that would run, as "<stage>: <command>".
	Commands []string `json:"commands"`
}

// InstalledPackage is a package of the state file.
type InstalledPackage struct {
	// Identity is the package id, then '#' and the variant when not "".
	Identity string
	ID       string
	Variant  string
	Version  string
	// Name is the name its package file gives it (info.name); "" for none.
	Name string
	// Logo, Description and Tags are the info.logo (an https URL),
	// info.description and info.tags of its package file; empty for none.
	Logo        string
	Description string
	Tags        []string
	// Explicit is whether a request named it (as opposed to a dependency).
	Explicit bool
	// Ref is the source it was installed from: the source of the request or
	// the key of the dependency it was resolved for.
	Ref string
	// Files are the workspace-relative paths the state file records as the
	// package's, e.g. "mods/foo/foo.dll". Empty when it records none (a
	// workspace derived from tooth_lock.json without files).
	Files []string
	// Worlds are the world directories its "mcworld" assets went to
	// (workspace-relative); the package does not own them.
	Worlds []string
}

// Engine is the package service for one workspace: install, update, uninstall
// and list (prot/lip-workspace.7.scd, prot/lip-install.1.scd,
// prot/lip-update.1.scd, prot/lip-uninstall.1.scd, prot/lip-list.1.scd).
type Engine struct {
	// Dir is the absolute workspace root.
	Dir string
	// contains filtered or unexported fields
}

// Plan runs Install (or, with update, Update) of packages as a dry run and
// returns the packages of the state file it would write, so that an
// application can check what a retry would do before it runs it. It fails as
// the operation would.
func (e *Engine) Plan(ctx context.Context, update bool, packages []string) ([]PlannedPackage, error) {
	panic("stub")
}

// New returns an engine for the workspace dir.
func New(dir string, opts Options, r report.Reporter) *Engine { panic("stub") }

// Close releases the engine. It must not be used afterwards.
func (e *Engine) Close() error { panic("stub") }

// Install is McmodService.Install (prot/lip-install.1.scd).
func (e *Engine) Install(ctx context.Context, packages []string, dryRun, ignoreScripts, noDependencies bool) error {
	panic("stub")
}

// Uninstall is McmodService.Uninstall (prot/lip-uninstall.1.scd).
func (e *Engine) Uninstall(ctx context.Context, packages []string, dryRun, ignoreScripts, noDependencies bool) error {
	panic("stub")
}

// Update is McmodService.Update (prot/lip-update.1.scd).
func (e *Engine) Update(ctx context.Context, packages []string, dryRun, ignoreScripts bool) error {
	panic("stub")
}

// List returns the packages of the state file as "<identity>@<version>",
// in installation order, explicitly installed packages and dependency
// packages apart (prot/lip-list.1.scd; ReferenceClient.List).
func (e *Engine) List(ctx context.Context) (explicit, implicit []string, err error) { panic("stub") }

// Packages is McmodService.List: the packages of the state file. The
// state file derived from a tooth_lock.json is only read, for the
// environment a workspace operation would give it, without the commits it
// would record.
func (e *Engine) Packages(ctx context.Context) ([]InstalledPackage, error) { panic("stub") }

// CacheClean deletes the package cache (prot/lip-cache.1.scd), reporting one
// cache_clean bar: entries deleted out of the entries counted by a walk
// done before deleting, ended with Done whether the clean succeeded or not.
func (e *Engine) CacheClean(ctx context.Context) error { panic("stub") }

// Error is an operation that cannot be carried out. Error() is the message
// for the user;
// the cause, if any, is reachable through errors.Unwrap.
type Error struct {
	Msg string
	Err error
	// contains filtered or unexported fields
}

func (e *Error) Error() string { panic("stub") }

func (e *Error) Unwrap() error { panic("stub") }

// Is: e.compatKind is compat_legacy_variants.go.
func (e *Error) Is(target error) bool { panic("stub") }

// ConfirmHooksFunc asks the user, once for all the packages, whether to run
// their hook commands (Options.ConfirmHooks).
type ConfirmHooksFunc func(ctx context.Context, packages []HookConfirmation) (bool, error)

// HookPolicy is how one package operation treats hook commands, as the
// options --no-hooks and --yes of lip do (prot/lip-install.1.scd and
// prot/lip-workspace.7.scd, "Confirming hook commands").
type HookPolicy struct {
	// NoHooks runs no hook command (--no-hooks), whatever run_hooks says.
	NoHooks bool
	// Confirm asks about the hook commands that need a confirmation; nil
	// leaves it to the application's default (ConfirmHooksFor). A command
	// given --yes passes one that answers yes.
	Confirm ConfirmHooksFunc
}
