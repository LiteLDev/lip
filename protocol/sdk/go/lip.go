// The declarations of the lip SDK for Go. What they do is defined by
// protocol/lip-sdk.3.scd.

// Package lip is the SDK of lip, the package manager of Minecraft Bedrock. Lip
// carries out the operations on workspaces through a Host; the functions of the
// package need no Host.
package lip // import "github.com/LiteLDev/lip/sdk/go"

import (
	"context"
	"net/url"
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
	// contains filtered or unexported fields
}

// New creates a Lip of host. Fails with ERR_PKG_INVALID_ARGUMENT or
// ERR_PKG_INVALID_GITHUB_PROXY when host is not valid.
func New(host Host) (*Lip, error) { panic("stub") }

// Plan computes what Install (or Update when update is true) of requests would
// do without modifying the workspace.
func (l *Lip) Plan(ctx context.Context, workspace string, requests []string, update bool) ([]PlannedPackage, error) {
	panic("stub")
}

// Install installs requests.
func (l *Lip) Install(ctx context.Context, workspace string, requests []string, options OperationOptions) error {
	panic("stub")
}

// Update updates requests, or all explicitly installed packages when requests
// is empty.
func (l *Lip) Update(ctx context.Context, workspace string, requests []string, options OperationOptions) error {
	panic("stub")
}

// Uninstall uninstalls requests.
func (l *Lip) Uninstall(ctx context.Context, workspace string, requests []string, options OperationOptions) error {
	panic("stub")
}

// PlanSetup computes the setup plan without modifying the workspace and without
// calling Confirmer.
func (l *Lip) PlanSetup(ctx context.Context, workspace string, request SetupRequest) (*SetupPlan, error) {
	panic("stub")
}

// Setup carries out a workspace setup. Host confirms SetupPlan.LeftOut from
// PlanSetup before calling; Confirmer.ConfirmGame is asked before installing or
// changing the game.
func (l *Lip) Setup(ctx context.Context, workspace string, request SetupRequest, options OperationOptions) error {
	panic("stub")
}

// List returns explicitly and implicitly installed packages as
// "<identity>@<version>".
func (l *Lip) List(ctx context.Context, workspace string) (*InstalledList, error) { panic("stub") }

// Packages returns installed packages from the state file in installation
// order.
func (l *Lip) Packages(ctx context.Context, workspace string) ([]InstalledPackage, error) {
	panic("stub")
}

// Game returns the game of the workspace, or nil when none is installed.
func (l *Lip) Game(ctx context.Context, workspace string) (*GameVersion, error) { panic("stub") }

// HasJournal reports whether an interrupted operation needs recovery.
func (l *Lip) HasJournal(ctx context.Context, workspace string) (bool, error) { panic("stub") }

// Recover recovers an interrupted operation.
func (l *Lip) Recover(ctx context.Context, workspace string) error { panic("stub") }

// Adopt delegates unowned content discovery to Host.AssetHandler.ScanUnowned
// and records adopted packages in state.json.
func (l *Lip) Adopt(ctx context.Context, workspace string) ([]string, error) { panic("stub") }

// ReadLocal reads a local path as a content package through
// Host.SourceProvider.ReadLocal.
func (l *Lip) ReadLocal(ctx context.Context, path string) (*LocalPackage, error) {
	panic("stub")
}

// Store keeps a content package archive at <workspace>/.lip/local/<sha256> and
// returns its absolute path.
func (l *Lip) Store(ctx context.Context, workspace string, pkg *LocalPackage) (string, error) {
	panic("stub")
}

// ReleaseLocalOwner drops the state record of a droppable locally-sourced
// package owning files under pathPrefix without touching workspace files.
func (l *Lip) ReleaseLocalOwner(ctx context.Context, workspace, pathPrefix string) (bool, error) {
	panic("stub")
}

// CacheClean deletes the cache directory.
func (l *Lip) CacheClean(ctx context.Context) error { panic("stub") }

// CacheSize returns the total size in bytes of files in the cache directory.
func (l *Lip) CacheSize(ctx context.Context) (int64, error) { panic("stub") }

// ListRefs returns the refs of the git repository at u that start with one of
// prefixes, with the commit that each names.
func (l *Lip) ListRefs(ctx context.Context, u *url.URL, prefixes []string) (map[string]string, error) {
	panic("stub")
}

// IsValidID reports whether id is a valid package id.
func IsValidID(id string) bool { panic("stub") }

// IsValidVariant reports whether variant is a valid variant name.
func IsValidVariant(variant string) bool { panic("stub") }

// PackageKey returns the ASCII lowercased comparison key for id.
func PackageKey(id string) string { panic("stub") }

// Identity returns the package identity of id and variant.
func Identity(id, variant string) string { panic("stub") }

// DisplayID returns id without a leading "levimc.internal/".
func DisplayID(id string) string { panic("stub") }

// ParseSpec parses a remote repository source spec, expanding short ids; ok is
// false when spec is not valid.
func ParseSpec(spec string) (PackageSpec, bool) { panic("stub") }

// ClassifyDependency classifies a key of deps with its value. Fails with
// ERR_PKG_INVALID_ARGUMENT when the key or value is not valid.
func ClassifyDependency(key, value string) (DependencyKey, error) { panic("stub") }

// ParseLink parses a levimc: link. Fails with ERR_PKG_INVALID_ARGUMENT when
// link is not valid.
func ParseLink(link string) (DeepLink, error) { panic("stub") }

// IsLink reports whether argument is a link of the scheme levimc.
func IsLink(argument string) bool { panic("stub") }

// LinkFromArgs extracts a levimc: link from command-line arguments (--uri
// <link>, --uri=<link>, or <link>).
func LinkFromArgs(arguments []string) (string, bool) { panic("stub") }

// ParseVersion parses a strict SemVer 2.0.0 version without a leading "v".
func ParseVersion(version string) (SemVer, bool) { panic("stub") }

// CompareVersions compares two SemVer versions by precedence: negative, 0 or positive.
func CompareVersions(a, b string) int { panic("stub") }

// IsPrerelease reports whether version is a prerelease.
func IsPrerelease(version string) bool { panic("stub") }

// IsStable reports whether version is not a prerelease.
func IsStable(version string) bool { panic("stub") }

// Satisfies reports whether version satisfies range. An invalid range is
// satisfied by no version.
func Satisfies(version, rng string) bool { panic("stub") }

// ParseGameVersion parses a build of the game, one rule for the server and the client.
func ParseGameVersion(build string) (GameVersion, bool) { panic("stub") }

// GamesEqual reports whether two game build strings name the same build.
func GamesEqual(a, b string) bool { panic("stub") }

// OpenDirectory opens a directory archive at path.
func OpenDirectory(path string) (StreamArchiveReader, error) { panic("stub") }

// OpenZip opens a ZIP archive at path.
func OpenZip(path string) (StreamArchiveReader, error) { panic("stub") }

// ParsePackageFile reads a lip.toml document with templates rendered.
func ParsePackageFile(text []byte) (*PackageFile, error) { panic("stub") }

// ReadState reads the state file of workspace; nil, nil when none exists.
func ReadState(workspace string) (*StateFile, error) { panic("stub") }

// InitPackage initializes lip.toml in directory.
func InitPackage(ctx context.Context, directory string, options InitOptions) (*PackageFile, error) {
	panic("stub")
}

// MigratePackage migrates tooth.json in directory to lip.toml.
func MigratePackage(ctx context.Context, directory string, answer Asker) (*PackageFile, error) {
	panic("stub")
}

// NormalizeGithubProxy validates and normalizes a github_proxy value; fails
// with ERR_PKG_INVALID_GITHUB_PROXY when invalid.
func NormalizeGithubProxy(value string) (string, error) { panic("stub") }

// IsValidGithubProxy reports whether value is a valid github_proxy value.
func IsValidGithubProxy(value string) bool { panic("stub") }

// RewriteGithubURL rewrites a GitHub request URL through proxy, or returns nil when no
// proxy applies.
func RewriteGithubURL(proxy string, u *url.URL) *url.URL { panic("stub") }

// IsMainlandChina reports whether timeZone and locales indicate mainland China.
func IsMainlandChina(timeZone string, locales []string) bool { panic("stub") }
