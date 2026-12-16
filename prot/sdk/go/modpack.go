// The public API of the Go SDK of lip: this file is normative. It declares
// every exported identifier of this package that the SDK promises, with its
// exact signature; an identifier of the package that is not declared here is
// not part of the API. What the declarations do is defined by the other pages
// of prot/, which the doc comments name.
//
// This is an interface stub, not code: every function and method body is
// { panic("stub") }, struct types list only their exported fields, and this
// file is not part of any Go build (prot/ has no go.mod).

// Package modpack exports a game instance as a modpack: a package ZIP
// archive with lip.toml at its root (LiteLDev/LeviLauncher#311). Everything
// installed from outside the instance (remote packages, LeviLamina among
// them) becomes an exact-version dependency; only what exists nowhere else
// (worlds, packs and mods added by hand, files of local packages) and the
// configuration of mods is put into the archive.
package modpack // import "github.com/LiteLDev/lip/sdk/go/modpack"

import (
	"context"
	"errors"
	"io"

	"github.com/LiteLDev/lip/sdk/go/packagefile"
	"github.com/LiteLDev/lip/sdk/go/pkgmodel"
)

// ErrInvalidMeta is returned, wrapped, when the meta makes no valid package
// file (e.g. an id that is not a Go module path).
var ErrInvalidMeta = errors.New("invalid modpack metadata")

// ErrNoGameVersion is returned when the plan has no game version for the
// game dependency (Source.Game).
var ErrNoGameVersion = errors.New("the game version of the instance is unknown")

// Kind is what an item of a plan is.
type Kind string

const (
	// KindDependency is a package installed from outside the instance,
	// exported as an exact-version dependency.
	KindDependency Kind = "dependency"

	// KindConfig is the configuration files of a mod of a package.
	KindConfig Kind = "config"

	// KindWorld is a world that no package installed.
	KindWorld Kind = "world"

	// KindBehaviorPack, KindResourcePack and KindSkinPack are packs that no
	// package installed.
	KindBehaviorPack Kind = "behaviorPack"
	KindResourcePack Kind = "resourcePack"
	KindSkinPack     Kind = "skinPack"

	// KindMod is a mod folder that no package installed, or a mod
	// imported as its content package.
	KindMod Kind = "mod"

	// KindAddon is an add-on imported as its content package.
	KindAddon Kind = "addon"

	// KindLocalPackage is the files of a package installed from a local file.
	KindLocalPackage Kind = "localPackage"
)

// Item is one thing an export can share.
type Item struct {
	// ID identifies the item in a selection, e.g. "world:My World".
	ID   string `json:"id"`
	Kind Kind   `json:"kind"`
	// Name is the name to show: the package id, world or pack name, or mod
	// folder.
	Name string `json:"name"`
	// Detail is the version of a dependency or pack, or the folder of a
	// world.
	Detail string `json:"detail,omitempty"`
	// Size is the size in bytes of the files put into the archive; 0 for a
	// dependency.
	Size int64 `json:"size"`
	// Files are the workspace-relative files put into the archive, for
	// configuration and local packages.
	Files []string `json:"files,omitempty"`
	// Required is true for an item that cannot be left out: a dependency.
	Required bool `json:"required"`
	// Owner is, for configuration, the dependency item of the package whose
	// mod it configures; leaving that dependency out leaves it out.
	Owner string `json:"owner,omitempty"`
	// contains filtered or unexported fields
}

// Plan is what exporting an instance shares. Every export is a modpack
// ("@modpack") whose game dependency (pkgmodel.MinecraftID) is the game
// version of the instance, with LeviLamina when the instance has it.
type Plan struct {
	Items []Item `json:"items"`
	// Game is the version of the game dependency, the game version of the
	// instance as a SemVer version (Source.Game).
	Game string `json:"game"`
	// LeviLamina is the version of LeviLamina the pack depends on, "" when
	// the instance has none.
	LeviLamina string `json:"leviLamina,omitempty"`
}

// BuildPlan reads what exporting the instance shares. Mods, packs, add-ons
// and worlds, whether no package installed them or they are content
// packages of levimc.internal (imported by hand), are embedded as assets of
// their type ("mcmod", "mcpack", "mcaddon", "mcworld"): never dependencies,
// never files under files/.
func BuildPlan(src Source) (*Plan, error) { panic("stub") }

// Manifest is the lip.toml of the export of the plan.
func (p *Plan) Manifest(sel Selection, meta Meta, platform string) ([]byte, error) { panic("stub") }

// Write writes the export of the plan as a ZIP archive to out.
func (p *Plan) Write(ctx context.Context, src Source, sel Selection, meta Meta, out io.Writer, progress Progress) error {
	panic("stub")
}

// Source is the instance an export reads.
type Source struct {
	// InstanceDir is the instance folder, the package workspace.
	InstanceDir string
	// Lock is the package state of the instance; nil when it has none.
	Lock *packagefile.LockFile
	// Platform is the platform of the exported entry, e.g. "win-x64".
	Platform string
	// Game is the game version of the instance as a SemVer version a.b.c
	// (pkgmodel.ClientGameVersions), the version of the game dependency of the
	// export; an export without one fails with ErrNoGameVersion.
	Game string
	// BehaviorPacks, ResourcePacks and SkinPacks are the shared pack
	// folders; WorldsDir is the worlds folder of the exported player. A
	// folder that is "" is not exported.
	BehaviorPacks, ResourcePacks, SkinPacks, WorldsDir string
}

// Meta is what the exported package file says about the pack.
type Meta struct {
	ID          string `json:"id"`
	Version     string `json:"version"`
	Name        string `json:"name"`
	Description string `json:"description"`
}

// Selection says which items of a plan to export; required items always are.
type Selection func(id string) bool

// Exclude is the selection of every item except the given ids.
func Exclude(ids []string) Selection { panic("stub") }

// Progress is told the bytes written of the total.
type Progress func(done, total int64)
