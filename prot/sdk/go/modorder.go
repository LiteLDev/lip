// The public API of the Go SDK of lip: this file is normative. It declares
// every exported identifier of this package that the SDK promises, with its
// exact signature; an identifier of the package that is not declared here is
// not part of the API. What the declarations do is defined by the other pages
// of prot/, which the doc comments name.
//
// This is an interface stub, not code: every function and method body is
// { panic("stub") }, struct types list only their exported fields, and this
// file is not part of any Go build (prot/ has no go.mod).

// Package modorder computes the order the native loader loads the Mods of an
// instance in, and writes it to mods/.load_order.json before a launch
// (prot/lip-modorder.5.scd).
//
// A Mod comes after the Mods of the packages its package depends on, directly
// or through other installed packages (the dependencies recorded in
// .lip/state.json); Mods of packages that depend on each other form one group.
// Mods that do not depend on each other keep the preferred order: the names
// the launcher keeps for the instance, then the other folders by name. The
// native loader reads the file (Load) and falls back to the ordinal order of
// the names without it.
package modorder // import "github.com/LiteLDev/lip/sdk/go/modorder"

import (
	"github.com/LiteLDev/lip/sdk/go/packagefile"
)

// FileName is the order file, relative to the mods directory.
const FileName = ".load_order.json"

// FormatVersion is the format_version written to the order file.
const FormatVersion = 1

// File is the content of the order file.
type File struct {
	FormatVersion int `json:"format_version"`
	// Order are the Mod folder names under mods/, in load order.
	Order []string `json:"order"`
}

// Folders lists the mod directories of an instance: the directories
// directly in modsDir whose names do not start with '.'. It returns nil,
// nil when modsDir does not exist.
func Folders(modsDir string) ([]string, error) { panic("stub") }

// Compute is the load order of the Mod folders under <instanceDir>/mods
// (prot/lip-modorder.5.scd, "Writing"), with preferred the names in the order
// the launcher keeps for the instance ("Preferred order"), nil for none. It
// is nil when the instance has no mods directory.
func Compute(instanceDir string, preferred []string) ([]string, error) { panic("stub") }

// Order is the load order of the mod directories folders given the state
// file lock of the instance (nil for none) and its preferred order preferred
// (nil for none), as prot/lip-modorder.5.scd, "Writing", computes it.
func Order(folders []string, lock *packagefile.LockFile, preferred []string) []string { panic("stub") }

// Content is the content of a load order file that holds order:
// format_version 1, indented by two spaces, with a final line break.
func Content(order []string) []byte { panic("stub") }

// Write computes the order with the preferred order preferred (Compute)
// and writes <instanceDir>/mods/.load_order.json atomically, leaving the
// file untouched when its content would not change. It writes nothing when
// the instance has no mods directory.
func Write(instanceDir string, preferred []string) error { panic("stub") }

// LoadOrder is the order in which a reader loads the mod directories
// folders given the content of the order file, nil when there is none
// (prot/lip-modorder.5.scd, "Reading"): first the folders the file's order names,
// in its order, each name compared ignoring case, each folder at most
// once; then the others in ordinal order of their names. A file that is
// not JSON, or not an object whose order is an array, gives the ordinal
// order of the names.
func LoadOrder(folders []string, file []byte) []string { panic("stub") }

// Load is the order in which a reader loads the mod directories of
// <instanceDir>/mods (LoadOrder), nil when it has no mods directory.
func Load(instanceDir string) ([]string, error) { panic("stub") }

// The files in which earlier versions of LeviLauncher for Android kept the
// preferred order of an instance, in mods/ (prot/lip-modorder.5.scd, "Preferred
// order").
const (
	LegacyOrderFileName          = "mods_load_order.json"
	LegacyConfigFileName         = "mods_config.json"
	LegacyMigratedConfigFileName = "mods_config.json.migrated"
)

// LegacyPreferred reads the preferred order from the earlier files of
// LeviLauncher for Android in modsDir, by the first of them that exists
// (prot/lip-modorder.5.scd, "Preferred order"); nil when none gives one.
func LegacyPreferred(modsDir string) []string { panic("stub") }

// LegacyPreferredFrom is LegacyPreferred over the contents of the files
// that exist, by name.
func LegacyPreferredFrom(files map[string][]byte) []string { panic("stub") }
