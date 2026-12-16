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
//	Open(workspace, EngineOptions{Side, Platform, GithubProxy, LegacyRoleVariants, BedrockLayout}, host.Host)
//	New(dir, Options{GithubProxy, HTTPClient, Side, Platform, Game, Runner, Confirmer}, reporter)
//	Install(requests, OperationOptions{DryRun, IgnoreScripts, NoDependencies})
//	Update(requests, OperationOptions), Uninstall(requests, OperationOptions)
//	Plan(requests, update) -> []PlannedPackage (the game first)
//	List() -> InstalledList, Packages() -> []InstalledPackage, Game()
//	HasJournal(), Recover(), Adopt()
//	ReadLocal(path, side, platform), Store(LocalPackage)
//	ImportLocalMod(path) -> identity, ReleaseLocalMod(identity)
//	ImportModFolder(folder, directory, replace) -> bool, ReleaseModFolder(folder) -> bool
//	CacheClean(), CacheSize()
//
// Dependency kinds (prot/lip-package.7.scd, "Dependency kinds"): keys
// starting with '@' are never resolved; a key without '/' is
// github.com/LiteLDev/<key>; the game, github.com/LiteLDev/minecraft[#<build>]
// or its legacy alias github.com/LiteLDev/bds[#<build>] (build "windows" or
// "linux", servers only), is never read from a repository: the game that
// Options.Game reports satisfies it. When an install or update needs a game
// the workspace does not have (the newest build of levimc.org's lists that
// satisfies every dependency on it, or the one requested), Options.Confirmer
// is asked (ConfirmGame) and Options.Game installs it before the
// transaction; declined, the operation fails with
// CodeGameVersionUnsupported and changes nothing. The SDK never removes the
// game. Every other package, those of LiteLDev included, takes its versions
// from its git version tags.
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
	"github.com/LiteLDev/lip/sdk/go/host"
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

// CurrentPlatform is host.Platform(): the platform the host's Environment
// names, a .NET runtime identifier such as "win-x64", else
// host.DefaultPlatform.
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

// ConfirmHooksFor returns the Options.Confirmer of an operation run with
// ctx: fallback (such as the application's window asking its user), whose
// hook confirmation the Confirm of the policy of ctx replaces (its game
// confirmation stays fallback's, host.Unattended's without one). With
// neither it returns nil, which is host.Unattended.
func ConfirmHooksFor(ctx context.Context, fallback host.Confirmer) host.Confirmer { panic("stub") }

// CodeOf is the stable error code of an error of the engine (Code*), "" for
// an error without one.
func CodeOf(err error) string { panic("stub") }

// The stable error codes of the engine: they keep their meaning in every
// release of this major version (CodeOf).
const (
	// CodeVersionNotFound: no build of the game satisfies what is asked.
	CodeVersionNotFound = "ERR_PKG_VERSION_NOT_FOUND"
	// CodeGameVersionUnsupported: the operation needs a game that the
	// workspace does not have, and installing it was declined.
	CodeGameVersionUnsupported = "ERR_PKG_GAME_VERSION_UNSUPPORTED"
)

// PlannedAction is what an operation does to one package (PlannedPackage).
type PlannedAction string

const (
	// ActionInstall: the package is installed; it was not before.
	ActionInstall PlannedAction = "install"
	// ActionUninstall: the package is uninstalled.
	ActionUninstall PlannedAction = "uninstall"
	// ActionReplace: the installed package is installed again: another
	// version, commit or source of the same identity, or its content
	// restored.
	ActionReplace PlannedAction = "replace"
	// ActionMark: only whether the package is explicitly installed changes.
	ActionMark PlannedAction = "mark"
)

// GameVersion is a game (prot/lip-sdk.3.scd, "versions", GameVersion): its
// build as listed, its release and its patch ("" for none), its build hint
// ("", "windows" or "linux") and whether its list names it a preview; the
// lists that an operation reads offer releases only.
type GameVersion struct {
	Build     string `json:"build"`
	Release   string `json:"release"`
	Patch     string `json:"patch,omitempty"`
	BuildHint string `json:"buildHint"`
	Preview   bool   `json:"preview"`
}

// PlannedPackage is one change of an operation (prot/lip-sdk.3.scd,
// "engine", Engine.plan): the identity of the package, or of the game
// (pkgmodel.MinecraftID); the version it is installed at, or that is
// uninstalled; what is done to it; whether its package file is read from a
// tooth.json (prot/lip-compatibility.7.scd, "tooth.json"); and, for the game,
// the game installed or upgraded to.
type PlannedPackage struct {
	Identity      string        `json:"identity"`
	Version       string        `json:"version"`
	Action        PlannedAction `json:"action"`
	FromToothJSON bool          `json:"fromToothJson"`
	Game          *GameVersion  `json:"game,omitempty"`
}

// OperationOptions are the options of an operation (prot/lip-sdk.3.scd,
// "engine"): a dry run (prot/lip.1.scd, "Dry run"); running no hook command
// (prot/lip-workspace.7.scd, "Confirming hook commands"); installing or
// uninstalling the requested packages without their dependencies (Update
// ignores it). Whether an install or an update may install or upgrade the
// game is the answer of Options.Confirmer (host.Confirmer.ConfirmGame).
type OperationOptions struct {
	DryRun         bool `json:"dryRun"`
	IgnoreScripts  bool `json:"ignoreScripts"`
	NoDependencies bool `json:"noDependencies"`
}

// InstalledList is what List gives (prot/lip-list.1.scd): the explicitly
// and the implicitly installed packages, as "<identity>@<version>".
type InstalledList struct {
	Explicit []string `json:"explicit"`
	Implicit []string `json:"implicit"`
}

// LocalPackage is the content package of the content at a local path
// (ReadLocal): its id, version, name (info.name), type ("mcmod", "mcpack",
// "mcaddon" or "mcworld") and package file (lip.toml).
type LocalPackage struct {
	ID       string `json:"id"`
	Version  string `json:"version"`
	Name     string `json:"name"`
	Type     string `json:"type"`
	Manifest []byte `json:"manifest"`
	// contains filtered or unexported fields
}

// ReadLocal reads the content at the local path path, a file or a directory,
// as prot/lip-package.7.scd, "Local paths" reads it, and makes its content
// package (prot/lip-package.7.scd, "Content packages") with an entry for side
// and platform. A path that names a LeviMC package, or no content, fails.
func ReadLocal(ctx context.Context, path, side, platform string) (*LocalPackage, error) {
	panic("stub")
}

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
	// records, else host.Platform().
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
	// CurseForgeAPIKey is the application's key of the CurseForge API, sent
	// as the header x-api-key, for the packages of curseforge.com/<project>;
	// "" means they cannot be read.
	CurseForgeAPIKey string
	// Game sets up the game of the workspace, which satisfies the virtual
	// dependencies on github.com/LiteLDev/minecraft and on its legacy alias
	// github.com/LiteLDev/bds, and selects the files of CurseForge made for
	// it. nil: the game of the workspace is unknown, so it satisfies every
	// such dependency, and the game cannot be installed.
	Game host.GameProvider
	// Runner runs the hook commands of packages with the host's shell; nil
	// fails every hook command that would run.
	Runner host.CommandRunner
	// Confirmer asks the user, once for all of them, whether to run the
	// hook commands of the packages that need a confirmation (lip's
	// prot/lip-workspace.7.scd, "Confirming hook commands"; false skips
	// them and the operation goes on), and whether to install or upgrade the
	// game (false fails the operation). nil is host.Unattended: hook
	// commands run, and no game is installed. It is never called in a dry
	// run, nor about hooks when the operation runs none (ignoreScripts).
	Confirmer host.Confirmer
}

// HookConfirmation is a package whose hook commands need a confirmation
// (host.HookConfirmation).
type HookConfirmation = host.HookConfirmation

// InstalledPackage is a package of the state file (prot/lip-sdk.3.scd,
// "engine", Engine.packages).
type InstalledPackage struct {
	// Identity is the package id, then '#' and the variant when not "".
	Identity string `json:"identity"`
	ID       string `json:"id"`
	Variant  string `json:"variant"`
	Version  string `json:"version"`
	// Name is the name its package file gives it (info.name); "" for none.
	Name string `json:"name"`
	// Description, Logo and Tags are the info.description, info.logo (an
	// https URL) and info.tags of its package file; empty for none.
	Description string   `json:"description"`
	Logo        string   `json:"logo"`
	Tags        []string `json:"tags"`
	// Explicit is whether a request named it (as opposed to a dependency).
	Explicit bool `json:"explicit"`
	// Ref is the source it was installed from: the source of the request or
	// the key of the dependency it was resolved for.
	Ref string `json:"ref"`
	// Files are the workspace-relative paths the state file records as the
	// package's, e.g. "mods/foo/foo.dll". Empty when it records none (a
	// workspace derived from tooth_lock.json without files).
	Files []string `json:"files"`
	// FromToothJSON is whether its package file was read from a tooth.json,
	// as the state file records it (prot/state.json.5.scd, "The origin of a
	// package file"); false when it records nothing.
	FromToothJSON bool `json:"fromToothJson"`
}

// Engine is the package service for one workspace: install, update, uninstall
// and list (prot/lip-workspace.7.scd, prot/lip-install.1.scd,
// prot/lip-update.1.scd, prot/lip-uninstall.1.scd, prot/lip-list.1.scd).
type Engine struct {
	// Dir is the absolute workspace root.
	Dir string
	// contains filtered or unexported fields
}

// Plan runs Install (or, with update, Update) of requests as a dry run and
// returns what it would do (step 3 of prot/lip-workspace.7.scd, "Carrying
// out an operation"), so that an application can check it before it runs
// it: the game it installs, first, then the packages it uninstalls, those it
// installs or replaces in installation order, and those of which only
// whether they are explicitly installed changes. It fails as the operation
// would, except that, as a dry run asks the host nothing about the game
// (prot/lip-workspace.7.scd, "The game"), the operation still fails when
// Options.Confirmer declines the game it plans.
func (e *Engine) Plan(ctx context.Context, requests []string, update bool) ([]PlannedPackage, error) {
	panic("stub")
}

// Game is the game of the workspace (prot/lip-workspace.7.scd, "The game"):
// the one that the host's GameProvider reports, else the one that the state
// file records; nil when there is none.
func (e *Engine) Game(ctx context.Context) (*GameVersion, error) { panic("stub") }

// Adopt records the content of the workspace that no installed package owns
// as explicitly installed content packages (prot/lip-workspace.7.scd,
// "Adoption") and returns the identities adopted. A workspace of the server
// adopts nothing.
func (e *Engine) Adopt(ctx context.Context) ([]string, error) { panic("stub") }

// Store writes the archive of a content package to the workspace, at
// .lip/local/<sha256 of the archive> (prot/lip-workspace.7.scd, "Content
// packages"), unless it is there, and returns its absolute path: the package
// argument that installs it.
func (e *Engine) Store(ctx context.Context, p *LocalPackage) (string, error) { panic("stub") }

// HasJournal reports whether an interrupted operation left its journal in
// the workspace, which the next operation (or Recover) finishes or undoes.
func (e *Engine) HasJournal() bool { panic("stub") }

// Recover takes the workspace lock and finishes or undoes what an
// interrupted operation left in the journal (prot/journal.5.scd,
// "Recovery"); false when there was none.
func (e *Engine) Recover(ctx context.Context) (bool, error) { panic("stub") }

// CacheSize is the number of bytes of the regular files in the package cache
// (prot/lip-cache.1.scd); 0 when the cache does not exist.
func (e *Engine) CacheSize(ctx context.Context) (int64, error) { panic("stub") }

// ImportLocalMod installs the content package of the local mod at path,
// explicitly, by the package argument of its archive in .lip/local (Store),
// and returns its identity. When that package is explicitly installed
// already, the package read replaces it when it differs in version, as
// updating does. Content that is no mod fails.
func (e *Engine) ImportLocalMod(ctx context.Context, path string) (string, error) { panic("stub") }

// ReleaseLocalMod uninstalls the content package identity that
// ImportLocalMod installed.
func (e *Engine) ReleaseLocalMod(ctx context.Context, identity string) error { panic("stub") }

// ImportModFolder and ReleaseModFolder: .lip/state.json, else the one that
// prot/lip-compatibility.7.scd, "tooth_lock.json" derives from a
// tooth_lock.json (with the commits of its packages when resolveCommits,
// as it is written then), else nil. other reports a state file of another
// side or platform than the engine's.
func (e *Engine) loadForModFolder(ctx context.Context, resolveCommits bool) (lf *pkgmodel.LockFile,
	other bool, err error) {
	lf, exists, err := pkgfile.LoadWorkspace(e.Dir)
	if err != nil {
		return nil, false, err
	}
	if exists {
		return lf, lf.Side != e.side || (e.opts.Platform != "" && lf.Platform != e.opts.Platform), nil
	}
	env, err := e.determineEnvironment(nil)
	if err != nil {
		return nil, false, err
	}
	var p archiveProvider
	if resolveCommits {
		p = e.newProvider()
	}
	lf, err = e.readToothLock(ctx, e.Dir, env, p, resolveCommits)
	return lf, false, err
}

// ImportModFolder copies every file below the directory source to
// mods/<folder>/<relative path> (prot/lip-sdk.3.scd, "Mod folders"). A file
// that exists there is replaced only when replace answers true for its
// relative path, written with '/' (nil answers false). When
// mods/<folder>/manifest.json.close exists, the mod stays disabled: the
// manifest.json of source is written as manifest.json.close, which it always
// replaces, and mods/<folder>/manifest.json is deleted. In the same
// transaction the state file is written without the record of the owner of
// the folder (the one installed package that owns files below it), or, without a state file, a new one of
// the side and platform of the engine; the files of the folder then belong
// to no package. False, changing nothing, when folder is not one name, the
// state file is that of another side or platform, or the owner may not be
// dropped.
func (e *Engine) ImportModFolder(ctx context.Context, folder, source string, replace func(path string) bool) (bool, error) {
	panic("stub")
}

// ReleaseModFolder writes the state file without the record of the owner of
// mods/<folder>/, before the user deletes the whole
// folder, and changes no file below mods/ (prot/lip-sdk.3.scd, "Mod
// folders"). True also when no package owns the folder or the workspace has
// no state file; then it writes nothing. False, changing nothing, as
// ImportModFolder says.
func (e *Engine) ReleaseModFolder(ctx context.Context, folder string) (bool, error) { panic("stub") }

// EngineOptions are the environment of the operations of an engine
// (prot/lip-sdk.3.scd, "engine"; prot/lip-workspace.7.scd, "Environment and
// layout"): its side, "server" or "client" ("" is "client"); its platform, a
// .NET runtime identifier ("" is the platform the state file records, else
// host.Platform()); the GitHub proxy ("" for none); whether role variants
// are read as an instance reads them (prot/lip-workspace.7.scd, "Role
// variants"); and the directories of the Bedrock content of an instance
// (nil is the layout of a server).
type EngineOptions struct {
	Side               string                 `json:"side"`
	Platform           string                 `json:"platform"`
	GithubProxy        string                 `json:"githubProxy,omitempty"`
	LegacyRoleVariants bool                   `json:"legacyRoleVariants"`
	BedrockLayout      *install.BedrockLayout `json:"bedrockLayout,omitempty"`
}

// Open returns the engine of the workspace at the path workspace for the
// environment of options, which calls the interfaces of h
// (prot/lip-sdk.3.scd, "engine.open"). h.Environment, when not nil, becomes
// the Environment of the SDK (host.SetEnvironment), which is one for the
// process. A side other than "server", "client" and "" fails.
func Open(workspace string, options EngineOptions, h host.Host) (*Engine, error) { panic("stub") }

// New returns an engine for the workspace dir with Options, which also take
// an HTTP client and the CurseForge API key; Open is New with the options
// of prot/lip-sdk.3.scd.
func New(dir string, opts Options, r host.Reporter) *Engine { panic("stub") }

// Close releases the engine. It must not be used afterwards.
func (e *Engine) Close() error { panic("stub") }

// Install is McmodService.Install (prot/lip-install.1.scd).
func (e *Engine) Install(ctx context.Context, packages []string, options OperationOptions) error {
	panic("stub")
}

// Uninstall is McmodService.Uninstall (prot/lip-uninstall.1.scd).
func (e *Engine) Uninstall(ctx context.Context, packages []string, options OperationOptions) error {
	panic("stub")
}

// Update is McmodService.Update (prot/lip-update.1.scd).
func (e *Engine) Update(ctx context.Context, packages []string, options OperationOptions) error {
	panic("stub")
}

// List returns the packages of the state file as "<identity>@<version>",
// in installation order, explicitly installed packages and dependency
// packages apart (prot/lip-list.1.scd; ReferenceClient.List).
func (e *Engine) List(ctx context.Context) (*InstalledList, error) { panic("stub") }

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
	// Code is the stable error code of the failure (Code*), "" when it has
	// none.
	Code string
	// contains filtered or unexported fields
}

func (e *Error) Error() string { panic("stub") }

func (e *Error) Unwrap() error { panic("stub") }

// Is: e.compatKind is compat_legacy_variants.go.
func (e *Error) Is(target error) bool { panic("stub") }

// ConfirmHooksFunc asks the user, once for all the packages, whether to run
// their hook commands (host.Confirmer.ConfirmHooks).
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
