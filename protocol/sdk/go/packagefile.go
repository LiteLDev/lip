// The public API of the Go SDK of lip: this file is normative. It declares
// every exported identifier of this package that the SDK promises, with its
// exact signature; an identifier of the package that is not declared here is
// not part of the API (protocol/lip-protocol.7.scd). What the declarations do is
// defined by protocol/lip-sdk.3.scd and the other pages of protocol/.
//
// This is an interface stub, not code: every function and method body is
// { panic("stub") }, struct types list only their exported fields, and this
// file is not part of any Go build (protocol/ has no go.mod).

// Package packagefile parses and serializes lip.toml, reads state.json, and
// runs lip pkg init and lip pkg migrate (protocol/lip-sdk.3.scd, "packagefile";
// protocol/lip.toml.5.scd; protocol/state.json.5.scd).
package packagefile // import "github.com/LiteLDev/lip/sdk/go/packagefile"

import (
	"context"
	"encoding/json"
)

// File paths relative to a workspace root (protocol/lip-workspace.7.scd, "The .lip
// directory").
const (
	StateFileName   = ".lip/state.json"
	JournalFileName = ".lip/journal"
	LockFileName    = ".lip/lock"
)

// Document is a parsed package file with templates rendered
// (protocol/lip.toml.5.scd; spelled PackageFile in protocol/lip-sdk.3.scd).
type Document struct {
	Format   int              `json:"format"`
	ID       string           `json:"id"`
	Version  string           `json:"version"`
	Info     *Info            `json:"info,omitempty"`
	Variants []VariantEntries `json:"variants"`
	// contains filtered or unexported fields
}

// Serialize writes the package file as TOML bytes.
func (d *Document) Serialize() ([]byte, error) { panic("stub") }

// SelectEntry selects the entry of variant for side and platform
// (protocol/lip-package.7.scd, "Resolution", step 2); nil when none matches.
func (d *Document) SelectEntry(variant, side, platform string) *Entry { panic("stub") }

// Info is the info table of a package file (protocol/lip.toml.5.scd, "Keys").
type Info struct {
	Name        *string  `json:"name,omitempty"`
	Description *string  `json:"description,omitempty"`
	Tags        []string `json:"tags"`
	Logo        *string  `json:"logo,omitempty"`
}

// VariantEntries groups the entries of one variant.
type VariantEntries struct {
	Name    string  `json:"name"`
	Entries []Entry `json:"entries"`
}

// Entry is one entry of a variant (protocol/lip.toml.5.scd, "Keys").
type Entry struct {
	Side     string       `json:"side"`
	Platform string       `json:"platform"`
	Deps     []Dependency `json:"deps"`
	Modpack  bool         `json:"modpack"`
	Assets   []Asset      `json:"assets"`
	Preserve []string     `json:"preserve"`
	Purge    []string     `json:"purge"`
	Hooks    Hooks        `json:"hooks"`
}

// Dependency is a dependency key and version range.
type Dependency struct {
	Key   string `json:"key"`
	Range string `json:"range"`
}

// Asset is an asset of an entry.
type Asset struct {
	Type  string   `json:"type"`
	URLs  []string `json:"urls"`
	Src   *string  `json:"src,omitempty"`
	Place []Place  `json:"place"`
}

// Place is one placement mapping of an asset (protocol/lip.toml.5.scd, "Places").
type Place struct {
	Src  string `json:"src"`
	Dest string `json:"dest"`
}

// Hooks holds the hook commands of an entry.
type Hooks struct {
	PreInstall    []string `json:"preInstall"`
	PostInstall   []string `json:"postInstall"`
	PreUninstall  []string `json:"preUninstall"`
	PostUninstall []string `json:"postUninstall"`
}

// StateFile is .lip/state.json (protocol/state.json.5.scd).
type StateFile struct {
	Format   int            `json:"format"`
	Side     string         `json:"side"`
	Platform string         `json:"platform"`
	Game     *StateGame     `json:"game,omitempty"`
	Packages []StatePackage `json:"packages"`
}

// StateGame is the game recorded in a state file (protocol/state.json.5.scd,
// game): BuildHint is "", "windows" or "linux".
type StateGame struct {
	Build     string `json:"build"`
	BuildHint string `json:"build_hint,omitempty"`
}

// StatePackage is an installed package in a state file (protocol/state.json.5.scd).
type StatePackage struct {
	Manifest       *Document                  `json:"manifest"`
	Variant        string                     `json:"variant"`
	Explicit       bool                       `json:"explicit"`
	Ref            string                     `json:"ref"`
	Commit         *string                    `json:"commit,omitempty"`
	Files          []string                   `json:"files"`
	AssetData      map[string]json.RawMessage `json:"asset_data,omitempty"`
	HooksConfirmed *string                    `json:"hooks_confirmed,omitempty"`
	Overrides      []Override                 `json:"overrides,omitempty"`
}

// Override is a file of another installed package overridden by a package
// (protocol/state.json.5.scd).
type Override struct {
	Path       string `json:"path"`
	Owner      string `json:"owner"`
	Backup     string `json:"backup"`
	Executable bool   `json:"executable,omitempty"`
}

// InitOptions configures Init (protocol/lip-pkg.1.scd, "lip pkg init").
type InitOptions struct {
	ID string `json:"id"`
}

// Asker asks the user for values needed by Migrate and reports migration notes
// (protocol/lip-compatibility.7.scd, "lip pkg migrate").
type Asker interface {
	AskValid(question string, validate func(answer string) *string) *string
	Note(note string)
}

// Parse reads a lip.toml document with templates rendered (protocol/lip.toml.5.scd).
func Parse(text []byte) (*Document, error) { panic("stub") }

// ReadState reads the state file of workspace (protocol/state.json.5.scd); nil, nil
// when none exists.
func ReadState(workspace string) (*StateFile, error) { panic("stub") }

// Init initializes lip.toml in directory (protocol/lip-pkg.1.scd, "lip pkg init").
func Init(ctx context.Context, directory string, options InitOptions) (*Document, error) {
	panic("stub")
}

// Migrate migrates tooth.json in directory to lip.toml
// (protocol/lip-compatibility.7.scd, "lip pkg migrate").
func Migrate(ctx context.Context, directory string, answer Asker) (*Document, error) {
	panic("stub")
}
