// Package host defines what a host gives to the SDK, Host, and what its
// interfaces exchange with it (protocol/lip-sdk.3.scd, "Host", "Host
// interfaces", "Progress").
package host

import (
	"context"
	"encoding/json"
	"io"
	"net/http"

	"github.com/LiteLDev/lip/sdk/go/internal/versions"
)

// ProgressStage identifies the phase measured by a Progress record
// (protocol/lip-sdk.3.scd, "Progress").
type ProgressStage string

const (
	StageTask       ProgressStage = "task"
	StageResolve    ProgressStage = "resolve"
	StageGitFetch   ProgressStage = "git_fetch"
	StageDownload   ProgressStage = "download"
	StageExtract    ProgressStage = "extract"
	StagePlace      ProgressStage = "place"
	StageScripts    ProgressStage = "scripts"
	StageRemove     ProgressStage = "remove"
	StageCacheClean ProgressStage = "cache_clean"
)

// ProgressUnit identifies what Current and Total count in a Progress record
// (protocol/lip-sdk.3.scd, "Progress").
type ProgressUnit string

const (
	UnitPackages ProgressUnit = "packages"
	UnitObjects  ProgressUnit = "objects"
	UnitBlobs    ProgressUnit = "blobs"
	UnitBytes    ProgressUnit = "bytes"
	UnitFiles    ProgressUnit = "files"
	UnitCommands ProgressUnit = "commands"
)

// Progress is one measured progress record reported to Reporter
// (protocol/lip-sdk.3.scd, "Progress").
type Progress struct {
	ID      string        `json:"id"`
	Stage   ProgressStage `json:"stage"`
	Package *string       `json:"package,omitempty"`
	Unit    ProgressUnit  `json:"unit"`
	Current int64         `json:"current"`
	Total   int64         `json:"total"`
	Done    bool          `json:"done"`
}

// HookConfirmation describes a package whose hook commands need confirmation
// (protocol/lip-workspace.7.scd, "Confirming hook commands").
type HookConfirmation struct {
	Identity  string   `json:"identity"`
	Version   string   `json:"version"`
	Uninstall bool     `json:"uninstall"`
	Commands  []string `json:"commands"`
}

// ArchiveReader is a read-only archive interface exchanged between the SDK and
// host interfaces (protocol/lip-sdk.3.scd, "Host interfaces").
type ArchiveReader interface {
	Files() []string
	Open(ctx context.Context, file string) ([]byte, error)
	Close() error
}

// StreamArchiveReader is an optional ArchiveReader that gives the content of a
// file as a stream of the bytes Open returns; the caller closes it
// (protocol/lip-sdk.3.scd, "Host interfaces").
type StreamArchiveReader interface {
	ArchiveReader
	OpenStream(ctx context.Context, file string) (io.ReadCloser, error)
}

// AssetPlanRequest is passed to AssetHandler.PlanInstall during early
// validation (protocol/lip-sdk.3.scd, "Host interfaces").
type AssetPlanRequest struct {
	Workspace       string          `json:"workspace"`
	PackageIdentity string          `json:"packageIdentity"`
	PackageVersion  string          `json:"packageVersion"`
	AssetType       string          `json:"assetType"`
	AssetHint       string          `json:"assetHint"`
	Archive         ArchiveReader   `json:"-"`
	ExistingState   json.RawMessage `json:"existingState,omitempty"`
}

// PlannedWrite is one file write planned by AssetHandler.PlanInstall
// (protocol/lip-sdk.3.scd, "Host interfaces").
type PlannedWrite struct {
	Dest          string        `json:"dest"`
	SourceArchive ArchiveReader `json:"-"`
	SourceKey     *string       `json:"sourceKey,omitempty"`
	Content       []byte        `json:"-"`
	Owned         bool          `json:"owned"`
	SkipIfExists  bool          `json:"skipIfExists"`
}

// AssetPlanResult is returned by AssetHandler.PlanInstall (protocol/lip-sdk.3.scd,
// "Host interfaces").
type AssetPlanResult struct {
	Writes []PlannedWrite  `json:"writes"`
	State  json.RawMessage `json:"state,omitempty"`
}

// PackageAssetState describes one package's files, asset types and persisted
// asset_data passed to AssetHandler.FinalizeAssets and ScanUnowned.
type PackageAssetState struct {
	Identity   string                     `json:"identity"`
	Files      []string                   `json:"files"`
	AssetTypes []string                   `json:"assetTypes"`
	AssetData  map[string]json.RawMessage `json:"assetData,omitempty"`
}

// AssetFinalizeRequest is passed to AssetHandler.FinalizeAssets inside the
// active transaction before commit (protocol/lip-sdk.3.scd, "Host interfaces").
type AssetFinalizeRequest struct {
	Workspace   string              `json:"workspace"`
	Installed   []PackageAssetState `json:"installed"`
	Uninstalled []PackageAssetState `json:"uninstalled"`
}

// FileWrite is one journaled file write returned by
// AssetHandler.FinalizeAssets (protocol/lip-sdk.3.scd, "Host interfaces").
type FileWrite struct {
	Path    string `json:"path"`
	Content []byte `json:"-"`
}

// UnownedScanRequest is passed to AssetHandler.ScanUnowned during Lip.Adopt
// (protocol/lip-sdk.3.scd, "Host interfaces").
type UnownedScanRequest struct {
	Workspace string              `json:"workspace"`
	Side      string              `json:"side"`
	Platform  string              `json:"platform"`
	Installed []PackageAssetState `json:"installed"`
}

// AdoptedContent is one unowned content item returned by
// AssetHandler.ScanUnowned (protocol/lip-sdk.3.scd, "Host interfaces").
type AdoptedContent struct {
	ID              string                     `json:"id"`
	Version         string                     `json:"version"`
	Name            string                     `json:"name"`
	AssetType       string                     `json:"assetType"`
	Label           string                     `json:"label"`
	Manifest        []byte                     `json:"-"`
	ContentPath     string                     `json:"contentPath"`
	ContentFileName string                     `json:"contentFileName"`
	Files           []string                   `json:"files"`
	AssetData       map[string]json.RawMessage `json:"assetData,omitempty"`
}

// AssetHandler handles non-built-in asset types (any asset type other than
// "self" and "zip") in two transactional phases and discovers unowned content
// during Lip.Adopt (protocol/lip-sdk.3.scd, "Host interfaces").
type AssetHandler interface {
	Handles(assetType string) bool
	PlanInstall(ctx context.Context, req AssetPlanRequest) (*AssetPlanResult, error)
	FinalizeAssets(ctx context.Context, req AssetFinalizeRequest) ([]FileWrite, error)
	ScanUnowned(ctx context.Context, req UnownedScanRequest) ([]AdoptedContent, error)
}

// SourceQuery identifies a remote source location and workspace environment for
// SourceProvider (protocol/lip-sdk.3.scd, "Host interfaces").
type SourceQuery struct {
	Location    string                `json:"location"`
	Variant     string                `json:"variant"`
	Side        string                `json:"side"`
	Platform    string                `json:"platform"`
	GameVersion *versions.GameVersion `json:"gameVersion,omitempty"`
}

// ProvidedVersion is one candidate version returned by
// SourceProvider.ListVersions (protocol/lip-sdk.3.scd, "Host interfaces").
type ProvidedVersion struct {
	Version string `json:"version"`
}

// ProvidedPackage is a synthetic package returned by SourceProvider.ReadPackage
// or SourceProvider.ReadLocal (protocol/lip-sdk.3.scd, "Host interfaces").
type ProvidedPackage struct {
	Manifest    []byte        `json:"-"`
	Archive     ArchiveReader `json:"-"`
	LocalStore  bool          `json:"localStore"`
	ContentType *string       `json:"contentType,omitempty"`
	Name        *string       `json:"name,omitempty"`
}

// SourceProvider resolves third-party remote sources (such as CurseForge) and
// local content packages not natively recognized by the core SDK
// (protocol/lip-sdk.3.scd, "Host interfaces").
type SourceProvider interface {
	HandlesLocation(location string) bool
	ListVersions(ctx context.Context, query SourceQuery) ([]ProvidedVersion, error)
	ReadPackage(ctx context.Context, query SourceQuery, version string) (*ProvidedPackage, error)
	ReadLocal(ctx context.Context, path, side, platform string) (*ProvidedPackage, error)
}

// GameProvider provides and installs the game of a workspace
// (protocol/lip-sdk.3.scd, "Host interfaces"). The SDK never uninstalls the game.
type GameProvider interface {
	Installed(ctx context.Context, workspace string) (*versions.GameVersion, error)
	Install(ctx context.Context, workspace string, version versions.GameVersion, build string, progress Reporter) error
}

// CommandRunner runs hook commands in a workspace for the SDK
// (protocol/lip-sdk.3.scd, "Host interfaces"; protocol/lip-workspace.7.scd, "Running
// programs").
type CommandRunner interface {
	Run(ctx context.Context, directory, command string, env map[string]string, output Reporter) (int, error)
}

// Reporter receives user-facing messages and progress updates from the SDK.
// Implementations must be safe for concurrent use.
type Reporter interface {
	Info(message string)
	Success(message string)
	Warning(message string)
	Error(message string)
	Progress(record Progress)
}

// Confirmer asks the user before running hooks or installing/changing the game
// (protocol/lip-sdk.3.scd, "Host interfaces").
type Confirmer interface {
	ConfirmHooks(ctx context.Context, packages []HookConfirmation) (bool, error)
	ConfirmGame(ctx context.Context, current *versions.GameVersion, wanted versions.GameVersion) (bool, error)
}

// Environment tells the SDK about the host system (protocol/lip-sdk.3.scd,
// "Host"). Transport sends every HTTP request of the SDK and chooses its proxy.
type Environment struct {
	AppName   string            `json:"appName"`
	UserAgent string            `json:"userAgent"`
	CacheDir  string            `json:"cacheDir"`
	Transport http.RoundTripper `json:"-"`
}

// Profile is the environment of the workspaces of the host
// (protocol/lip-sdk.3.scd, "Host"): Side is "server" or "client", ProtectedDirs
// names workspace-relative root directories that are never deleted, and
// Concurrent lets operations on one workspace overlap.
type Profile struct {
	Side               string   `json:"side"`
	Platform           string   `json:"platform"`
	LegacyRoleVariants bool     `json:"legacyRoleVariants"`
	ProtectedDirs      []string `json:"protectedDirs,omitempty"`
	Concurrent         bool     `json:"concurrent"`
}

// Config holds the settings of the user that the SDK follows
// (protocol/lip-sdk.3.scd, "Host"): GithubProxy is a github_proxy value, ""
// being direct; with IgnoreScripts no hook command runs.
type Config struct {
	GithubProxy   string `json:"githubProxy"`
	IgnoreScripts bool   `json:"ignoreScripts"`
}

// Host is what a host gives to a Lip; every interface may be nil
// (protocol/lip-sdk.3.scd, "Host").
type Host struct {
	Environment    Environment
	Profile        Profile
	Config         Config
	GameProvider   GameProvider
	CommandRunner  CommandRunner
	Reporter       Reporter
	Confirmer      Confirmer
	AssetHandler   AssetHandler
	SourceProvider SourceProvider
}
