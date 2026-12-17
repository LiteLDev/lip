// Package packagefile is the module packagefile of the SDK (lip-sdk(3)): the
// package file lip.toml (prot/lip.toml.5.scd), parsed, selected and
// written; the model of the state file (prot/state.json.5.scd); the names of
// the files of the .lip directory (prot/lip-workspace.7.scd, "The .lip
// directory"); lip pkg init and lip pkg migrate (prot/lip-pkg.1.scd,
// prot/lip-compatibility.7.scd, "lip pkg migrate"); and the editor of a
// package file: drafts, their checks, the ranges it offers, and what it
// predicts of an installation.
//
// The documents it reads and writes as written are values of package doc
// (*doc.Object and friends).
package packagefile

import (
	"github.com/LiteLDev/lip/sdk/go/doc"
	"github.com/LiteLDev/lip/sdk/go/migrate"
	"github.com/LiteLDev/lip/sdk/go/pkgfile"
	"github.com/LiteLDev/lip/sdk/go/pkgmodel"
)

const (
	// FileName is the package file at the root of a package.
	FileName = pkgmodel.PackageFileName
	// Format is the format of the package file and the state file.
	Format = pkgmodel.Format
	// FormatKey is the key of the format in both files.
	FormatKey = pkgmodel.FormatKey
	// ToothFileName is the package file of formats 1 to 3
	// (prot/lip-compatibility.7.scd, "tooth.json").
	ToothFileName = "tooth.json"

	// LipDirectory is the directory of lip's own files in a workspace.
	LipDirectory = ".lip"
	// StateFileName is the state file in LipDirectory.
	StateFileName = "state.json"
	// StagedStateFileName is the state file being written, in LipDirectory.
	StagedStateFileName = "state.json.tmp"
	// MutexFileName is the workspace lock in LipDirectory.
	MutexFileName = "lock"
	// ServerLockFileName is the server lock in LipDirectory.
	ServerLockFileName = "server.lock"
	// JournalFileName is the journal in LipDirectory.
	JournalFileName = "journal"
	// OverridesDirectory holds the backups of overridden files, in
	// LipDirectory.
	OverridesDirectory = "overrides"

	// SideServer and SideClient are the sides of an entry.
	SideServer = pkgmodel.SideServer
	SideClient = pkgmodel.SideClient
)

// The model of a package file and of the state file.
type (
	// Document is a package file read (Parse), or the one a tooth.json is
	// read as for an environment.
	Document = pkgmodel.Document
	// VariantEntries are the entries of one variant.
	VariantEntries = pkgmodel.VariantEntries
	// Info is the "info" of a package file.
	Info = pkgmodel.Info
	// Entry is an entry of a variant.
	Entry = pkgmodel.Entry
	// Dep is a dependency of an entry.
	Dep = pkgmodel.Dep
	// AssetType is the "type" of an asset.
	AssetType = pkgmodel.AssetType
	// Asset is an asset of an entry.
	Asset = pkgmodel.Asset
	// Placement is a member of the "place" of an asset.
	Placement = pkgmodel.Placement
	// Hooks are the "hooks" of an entry.
	Hooks = pkgmodel.Hooks
	// LockFile is the state file.
	LockFile = pkgmodel.LockFile
	// LockedGame is the game of a workspace in the state file.
	LockedGame = pkgmodel.LockedGame
	// LockedPackage is an installed package of the state file.
	LockedPackage = pkgmodel.LockedPackage
	// FileOverride is a file of another package that a package overrode.
	FileOverride = pkgmodel.FileOverride
	// FormatError is a package file that is not valid.
	FormatError = pkgfile.FormatError
	// StateFormatError is a state file that exists but cannot be read.
	StateFormatError = pkgfile.LockFormatError
)

// Parse reads lip.toml, a TOML file, renders its templates and parses it as
// a package file (prot/lip.toml.5.scd). The error is a *FormatError.
func Parse(data []byte) (*Document, error) { return pkgfile.ParseTOML(data) }

// ParseWritten parses a package file as written (a *doc.Object read from
// lip.toml, templates not rendered): it renders its templates and parses
// it. The error is a *FormatError.
func ParseWritten(written *doc.Object) (*Document, error) {
	rendered, err := migrate.RenderDocument(written)
	if err != nil {
		return nil, &FormatError{
			Message: "The " + FileName + " has a template that cannot be rendered: " + err.Error(),
			Err:     err,
		}
	}
	return pkgfile.Parse(rendered)
}

// LoadState reads the state file of a workspace; ok is false when the
// workspace has none. A state file that cannot be read is a
// *StateFormatError.
func LoadState(root string) (lf *LockFile, ok bool, err error) { return pkgfile.LoadWorkspace(root) }

// ParseState reads the text of a state file; path names it in messages.
func ParseState(data []byte, path string) (*LockFile, error) {
	return pkgfile.ParseWorkspace(data, path)
}

// MarshalState writes a state file as lip writes it.
func MarshalState(lf *LockFile) []byte { return pkgfile.MarshalWorkspace(lf) }

// The types of assets (prot/lip.toml.5.scd, "Keys").
const (
	AssetSelf    = pkgmodel.AssetSelf
	AssetZip     = pkgmodel.AssetZip
	AssetMcmod   = pkgmodel.AssetMcmod
	AssetMcpack  = pkgmodel.AssetMcpack
	AssetMcaddon = pkgmodel.AssetMcaddon
	AssetMcworld = pkgmodel.AssetMcworld
)
