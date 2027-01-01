package lip

import (
	"github.com/LiteLDev/lip/sdk/go/internal/engine"
	"github.com/LiteLDev/lip/sdk/go/internal/ids"
	"github.com/LiteLDev/lip/sdk/go/internal/packagefile"
	"github.com/LiteLDev/lip/sdk/go/internal/versions"
)

// PackageSpec is a parsed remote repository spec <id>[#<variant>][@<version>].
type PackageSpec = ids.PackageSpec

// DependencyKey is a classified key of deps: Kind is "fake", "ignored",
// "virtual" or "normal".
type DependencyKey = ids.DependencyKey

// DeepLink is a parsed levimc: link: Side is "server", "client" or "".
type DeepLink = ids.DeepLink

// SemVer is a parsed SemVer 2.0.0 version without a leading "v".
type SemVer = versions.SemVer

// GameVersion is a build of the game.
type GameVersion = versions.GameVersion

// PackageFile is a parsed package file with templates rendered.
type PackageFile = packagefile.PackageFile

// Info is the info table of a package file.
type Info = packagefile.Info

// VariantEntries groups the entries of one variant.
type VariantEntries = packagefile.VariantEntries

// Entry is one entry of a variant.
type Entry = packagefile.Entry

// Dependency is a dependency key and version range.
type Dependency = packagefile.Dependency

// Asset is an asset of an entry.
type Asset = packagefile.Asset

// Place is one placement mapping of an asset.
type Place = packagefile.Place

// Hooks holds the hook commands of an entry.
type Hooks = packagefile.Hooks

// StateFile is .lip/state.json.
type StateFile = packagefile.StateFile

// StateGame is the game recorded in a state file: BuildHint is "", "windows" or
// "linux".
type StateGame = packagefile.StateGame

// StatePackage is an installed package in a state file.
type StatePackage = packagefile.StatePackage

// OverriddenFile is a file of another installed package overridden by a package.
type OverriddenFile = packagefile.OverriddenFile

// InitOptions configures InitPackage.
type InitOptions = packagefile.InitOptions

// Asker asks the user for values needed by MigratePackage and reports migration notes.
type Asker = packagefile.Asker

// OperationOptions configures Install, Update, Uninstall and Setup.
type OperationOptions = engine.OperationOptions

// PlannedPackage is one planned package or game change: Action is "install",
// "uninstall", "replace" or "mark".
type PlannedPackage = engine.PlannedPackage

// SetupRequest requests a workspace setup: Build is "", "windows" or "linux".
type SetupRequest = engine.SetupRequest

// SetupPlan is returned by Lip.PlanSetup: Packages are the planned changes
// and LeftOut are identities of incompatible explicitly-installed kept packages
// that would be uninstalled.
type SetupPlan = engine.SetupPlan

// InstalledList splits installed packages into explicit and implicit
// "<identity>@<version>" lists.
type InstalledList = engine.InstalledList

// InstalledPackage is an installed package read from the state file.
type InstalledPackage = engine.InstalledPackage

// LocalPackage is a content package read from a local path by Lip.ReadLocal.
type LocalPackage = engine.LocalPackage
