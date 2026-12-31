// The public API of the Go SDK of lip: this file is normative. It declares
// every exported identifier of this package that the SDK promises, with its
// exact signature; an identifier of the package that is not declared here is
// not part of the API (protocol/lip-protocol.7.scd). What the declarations do is
// defined by protocol/lip-sdk.3.scd and the other pages of protocol/.
//
// This is an interface stub, not code: every function and method body is
// { panic("stub") }, struct types list only their exported fields, and this
// file is not part of any Go build (protocol/ has no go.mod).

// Package host defines the host interfaces, Progress, HookConfirmation,
// ArchiveReader, AssetHandler, SourceProvider and Unattended confirmer passed
// explicitly to SDK operations (protocol/lip-sdk.3.scd, "host", "Host interfaces",
// "Progress").
package host // import "github.com/LiteLDev/lip/sdk/go/host"

import (
	"context"
	"encoding/json"
	"net/http"
	"net/url"

	"github.com/LiteLDev/lip/sdk/go/versions"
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
// host interfaces (protocol/lip-sdk.3.scd, "host").
type ArchiveReader interface {
	Files() []string
	Open(ctx context.Context, file string) ([]byte, error)
	Close() error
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

// UnownedScanRequest is passed to AssetHandler.ScanUnowned during Engine.Adopt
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
// during Engine.Adopt (protocol/lip-sdk.3.scd, "Host interfaces").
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

// Unattended is the ready-made Confirmer for hosts that can ask nobody and
// assume yes (protocol/lip-sdk.3.scd, "Unattended hosts"): ConfirmHooks answers
// true and ConfirmGame answers false.
var Unattended Confirmer

// ConfigProvider stores the configuration for the SDK (protocol/lip-sdk.3.scd,
// "Host interfaces"): of the user when workspace is nil, otherwise of the
// workspace at that absolute path. Implementations must be safe for concurrent
// use.
type ConfigProvider interface {
	// Get returns the stored value of key, nil when it has none.
	Get(ctx context.Context, workspace *string, key string) (*string, error)
	// List returns the stored values by key.
	List(ctx context.Context, workspace *string) (map[string]string, error)
	Set(ctx context.Context, workspace *string, key, value string) error
	// Delete removes the value of key, and succeeds when it has none.
	Delete(ctx context.Context, workspace *string, key string) error
}

// Environment tells the SDK about the host system (protocol/lip-sdk.3.scd, "Host
// interfaces"). The SDK reads no system directory, environment variable,
// setting or proxy directly.
type Environment interface {
	AppName() string
	UserAgent() string
	Platform() string
	CacheDir() string
	DataDir() string
	StateDir() string
	TimeZone() string
	Locales() []string
	ProxyFor(u *url.URL) (*url.URL, error)
	GetEnv(name string) (string, bool)
	Transport() http.RoundTripper
}

// Host bundles the host interfaces passed explicitly to SDK operations
// (protocol/lip-sdk.3.scd, "host").
type Host struct {
	GameProvider   GameProvider
	CommandRunner  CommandRunner
	Reporter       Reporter
	Confirmer      Confirmer
	AssetHandler   AssetHandler
	SourceProvider SourceProvider
	ConfigProvider ConfigProvider
	Environment    Environment
}
