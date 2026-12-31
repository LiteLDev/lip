// The declarations of the lip SDK for Go. What they do is defined by
// protocol/lip-sdk.3.scd.

// Package engine carries out the workspace operations of either side.
package engine // import "github.com/LiteLDev/lip/sdk/go/engine"

import (
	"context"
	"encoding/json"

	"github.com/LiteLDev/lip/sdk/go/host"
	"github.com/LiteLDev/lip/sdk/go/versions"
)

// EngineOptions configures the environment of an Engine: Side is "server" or
// "client". Concurrent lets operations on one workspace overlap.
type EngineOptions struct {
	Side               string   `json:"side"`
	Platform           string   `json:"platform"`
	GithubProxy        *string  `json:"githubProxy,omitempty"`
	LegacyRoleVariants bool     `json:"legacyRoleVariants"`
	ProtectedDirs      []string `json:"protectedDirs,omitempty"`
	Concurrent         bool     `json:"concurrent,omitempty"`
}

// OperationOptions configures Install, Update, Uninstall and Setup.
type OperationOptions struct {
	DryRun         bool `json:"dryRun"`
	IgnoreScripts  bool `json:"ignoreScripts"`
	NoDependencies bool `json:"noDependencies"`
}

// PlannedPackage is one planned package or game change: Action is "install",
// "uninstall", "replace" or "mark".
type PlannedPackage struct {
	Identity      string                `json:"identity"`
	Version       string                `json:"version"`
	Action        string                `json:"action"`
	FromToothJSON bool                  `json:"fromToothJson"`
	Game          *versions.GameVersion `json:"game,omitempty"`
}

// SetupRequest requests a workspace setup: Build is "", "windows" or "linux".
type SetupRequest struct {
	Game          *string  `json:"game,omitempty"`
	Build         string   `json:"build"`
	Loader        bool     `json:"loader"`
	LoaderVersion *string  `json:"loaderVersion,omitempty"`
	ExtraRequests []string `json:"extraRequests"`
}

// SetupPlan is returned by Engine.PlanSetup: Packages are the planned changes
// and LeftOut are identities of incompatible explicitly-installed kept packages
// that would be uninstalled.
type SetupPlan struct {
	Packages []PlannedPackage `json:"packages"`
	LeftOut  []string         `json:"leftOut"`
}

// InstalledList splits installed packages into explicit and implicit
// "<identity>@<version>" lists.
type InstalledList struct {
	Explicit []string `json:"explicit"`
	Implicit []string `json:"implicit"`
}

// InstalledPackage is an installed package read from the state file.
type InstalledPackage struct {
	Identity    string                     `json:"identity"`
	ID          string                     `json:"id"`
	Variant     string                     `json:"variant"`
	Version     string                     `json:"version"`
	Name        *string                    `json:"name,omitempty"`
	Description *string                    `json:"description,omitempty"`
	Logo        *string                    `json:"logo,omitempty"`
	Tags        []string                   `json:"tags"`
	Explicit    bool                       `json:"explicit"`
	Ref         string                     `json:"ref"`
	Files       []string                   `json:"files"`
	AssetData   map[string]json.RawMessage `json:"assetData,omitempty"`
}

// LocalPackage is a content package read from a local path by Engine.ReadLocal.
type LocalPackage struct {
	ID       string `json:"id"`
	Version  string `json:"version"`
	Name     string `json:"name"`
	Type     string `json:"type"`
	Manifest []byte `json:"manifest"`
	// contains filtered or unexported fields
}

// Open opens an Engine for workspace in the environment of options with host
// interfaces h.
func Open(workspace string, options EngineOptions, h host.Host) (*Engine, error) { panic("stub") }

// Engine executes workspace operations on one workspace.
type Engine struct {
	// contains filtered or unexported fields
}

// Close releases resources held by the engine.
func (e *Engine) Close() error { panic("stub") }

// Plan computes what Install (or Update when update is true) of requests would
// do without modifying the workspace.
func (e *Engine) Plan(ctx context.Context, requests []string, update bool) ([]PlannedPackage, error) {
	panic("stub")
}

// Install installs requests.
func (e *Engine) Install(ctx context.Context, requests []string, options OperationOptions) error {
	panic("stub")
}

// Update updates requests, or all explicitly installed packages when requests
// is empty.
func (e *Engine) Update(ctx context.Context, requests []string, options OperationOptions) error {
	panic("stub")
}

// Uninstall uninstalls requests.
func (e *Engine) Uninstall(ctx context.Context, requests []string, options OperationOptions) error {
	panic("stub")
}

// PlanSetup computes the setup plan without modifying the workspace and without
// calling Confirmer.
func (e *Engine) PlanSetup(ctx context.Context, request SetupRequest) (*SetupPlan, error) {
	panic("stub")
}

// Setup carries out a workspace setup. Host confirms SetupPlan.LeftOut from
// PlanSetup before calling; Confirmer.ConfirmGame is asked before installing or
// changing the game.
func (e *Engine) Setup(ctx context.Context, request SetupRequest, options OperationOptions) error {
	panic("stub")
}

// List returns explicitly and implicitly installed packages as
// "<identity>@<version>".
func (e *Engine) List(ctx context.Context) (*InstalledList, error) { panic("stub") }

// Packages returns installed packages from the state file in installation
// order.
func (e *Engine) Packages(ctx context.Context) ([]InstalledPackage, error) { panic("stub") }

// Game returns the game of the workspace, or nil when none is installed.
func (e *Engine) Game(ctx context.Context) (*versions.GameVersion, error) { panic("stub") }

// HasJournal reports whether an interrupted operation needs recovery.
func (e *Engine) HasJournal(ctx context.Context) (bool, error) { panic("stub") }

// Recover recovers an interrupted operation.
func (e *Engine) Recover(ctx context.Context) error { panic("stub") }

// Adopt delegates unowned content discovery to Host.AssetHandler.ScanUnowned
// and records adopted packages in state.json.
func (e *Engine) Adopt(ctx context.Context) ([]string, error) { panic("stub") }

// ReadLocal reads a local path as a content package through
// Host.SourceProvider.ReadLocal.
func (e *Engine) ReadLocal(ctx context.Context, path string) (*LocalPackage, error) {
	panic("stub")
}

// Store keeps a content package archive at <workspace>/.lip/local/<sha256> and
// returns its absolute path.
func (e *Engine) Store(ctx context.Context, pkg *LocalPackage) (string, error) { panic("stub") }

// ReleaseLocalOwner drops the state record of a droppable locally-sourced
// package owning files under pathPrefix without touching workspace files.
func (e *Engine) ReleaseLocalOwner(ctx context.Context, pathPrefix string) (bool, error) {
	panic("stub")
}

// CacheClean deletes the cache directory.
func (e *Engine) CacheClean(ctx context.Context) error { panic("stub") }

// CacheSize returns the total size in bytes of files in the cache directory.
func (e *Engine) CacheSize(ctx context.Context) (int64, error) { panic("stub") }
