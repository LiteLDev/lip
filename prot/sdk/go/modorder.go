// The public API of the Go SDK of lip: this file is normative. It declares
// every exported identifier of this package that the SDK promises, with its
// exact signature; an identifier of the package that is not declared here is
// not part of the API (prot/lip-protocol.7.scd). What the declarations do is
// defined by prot/lip-sdk.3.scd and the other pages of prot/.
//
// This is an interface stub, not code: every function and method body is
// { panic("stub") }, struct types list only their exported fields, and this
// file is not part of any Go build (prot/ has no go.mod).

// Package modorder computes, writes and reads the mod load order of an
// instance (prot/lip-sdk.3.scd, "modorder"; prot/lip-modorder.5.scd).
package modorder // import "github.com/LiteLDev/lip/sdk/go/modorder"

import "context"

// Compute computes the mod load order of instance with optional preferred
// ordering (prot/lip-modorder.5.scd, "Writing").
func Compute(ctx context.Context, instance string, preferred []string) ([]string, error) {
	panic("stub")
}

// Write computes and atomically writes mods/.load_order.json for instance
// (prot/lip-modorder.5.scd, "Writing").
func Write(ctx context.Context, instance string, preferred []string) error { panic("stub") }

// Load reads the mod load order of instance (prot/lip-modorder.5.scd,
// "Reading").
func Load(ctx context.Context, instance string) ([]string, error) { panic("stub") }

// LegacyPreferred reads legacy preferred mod ordering from modsDirectory
// (prot/lip-modorder.5.scd, "Preferred order").
func LegacyPreferred(modsDirectory string) []string { panic("stub") }
