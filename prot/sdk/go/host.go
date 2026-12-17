// The public API of the Go SDK of lip: this file is normative. It declares
// every exported identifier of this package that the SDK promises, with its
// exact signature; an identifier of the package that is not declared here is
// not part of the API (prot/lip-protocol.7.scd). What the declarations do is
// defined by prot/lip-sdk.3.scd and the other pages of prot/.
//
// This is an interface stub, not code: every function and method body is
// { panic("stub") }, struct types list only their exported fields, and this
// file is not part of any Go build (prot/ has no go.mod).

// Package host defines the host interfaces, Progress, HookConfirmation and
// Unattended confirmer passed explicitly to SDK operations (prot/lip-sdk.3.scd,
// "host", "Host interfaces", "Progress").
package host // import "github.com/LiteLDev/lip/sdk/go/host"

import (
	"context"
	"net/http"
	"net/url"

	"github.com/LiteLDev/lip/sdk/go/versions"
)

// ProgressStage identifies the phase measured by a Progress record
// (prot/lip-sdk.3.scd, "Progress").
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
// (prot/lip-sdk.3.scd, "Progress").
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
// (prot/lip-sdk.3.scd, "Progress").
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
// (prot/lip-workspace.7.scd, "Confirming hook commands").
type HookConfirmation struct {
	Identity  string   `json:"identity"`
	Version   string   `json:"version"`
	Uninstall bool     `json:"uninstall"`
	Commands  []string `json:"commands"`
}

// GameProvider provides and installs the game of a workspace
// (prot/lip-sdk.3.scd, "Host interfaces"). The SDK never uninstalls the game.
type GameProvider interface {
	Installed(ctx context.Context, workspace string) (*versions.GameVersion, error)
	Install(ctx context.Context, workspace string, version versions.GameVersion, build string, progress Reporter) error
}

// CommandRunner runs hook commands in a workspace for the SDK
// (prot/lip-sdk.3.scd, "Host interfaces"; prot/lip-workspace.7.scd, "Running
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
// (prot/lip-sdk.3.scd, "Host interfaces").
type Confirmer interface {
	ConfirmHooks(ctx context.Context, packages []HookConfirmation) (bool, error)
	ConfirmGame(ctx context.Context, current *versions.GameVersion, wanted versions.GameVersion) (bool, error)
}

// Unattended is the ready-made Confirmer for hosts that can ask nobody and
// assume yes (prot/lip-sdk.3.scd, "Unattended hosts"): ConfirmHooks answers
// true and ConfirmGame answers false.
var Unattended Confirmer

// Environment tells the SDK about the host system (prot/lip-sdk.3.scd, "Host
// interfaces"). The SDK reads no system directory, environment variable,
// setting or proxy directly.
type Environment interface {
	AppName() string
	UserAgent() string
	Platform() string
	ConfigDir() string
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
// (prot/lip-sdk.3.scd, "host").
type Host struct {
	GameProvider  GameProvider
	CommandRunner CommandRunner
	Reporter      Reporter
	Confirmer     Confirmer
	Environment   Environment
}
