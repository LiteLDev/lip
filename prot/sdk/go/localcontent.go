// The public API of the Go SDK of lip: this file is normative. It declares
// every exported identifier of this package that the SDK promises, with its
// exact signature; an identifier of the package that is not declared here is
// not part of the API. What the declarations do is defined by the other pages
// of prot/, which the doc comments name.
//
// This is an interface stub, not code: every function and method body is
// { panic("stub") }, struct types list only their exported fields, and this
// file is not part of any Go build (prot/ has no go.mod).

// Package localcontent makes the content packages of levimc.internal
// (pkgmodel.InternalDomain): the packages a launcher defines itself for a
// mod, pack, add-on or world that is no LeviMC package, so that importing
// one goes through the package engine and the workspace records it.
//
// A content package is identified by its content:
//
//   - a mod is levimc.internal/mcmod/<mod name>;
//   - a pack is levimc.internal/mcpack/<header uuid, lowercase>;
//   - an add-on is levimc.internal/mcaddon/<slug of its file name>;
//   - a world is levimc.internal/mcworld/<slug of its level name, else of
//     its file name>.
//
// Its version is the version its manifest.json gives as a.b.c, otherwise
// 0.0.0. Its package file (lip.toml) has one client entry with one embedded
// asset of its type, the content as a ZIP archive. The archive of the
// package is kept in the workspace, at .lip/local/<sha256 of the archive>,
// which the state file records as the source of the package, so that it
// never depends on the file the user picked and never goes to the network
// (engine/internal.go).
package localcontent // import "github.com/LiteLDev/lip/sdk/go/localcontent"

import (
	"errors"

	"github.com/LiteLDev/lip/sdk/go/archive"
	"github.com/LiteLDev/lip/sdk/go/install"
	"github.com/LiteLDev/lip/sdk/go/packagefile"
	"github.com/LiteLDev/lip/sdk/go/pkgmodel"
)

// The errors of LocalPackageArgument. Their texts are stable error codes.
var (
	// ErrLocalNotFound: the local path names nothing.
	ErrLocalNotFound = errors.New("ERR_PKG_LOCAL_NOT_FOUND")

	// ErrNotAPackage: the local path is no LeviMC package. It may be content
	// (Content), which an application installs as a content package.
	ErrNotAPackage = errors.New("ERR_PKG_LOCAL_NOT_A_PACKAGE")

	// ErrNotAModpack: a modpack file (.mcmodpack) that is no modpack.
	ErrNotAModpack = errors.New("ERR_NOT_A_MODPACK")
)

// Adopt adopts the content of the workspace root no package owns: the mods
// of mods/, the packs of the pack directories of the layout, and the worlds
// of its world directory. A new state file gets the platform. logf is told
// what is adopted and what is skipped and why. It does nothing while
// another process holds the workspace, after an interrupted operation (the
// next operation finishes or undoes it first), or for a workspace whose
// tooth_lock.json the engine has yet to migrate. It returns the ids of the
// packages it recorded.
func Adopt(root string, layout *install.BedrockLayout, platform string, logf func(string)) ([]string, error) {
	panic("stub")
}

// ZipIsPackage reports whether the file at path is a ZIP archive that is a
// LeviMC package: it has lip.toml or tooth.json at its root
// (prot/lip-package.7.scd, "Local paths", rule 1). Entries are matched by
// their exact paths, as the engine reads the archive: "./lip.toml" or
// "pkg/lip.toml" is not at the root. A file that is not a ZIP archive is no
// package.
func ZipIsPackage(path string) bool { panic("stub") }

// LocalPackageArgument returns the package argument of a local path that is a
// LeviMC package (prot/lip-package.7.scd, "Local paths"): its absolute path.
// The path is a local package file (a name ending with ".toml"), a modpack
// file that is a modpack for (side, platform) (IsModpackFile), a directory
// that is a package (DirIsPackage), or another file that is a ZIP archive
// that is one (ZipIsPackage), such as a .zip or a .mcmod.
//
// The error is ErrLocalNotFound when the path names nothing, ErrNotAModpack
// for a modpack file that is not a modpack, and ErrNotAPackage for anything
// else: a .mcpack, .mcaddon or .mcworld file, or a file or directory that is
// not a package, which may be content that the caller installs as a content
// package (Read). The path is used as given: a caller that takes it from
// user input trims it first.
func LocalPackageArgument(path, side, platform string) (string, error) { panic("stub") }

// Content is a mod, pack, add-on or world to make a content package of.
type Content struct {
	// Type is "mcmod", "mcpack", "mcaddon" or "mcworld".
	Type pkgmodel.AssetType
	// Src holds the content: a ZIP archive or a directory.
	Src archive.Source
	// Dir is the directory of Src that is the content, "" for the whole of
	// it; for a mod, the directory of its manifest.json.
	Dir string
	// Name is the name of the file or folder the content came from, which
	// names an add-on or a world without a level name, and the embedded file.
	Name string
	// Folder is whether Name is that of a folder, whose name has no
	// extension to drop.
	Folder bool
}

// Package is the content package of a Content.
type Package struct {
	ID      string
	Version string
	// Name is the info.name of the package: the mod name, the pack name, or
	// the level or file name.
	Name string
	Type pkgmodel.AssetType
	// Manifest is the lip.toml of the package; Document is it parsed.
	Manifest []byte
	Document *packagefile.Document
	// contains filtered or unexported fields
}

// Read reads the identity of content and makes its content package, with an
// entry for the client side and the platform.
func Read(c Content, platform string) (*Package, error) { panic("stub") }

// ReadFor is Read with an entry for side and platform
// (prot/lip-package.7.scd, "Content packages").
func ReadFor(c Content, side, platform string) (*Package, error) { panic("stub") }

// ReadPath reads the content at the local path path, a file or a directory,
// as prot/lip-package.7.scd, "Local paths" reads it, and makes its content
// package with an entry for side and platform (ReadFor). The error is
// ErrLocalNotFound when the path names nothing, and ErrNotAPackage when it
// names a LeviMC package or no content. A .mcpack, .mcaddon or .mcworld file
// is content by its name; of another file or directory, the content is a
// mod, a world, a pack (a manifest.json at its root), an add-on (two or more
// packs, or a .mcpack file) or a pack, in this order.
func ReadPath(path, side, platform string) (*Package, error) { panic("stub") }

// Src is the path, in the archive of the package, of its embedded asset.
func (p *Package) Src() string { panic("stub") }

// ContentSource is the content of the package, the files of its asset.
func (p *Package) ContentSource() archive.Source { panic("stub") }

// Store writes the archive of the package into the workspace root, at
// .lip/local/<sha256 of the archive>, and returns its absolute path. The
// same content gives the same archive, which is written once.
func (p *Package) Store(root string) (string, error) { panic("stub") }
