// The public API of the Go SDK of lip: this file is normative. It declares
// every exported identifier of this package that the SDK promises, with its
// exact signature; an identifier of the package that is not declared here is
// not part of the API (prot/lip-protocol.7.scd). What the declarations do is
// defined by prot/lip-sdk.3.scd and the other pages of prot/.
//
// This is an interface stub, not code: every function and method body is
// { panic("stub") }, struct types list only their exported fields, and this
// file is not part of any Go build (prot/ has no go.mod).

// Package engine carries out the workspace operations of either side
// (prot/lip-sdk.3.scd, "engine"; prot/lip-workspace.7.scd; prot/lip-setup.1.scd).
package engine // import "github.com/LiteLDev/lip/sdk/go/engine"

import (
	"context"

	"github.com/LiteLDev/lip/sdk/go/host"
	"github.com/LiteLDev/lip/sdk/go/versions"
)

// EngineOptions configures the environment of an Engine (prot/lip-sdk.3.scd,
// "engine"): Side is "server" or "client".
type EngineOptions struct {
	Side               string         `json:"side"`
	Platform           string         `json:"platform"`
	GithubProxy        *string        `json:"githubProxy,omitempty"`
	LegacyRoleVariants bool           `json:"legacyRoleVariants"`
	BedrockLayout      *BedrockLayout `json:"bedrockLayout,omitempty"`
	CurseForgeAPIKey   *string        `json:"curseForgeApiKey,omitempty"`
}

// BedrockLayout specifies the directories of Bedrock content in a workspace
// (prot/lip-workspace.7.scd, "Bedrock content").
type BedrockLayout struct {
	BehaviorPacks           string   `json:"behaviorPacks"`
	ResourcePacks           string   `json:"resourcePacks"`
	SkinPacks               string   `json:"skinPacks"`
	Worlds                  string   `json:"worlds"`
	WorldsUnavailableReason *string  `json:"worldsUnavailableReason,omitempty"`
	TargetWorlds            []string `json:"targetWorlds,omitempty"`
	ActivatesLevel          bool     `json:"activatesLevel"`
	UnavailableReason       *string  `json:"unavailableReason,omitempty"`
}

// OperationOptions configures Install, Update, Uninstall and Setup
// (prot/lip-sdk.3.scd, "engine").
type OperationOptions struct {
	DryRun         bool `json:"dryRun"`
	IgnoreScripts  bool `json:"ignoreScripts"`
	NoDependencies bool `json:"noDependencies"`
}

// PlannedPackage is one planned package or game change (prot/lip-sdk.3.scd,
// "engine", PlannedPackage): Action is "install", "uninstall", "replace" or
// "mark".
type PlannedPackage struct {
	Identity      string                `json:"identity"`
	Version       string                `json:"version"`
	Action        string                `json:"action"`
	FromToothJSON bool                  `json:"fromToothJson"`
	Game          *versions.GameVersion `json:"game,omitempty"`
}

// SetupRequest requests a single-transaction atomic workspace setup
// (prot/lip-setup.1.scd; prot/lip-sdk.3.scd, "Workspace setup"): Build is "",
// "windows" or "linux".
type SetupRequest struct {
	Game          *string  `json:"game,omitempty"`
	Build         string   `json:"build"`
	Loader        bool     `json:"loader"`
	LoaderVersion *string  `json:"loaderVersion,omitempty"`
	ExtraRequests []string `json:"extraRequests"`
}

// SetupPlan is returned by Engine.PlanSetup (prot/lip-sdk.3.scd, "Workspace
// setup"): Packages are the planned changes and LeftOut are identities of
// incompatible explicitly-installed kept packages that would be uninstalled.
type SetupPlan struct {
	Packages []PlannedPackage `json:"packages"`
	LeftOut  []string         `json:"leftOut"`
}

// InstalledList splits installed packages into explicit and implicit
// "<identity>@<version>" lists (prot/lip-list.1.scd).
type InstalledList struct {
	Explicit []string `json:"explicit"`
	Implicit []string `json:"implicit"`
}

// InstalledPackage is an installed package read from the state file
// (prot/lip-sdk.3.scd, "engine").
type InstalledPackage struct {
	Identity    string   `json:"identity"`
	ID          string   `json:"id"`
	Variant     string   `json:"variant"`
	Version     string   `json:"version"`
	Name        *string  `json:"name,omitempty"`
	Description *string  `json:"description,omitempty"`
	Logo        *string  `json:"logo,omitempty"`
	Tags        []string `json:"tags"`
	Explicit    bool     `json:"explicit"`
	Ref         string   `json:"ref"`
	Files       []string `json:"files"`
	Worlds      []string `json:"worlds,omitempty"`
}

// LocalPackage is a content package read from a local path by ReadLocal
// (prot/lip-sdk.3.scd, "engine").
type LocalPackage struct {
	ID       string `json:"id"`
	Version  string `json:"version"`
	Name     string `json:"name"`
	Type     string `json:"type"`
	Manifest []byte `json:"manifest"`
	// contains filtered or unexported fields
}

// Open opens an Engine for workspace in the environment of options with host
// interfaces h (prot/lip-sdk.3.scd, "engine").
func Open(workspace string, options EngineOptions, h host.Host) (*Engine, error) { panic("stub") }

// ReadLocal reads a local path as a content package for side and platform
// (prot/lip-package.7.scd, "Content packages", "Local paths").
func ReadLocal(ctx context.Context, path, side, platform string) (*LocalPackage, error) {
	panic("stub")
}

// Engine executes workspace operations on one workspace (prot/lip-sdk.3.scd,
// "engine"; prot/lip-workspace.7.scd).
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

// Install installs requests (prot/lip-install.1.scd).
func (e *Engine) Install(ctx context.Context, requests []string, options OperationOptions) error {
	panic("stub")
}

// Update updates requests, or all explicitly installed packages when requests
// is empty (prot/lip-update.1.scd).
func (e *Engine) Update(ctx context.Context, requests []string, options OperationOptions) error {
	panic("stub")
}

// Uninstall uninstalls requests (prot/lip-uninstall.1.scd).
func (e *Engine) Uninstall(ctx context.Context, requests []string, options OperationOptions) error {
	panic("stub")
}

// PlanSetup computes the single-transaction atomic setup plan without
// modifying the workspace and without calling Confirmer (prot/lip-setup.1.scd;
// prot/lip-sdk.3.scd, "Workspace setup").
func (e *Engine) PlanSetup(ctx context.Context, request SetupRequest) (*SetupPlan, error) {
	panic("stub")
}

// Setup carries out a single-transaction atomic workspace setup
// (prot/lip-setup.1.scd; prot/lip-sdk.3.scd, "Workspace setup"). Host confirms
// SetupPlan.LeftOut from PlanSetup before calling; Confirmer.ConfirmGame is
// asked before installing or changing the game.
func (e *Engine) Setup(ctx context.Context, request SetupRequest, options OperationOptions) error {
	panic("stub")
}

// List returns explicitly and implicitly installed packages as
// "<identity>@<version>" (prot/lip-list.1.scd).
func (e *Engine) List(ctx context.Context) (*InstalledList, error) { panic("stub") }

// Packages returns installed packages from the state file in installation order.
func (e *Engine) Packages(ctx context.Context) ([]InstalledPackage, error) { panic("stub") }

// Game returns the game of the workspace, or nil when none is installed
// (prot/lip-workspace.7.scd, "The game").
func (e *Engine) Game(ctx context.Context) (*versions.GameVersion, error) { panic("stub") }

// HasJournal reports whether an interrupted operation left .lip/journal in the
// workspace (prot/journal.5.scd).
func (e *Engine) HasJournal(ctx context.Context) (bool, error) { panic("stub") }

// Recover acquires the workspace lock and recovers an interrupted operation
// (prot/journal.5.scd, "Recovery").
func (e *Engine) Recover(ctx context.Context) error { panic("stub") }

// Adopt adopts unowned content in the workspace and returns the adopted
// identities (prot/lip-workspace.7.scd, "Adoption").
func (e *Engine) Adopt(ctx context.Context) ([]string, error) { panic("stub") }

// Store keeps a content package archive at <workspace>/.lip/local/<sha256> and
// returns its absolute path (prot/lip-sdk.3.scd, "Local content").
func (e *Engine) Store(ctx context.Context, pkg *LocalPackage) (string, error) { panic("stub") }

// ImportLocalMod installs the content package of a local mod at path and
// returns its identity (prot/lip-workspace.7.scd, "Content packages").
func (e *Engine) ImportLocalMod(ctx context.Context, path string) (string, error) { panic("stub") }

// ReleaseLocalMod uninstalls the content package of a local mod by identity.
func (e *Engine) ReleaseLocalMod(ctx context.Context, identity string) error { panic("stub") }

// ImportModFolder copies directory into mods/<folder>/ and drops any droppable
// local-mod owner in one transaction (prot/lip-sdk.3.scd, "Mod folders").
func (e *Engine) ImportModFolder(ctx context.Context, folder, directory string, replace func(string) bool) (bool, error) {
	panic("stub")
}

// ReleaseModFolder drops the state record of a droppable local-mod owner of
// mods/<folder>/ before deletion (prot/lip-sdk.3.scd, "Mod folders").
func (e *Engine) ReleaseModFolder(ctx context.Context, folder string) (bool, error) { panic("stub") }

// CacheClean deletes the cache directory (prot/lip-cache.1.scd).
func (e *Engine) CacheClean(ctx context.Context) error { panic("stub") }

// CacheSize returns the total size in bytes of files in the cache directory
// (prot/lip-cache.1.scd).
func (e *Engine) CacheSize(ctx context.Context) (int64, error) { panic("stub") }
