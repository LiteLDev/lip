// The public API of the Go SDK of lip: this file is normative. It declares
// every exported identifier of this package that the SDK promises, with its
// exact signature; an identifier of the package that is not declared here is
// not part of the API (prot/lip-protocol.7.scd). What the declarations do is
// defined by prot/lip-sdk.3.scd and the other pages of prot/.
//
// This is an interface stub, not code: every function and method body is
// { panic("stub") }, struct types list only their exported fields, and this
// file is not part of any Go build (prot/ has no go.mod).

// Package modpack plans and exports modpack archives (prot/lip-sdk.3.scd,
// "modpack"; prot/lip-pkg.1.scd, "lip pkg export").
package modpack // import "github.com/LiteLDev/lip/sdk/go/modpack"

import (
	"context"

	"github.com/LiteLDev/lip/sdk/go/host"
	"github.com/LiteLDev/lip/sdk/go/packagefile"
	"github.com/LiteLDev/lip/sdk/go/versions"
)

// Kind identifies what a ModpackItem represents (prot/lip-sdk.3.scd,
// "modpack").
type Kind string

const (
	KindDependency   Kind = "dependency"
	KindMod          Kind = "mod"
	KindBehaviorPack Kind = "behaviorPack"
	KindResourcePack Kind = "resourcePack"
	KindSkinPack     Kind = "skinPack"
	KindWorld        Kind = "world"
	KindConfig       Kind = "config"
	KindFile         Kind = "file"
)

// PlanOptions overrides the Bedrock content directories scanned by Plan
// (prot/lip-sdk.3.scd, "modpack"). Empty fields fall back to workspace defaults.
type PlanOptions struct {
	BehaviorPacks string `json:"behaviorPacks,omitempty"`
	ResourcePacks string `json:"resourcePacks,omitempty"`
	SkinPacks     string `json:"skinPacks,omitempty"`
	Worlds        string `json:"worlds,omitempty"`
}

// ModpackItem is one exportable item in a ModpackPlan.
type ModpackItem struct {
	ID       string   `json:"id"`
	Kind     Kind     `json:"kind"`
	Name     string   `json:"name"`
	Detail   *string  `json:"detail,omitempty"`
	Size     int64    `json:"size"`
	Files    []string `json:"files"`
	Required bool     `json:"required"`
	Owner    *string  `json:"owner,omitempty"`
}

// ModpackMeta holds metadata written into an exported modpack's lip.toml.
type ModpackMeta struct {
	ID          string `json:"id"`
	Version     string `json:"version"`
	Name        string `json:"name"`
	Description string `json:"description"`
}

// ModpackPlan is the export plan returned by Plan.
type ModpackPlan struct {
	Items  []ModpackItem        `json:"items"`
	Game   versions.GameVersion `json:"game"`
	Loader *string              `json:"loader,omitempty"`
	// contains filtered or unexported fields
}

// Manifest generates the lip.toml bytes of the modpack with excluded item ids
// omitted.
func (p *ModpackPlan) Manifest(excluded []string, meta ModpackMeta, platform string) ([]byte, error) {
	panic("stub")
}

// Write writes the modpack archive for workspace to output, omitting excluded
// item ids and reporting byte progress to reporter when non-nil.
func (p *ModpackPlan) Write(ctx context.Context, workspace string, excluded []string, meta ModpackMeta, output string, reporter host.Reporter) error {
	panic("stub")
}

// Plan computes what exporting workspace with state and game shares as a
// modpack, optionally overriding Bedrock content directories via options.
func Plan(ctx context.Context, workspace string, state packagefile.StateFile, game versions.GameVersion, options *PlanOptions) (*ModpackPlan, error) {
	panic("stub")
}
