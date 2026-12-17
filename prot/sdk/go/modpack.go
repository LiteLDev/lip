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

// LeviLaminaID is the package id of the loader, an optional dependency of an
// exported modpack.
const LeviLaminaID = "github.com/LiteLDev/LeviLamina"

// Kind is what an item of a plan is: the kinds of lip-sdk(3), "modpack".
type Kind string

const (
	// KindMod is a mod folder that no package installed, or a mod imported
	// as its content package.
	KindMod Kind = "mod"
	// KindBehaviorPack, KindResourcePack and KindSkinPack are packs that no
	// package installed, or that were imported as their content package (an
	// add-on is the kind of its first pack: a behavior pack, else a resource
	// pack).
	KindBehaviorPack Kind = "behaviorPack"
	KindResourcePack Kind = "resourcePack"
	KindSkinPack     Kind = "skinPack"
	// KindWorld is a world that no package installed, or that was imported
	// as its content package.
	KindWorld Kind = "world"
	// KindConfig is the configuration files of a mod of a package.
	KindConfig Kind = "config"
	// KindFile is the files of a package installed from a local file.
	KindFile Kind = "file"
)

// Item is one thing an export can put into the archive.
type Item struct {
	// ID identifies the item in a selection, e.g. "world:My World".
	ID   string `json:"id"`
	Kind Kind   `json:"kind"`
	// Name is the name to show: the package id, world or pack name, or mod
	// folder.
	Name string `json:"name"`
	// Detail is the version of a pack, mod or package, or the folder of a
	// world.
	Detail string `json:"detail,omitempty"`
	// Size is the size in bytes of the files put into the archive.
	Size int64 `json:"size"`
	// Files are the workspace-relative files put into the archive, for
	// KindConfig and KindFile.
	Files []string `json:"files,omitempty"`
	// Required is true for an item that cannot be left out; no item is
	// (only a Dependency may be).
	Required bool `json:"required"`

	// Owner is, for configuration, the ID of the Dependency of the package
	// whose mod it configures; leaving that dependency out leaves it out.
	Owner string `json:"owner,omitempty"`
}

// Dependency is a package installed from outside the instance, which the
// export depends on at its installed version instead of putting it into the
// archive.
type Dependency struct {
	// ID identifies the dependency in a selection: "dependency:<Identity>".
	ID string `json:"id"`
	// Identity is the dependency key: the package id, then '#' and the
	// variant when not "".
	Identity string `json:"identity"`
	// Name is the name to show.
	Name string `json:"name"`
	// Version is the installed version, the exact version depended on.
	Version string `json:"version"`
	// Required is true for a dependency that cannot be left out: LeviLamina.
	Required bool `json:"required"`
}

// Plan is what exporting an instance or a server workspace shares. Every export is a modpack
// (the fake dependency "@modpack") whose game dependency is
// github.com/LiteLDev/minecraft (pkgmodel.MinecraftID) at the game version
// of the instance, with LeviLamina when the instance has it.
type Plan struct {
	Dependencies []Dependency `json:"dependencies"`
	Items        []Item       `json:"items"`
	// Game is the version of the game dependency, the game version of the
	// instance as a SemVer version (Source.Game).
	Game string `json:"game"`
	// GameBuildHint is the variant of the game dependency (Source.GameBuildHint).
	GameBuildHint string `json:"gameBuildHint,omitempty"`
	// LeviLamina is the version of LeviLamina the pack depends on, "" when
	// the instance has none.
	LeviLamina string `json:"leviLamina,omitempty"`
}

// Source is the instance an export reads.
type Source struct {
	// InstanceDir is the instance folder, the package workspace.
	InstanceDir string
	// Lock is the package state of the instance; nil when it has none.
	Lock *packagefile.LockFile
	// Platform is the platform of the exported entry, e.g. "win-x64".
	Platform string
	// Game is the range of the game dependency of the export: the patch of
	// the game of the instance, or its release when it has no patch
	// (prot/lip-package.7.scd, "Game versions"); an export without one fails
	// with ErrNoGameVersion.
	Game string
	// GameBuildHint is the build of the game of the instance: "" for a client
	// instance, "windows" or "linux" for a server workspace; any other value
	// fails the export with ErrInvalidMeta. A client instance exports an entry
	// of the side "client" that depends on github.com/LiteLDev/minecraft; a
	// server workspace one of the side "server", with the worlds of its
	// worlds/ (WorldsDir is then not read), that depends on
	// github.com/LiteLDev/minecraft, or github.com/LiteLDev/minecraft#linux
	// when GameBuildHint is "linux" (prot/lip-pkg.1.scd, "lip pkg export").
	GameBuildHint string
	// BehaviorPacks, ResourcePacks and SkinPacks are the shared pack
	// folders; WorldsDir is the worlds folder of the exported player. A
	// folder that is "" is not exported.
	BehaviorPacks, ResourcePacks, SkinPacks, WorldsDir string
}

// BuildPlan reads what exporting the instance shares. Mods, packs, add-ons
// and worlds, whether no package installed them or they are content
// packages of levimc.internal (imported by hand), are embedded as assets of
// their type ("mcmod", "mcpack", "mcaddon", "mcworld"): never dependencies,
// never files under files/. A GameBuildHint other than "", "windows" or
// "linux" fails it with ErrInvalidMeta.
func BuildPlan(src Source) (*Plan, error) { panic("stub") }

// Meta is what the exported package file says about the pack.
type Meta struct {
	ID          string `json:"id"`
	Version     string `json:"version"`
	Name        string `json:"name"`
	Description string `json:"description"`
}

// ErrInvalidMeta is returned, wrapped, when the meta makes no valid package
// file (e.g. an id that is not a Go module path).
var ErrInvalidMeta = errors.New("invalid modpack metadata")

// ErrNoGameVersion is returned when the plan has no game version for the
// game dependency (Source.Game).
var ErrNoGameVersion = errors.New("the game version of the instance is unknown")

// Chosen are the items that an export that leaves out the ids excluded (of
// items and dependencies) puts into the archive: those not excluded, and
// configuration only with its owner. A required item always is.
func (p *Plan) Chosen(excluded []string) []Item { panic("stub") }

// ChosenDependencies are the dependencies that an export that leaves out
// the ids excluded depends on: those not excluded, and the required ones.
func (p *Plan) ChosenDependencies(excluded []string) []Dependency { panic("stub") }

// Size is the size in bytes of the files that an export that leaves out the
// ids excluded puts into the archive (Chosen), lip.toml left out.
func (p *Plan) Size(excluded []string) int64 { panic("stub") }

// Manifest is the lip.toml of the export of the plan.
// excluded are the ids of the items and dependencies to leave out.
func (p *Plan) Manifest(excluded []string, meta Meta, platform string) ([]byte, error) { panic("stub") }

// Progress is told the bytes written of the total.
type Progress func(done, total int64)

// Write writes the export of the plan as a ZIP archive to out.
// excluded are the ids of the items and dependencies to leave out.
func (p *Plan) Write(ctx context.Context, src Source, excluded []string, meta Meta, out io.Writer, progress Progress) error {
	panic("stub")
}

// ModConfigFiles is ModConfigs.Files of lip (lip-tui(1), "Configuration"):
// the configuration files of the mod directory modDir, relative to it and
// '/'-separated: the JSON and TOML files below config/, and config.json and
// config.toml. Other files, e.g. data/config.json, are not configuration.
func ModConfigFiles(modDir string) []string { panic("stub") }

// IsConfigPath reports whether a workspace-relative path is a configuration
// file of a mod: mods/<mod>/config/**/*.{json,toml} or
// mods/<mod>/config.{json,toml}.
func IsConfigPath(rel string) bool { panic("stub") }
