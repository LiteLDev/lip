// Package lip is the SDK of lip, the package manager of Minecraft Bedrock. Lip
// carries out the operations on workspaces through a Host; the functions of the
// package need no Host.
package lip

import (
	"context"
	"net/url"

	"github.com/LiteLDev/lip/sdk/go/internal/config"
	"github.com/LiteLDev/lip/sdk/go/internal/engine"
	"github.com/LiteLDev/lip/sdk/go/internal/ids"
	"github.com/LiteLDev/lip/sdk/go/internal/packagefile"
	"github.com/LiteLDev/lip/sdk/go/internal/sources"
	"github.com/LiteLDev/lip/sdk/go/internal/versions"
)

// File paths relative to a workspace root.
const (
	StateFileName   = ".lip/state.json"
	JournalFileName = ".lip/journal"
	LockFileName    = ".lip/lock"
)

// Lip carries out workspace operations through a Host. It is immutable, holds
// nothing to release, and may be used for any number of workspaces and from
// several goroutines at once.
type Lip struct {
	engine *engine.Engine
}

// New creates a Lip of host. Fails with ERR_PKG_INVALID_ARGUMENT or
// ERR_PKG_INVALID_GITHUB_PROXY when host is not valid.
func New(host Host) (*Lip, error) {
	e, err := engine.New(host)
	if err != nil {
		return nil, err
	}
	return &Lip{engine: e}, nil
}

// Plan computes what Install (or Update when update is true) of requests would
// do without modifying the workspace.
func (l *Lip) Plan(ctx context.Context, workspace string, requests []string, update bool) ([]PlannedPackage, error) {
	e, err := l.engine.At(workspace)
	if err != nil {
		return nil, err
	}
	return e.Plan(ctx, requests, update)
}

// Install installs requests.
func (l *Lip) Install(ctx context.Context, workspace string, requests []string, options OperationOptions) error {
	e, err := l.engine.At(workspace)
	if err != nil {
		return err
	}
	return e.Install(ctx, requests, options)
}

// Update updates requests, or all explicitly installed packages when requests
// is empty.
func (l *Lip) Update(ctx context.Context, workspace string, requests []string, options OperationOptions) error {
	e, err := l.engine.At(workspace)
	if err != nil {
		return err
	}
	return e.Update(ctx, requests, options)
}

// Uninstall uninstalls requests.
func (l *Lip) Uninstall(ctx context.Context, workspace string, requests []string, options OperationOptions) error {
	e, err := l.engine.At(workspace)
	if err != nil {
		return err
	}
	return e.Uninstall(ctx, requests, options)
}

// PlanSetup computes the setup plan without modifying the workspace and without
// calling Confirmer.
func (l *Lip) PlanSetup(ctx context.Context, workspace string, request SetupRequest) (*SetupPlan, error) {
	e, err := l.engine.At(workspace)
	if err != nil {
		return nil, err
	}
	return e.PlanSetup(ctx, request)
}

// Setup carries out a workspace setup. Host confirms SetupPlan.LeftOut from
// PlanSetup before calling; Confirmer.ConfirmGame is asked before installing or
// changing the game.
func (l *Lip) Setup(ctx context.Context, workspace string, request SetupRequest, options OperationOptions) error {
	e, err := l.engine.At(workspace)
	if err != nil {
		return err
	}
	return e.Setup(ctx, request, options)
}

// List returns explicitly and implicitly installed packages as
// "<identity>@<version>".
func (l *Lip) List(ctx context.Context, workspace string) (*InstalledList, error) {
	e, err := l.engine.At(workspace)
	if err != nil {
		return nil, err
	}
	return e.List(ctx)
}

// Packages returns installed packages from the state file in installation
// order.
func (l *Lip) Packages(ctx context.Context, workspace string) ([]InstalledPackage, error) {
	e, err := l.engine.At(workspace)
	if err != nil {
		return nil, err
	}
	return e.Packages(ctx)
}

// Game returns the game of the workspace, or nil when none is installed.
func (l *Lip) Game(ctx context.Context, workspace string) (*GameVersion, error) {
	e, err := l.engine.At(workspace)
	if err != nil {
		return nil, err
	}
	return e.Game(ctx)
}

// HasJournal reports whether an interrupted operation needs recovery.
func (l *Lip) HasJournal(ctx context.Context, workspace string) (bool, error) {
	e, err := l.engine.At(workspace)
	if err != nil {
		return false, err
	}
	return e.HasJournal(ctx)
}

// Recover recovers an interrupted operation.
func (l *Lip) Recover(ctx context.Context, workspace string) error {
	e, err := l.engine.At(workspace)
	if err != nil {
		return err
	}
	return e.Recover(ctx)
}

// Adopt delegates unowned content discovery to Host.AssetHandler.ScanUnowned
// and records adopted packages in state.json.
func (l *Lip) Adopt(ctx context.Context, workspace string) ([]string, error) {
	e, err := l.engine.At(workspace)
	if err != nil {
		return nil, err
	}
	return e.Adopt(ctx)
}

// ReadLocal reads a local path as a content package through
// Host.SourceProvider.ReadLocal.
func (l *Lip) ReadLocal(ctx context.Context, path string) (*LocalPackage, error) {
	return l.engine.ReadLocal(ctx, path)
}

// Store keeps a content package archive at <workspace>/.lip/local/<sha256> and
// returns its absolute path.
func (l *Lip) Store(ctx context.Context, workspace string, pkg *LocalPackage) (string, error) {
	e, err := l.engine.At(workspace)
	if err != nil {
		return "", err
	}
	return e.Store(ctx, pkg)
}

// ReleaseLocalOwner drops the state record of a droppable locally-sourced
// package owning files under pathPrefix without touching workspace files.
func (l *Lip) ReleaseLocalOwner(ctx context.Context, workspace, pathPrefix string) (bool, error) {
	e, err := l.engine.At(workspace)
	if err != nil {
		return false, err
	}
	return e.ReleaseLocalOwner(ctx, pathPrefix)
}

// CacheClean deletes the cache directory.
func (l *Lip) CacheClean(ctx context.Context) error {
	return l.engine.CacheClean(ctx)
}

// CacheSize returns the total size in bytes of files in the cache directory.
func (l *Lip) CacheSize(ctx context.Context) (int64, error) {
	return l.engine.CacheSize(ctx)
}

// ListRefs returns the refs of the git repository at u that start with one of
// prefixes, with the commit that each names.
func (l *Lip) ListRefs(ctx context.Context, u *url.URL, prefixes []string) (map[string]string, error) {
	return l.engine.ListRefs(ctx, u, prefixes)
}

// IsValidID reports whether id is a valid package id.
func IsValidID(id string) bool {
	return ids.IsValidID(id)
}

// IsValidVariant reports whether variant is a valid variant name.
func IsValidVariant(variant string) bool {
	return ids.IsValidVariant(variant)
}

// PackageKey returns the ASCII lowercased comparison key for id.
func PackageKey(id string) string {
	return ids.PackageKey(id)
}

// Identity returns the package identity of id and variant.
func Identity(id, variant string) string {
	return ids.Identity(id, variant)
}

// DisplayID returns id without a leading "levimc.internal/".
func DisplayID(id string) string {
	return ids.DisplayID(id)
}

// ParseSpec parses a remote repository source spec, expanding short ids; ok is
// false when spec is not valid.
func ParseSpec(spec string) (PackageSpec, bool) {
	return ids.ParseSpec(spec)
}

// ClassifyDependency classifies a key of deps with its value. Fails with
// ERR_PKG_INVALID_ARGUMENT when the key or value is not valid.
func ClassifyDependency(key, value string) (DependencyKey, error) {
	return ids.ClassifyDependency(key, value)
}

// ParseLink parses a levimc: link. Fails with ERR_PKG_INVALID_ARGUMENT when
// link is not valid.
func ParseLink(link string) (DeepLink, error) {
	return ids.ParseLink(link)
}

// IsLink reports whether argument is a link of the scheme levimc.
func IsLink(argument string) bool {
	return ids.IsLink(argument)
}

// LinkFromArgs extracts a levimc: link from command-line arguments (--uri
// <link>, --uri=<link>, or <link>).
func LinkFromArgs(arguments []string) (string, bool) {
	return ids.LinkFromArgs(arguments)
}

// ParseVersion parses a strict SemVer 2.0.0 version without a leading "v".
func ParseVersion(version string) (SemVer, bool) {
	return versions.Parse(version)
}

// CompareVersions compares two SemVer versions by precedence: negative, 0 or positive.
func CompareVersions(a, b string) int {
	return versions.Compare(a, b)
}

// IsPrerelease reports whether version is a prerelease.
func IsPrerelease(version string) bool {
	return versions.IsPrerelease(version)
}

// IsStable reports whether version is not a prerelease.
func IsStable(version string) bool {
	return versions.IsStable(version)
}

// Satisfies reports whether version satisfies range. An invalid range is
// satisfied by no version.
func Satisfies(version, rng string) bool {
	return versions.Satisfies(version, rng)
}

// ParseGameVersion parses a build of the game, one rule for the server and the client.
func ParseGameVersion(build string) (GameVersion, bool) {
	return versions.ParseGame(build)
}

// GamesEqual reports whether two game build strings name the same build.
func GamesEqual(a, b string) bool {
	return versions.GamesEqual(a, b)
}

// OpenDirectory opens a directory archive at path.
func OpenDirectory(path string) (StreamArchiveReader, error) {
	return sources.Directory(path)
}

// OpenZip opens a ZIP archive at path.
func OpenZip(path string) (StreamArchiveReader, error) {
	return sources.Zip(path)
}

// ParsePackageFile reads a lip.toml document with templates rendered.
func ParsePackageFile(text []byte) (*PackageFile, error) {
	return packagefile.Parse(text)
}

// ReadState reads the state file of workspace; nil, nil when none exists.
func ReadState(workspace string) (*StateFile, error) {
	return packagefile.ReadState(workspace)
}

// InitPackage initializes lip.toml in directory.
func InitPackage(ctx context.Context, directory string, options InitOptions) (*PackageFile, error) {
	return packagefile.Init(ctx, directory, options)
}

// MigratePackage migrates tooth.json in directory to lip.toml.
func MigratePackage(ctx context.Context, directory string, answer Asker) (*PackageFile, error) {
	return packagefile.Migrate(ctx, directory, answer)
}

// NormalizeGithubProxy validates and normalizes a github_proxy value; fails
// with ERR_PKG_INVALID_GITHUB_PROXY when invalid.
func NormalizeGithubProxy(value string) (string, error) {
	return config.NormalizeGithubProxy(value)
}

// IsValidGithubProxy reports whether value is a valid github_proxy value.
func IsValidGithubProxy(value string) bool {
	return config.IsValidGithubProxy(value)
}

// RewriteGithubURL rewrites a GitHub request URL through proxy, or returns nil when no
// proxy applies.
func RewriteGithubURL(proxy string, u *url.URL) *url.URL {
	return config.RewriteGithubURL(proxy, u)
}

// IsMainlandChina reports whether timeZone and locales indicate mainland China.
func IsMainlandChina(timeZone string, locales []string) bool {
	return config.IsMainlandChina(timeZone, locales)
}
