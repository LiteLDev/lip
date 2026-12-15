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

// FileName is the order file, relative to the mods directory.
const FileName = ".load_order.json"

// Compute is the load order of the Mod folders under <instanceDir>/mods,
// without a preferred order (ComputePreferred).
func Compute(instanceDir string) ([]string, error) { panic("stub") }

// ComputePreferred is the load order of the Mod folders under
// <instanceDir>/mods (prot/lip-modorder.5.scd, "Writing"), with preferred the names
// in the order the launcher keeps for the instance ("Preferred order"), nil
// for none. It is nil when the instance has no mods directory.
func ComputePreferred(instanceDir string, preferred []string) ([]string, error) { panic("stub") }

// Write computes the order and writes <instanceDir>/mods/.load_order.json,
// without a preferred order (WritePreferred).
func Write(instanceDir string) error { panic("stub") }

// WritePreferred computes the order with the preferred order preferred
// (ComputePreferred) and writes <instanceDir>/mods/.load_order.json
// atomically, leaving the file untouched when its content would not change.
// It writes nothing when the instance has no mods directory.
func WritePreferred(instanceDir string, preferred []string) error { panic("stub") }

// Load is the order in which a reader loads the mod directories of
// <instanceDir>/mods (LoadOrder), nil when it has no mods directory.
func Load(instanceDir string) ([]string, error) { panic("stub") }

// LegacyPreferred reads the preferred order from the earlier files of
// LeviLauncher for Android in modsDir, by the first of them that exists
// (prot/lip-modorder.5.scd, "Preferred order"); nil when none gives one.
func LegacyPreferred(modsDir string) []string { panic("stub") }
