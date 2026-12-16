// The public API of the Go SDK of lip: this file is normative. It declares
// every exported identifier of this package that the SDK promises, with its
// exact signature; an identifier of the package that is not declared here is
// not part of the API. What the declarations do is defined by the other pages
// of prot/, which the doc comments name.
//
// This is an interface stub, not code: every function and method body is
// { panic("stub") }, struct types list only their exported fields, and this
// file is not part of any Go build (prot/ has no go.mod).

// Package pkgmodel holds plain types for the format-4 package file
// (prot/lip.schema.toml; Document and Entry) and the state file
// (prot/state.schema.json; LockFile and LockedPackage). It does no
// parsing or validation.
package pkgmodel // import "github.com/LiteLDev/lip/sdk/go/pkgmodel"

// PackageFileName is the package file at the root of an archive
// (PackageFormat.FileName).
const PackageFileName = "lip.toml"

const SideClient = "client"

// IsClientGame reports whether a dependency key or a source names the client
// game (MinecraftID, lip-package(7), "The client game"): its location
// (without "#<variant>" and "@<ref>") is MinecraftID, compared ASCII
// case-insensitively. Unlike IsGameDependency, it is true for a variant too.
func IsClientGame(key string) bool { panic("stub") }

// ClientGameVersions are the versions of the package of the client game that
// a game version of an instance is, written as lip-package(7), "The server",
// writes the versions of a build a.b.c.d: a.b.c (release) and
// a.b.c-patch.d (patch), leading zeros dropped (prot/lip-catalog.7.scd,
// "Compatibility of the client"). The game version is three or four decimal
// numbers separated by ".", optionally after "v" or "V", as given (white
// space is not trimmed): "1.21.50.07", "v1.21.50.07" or "1.26.60". When the
// third number c is 1000 or more it packs the patch and the hotfix, of a game
// of three numbers or of four ("1.21.13001.0" and "1.21.13001" are 1.21.130
// and 1.21.130-patch.1), whatever the fourth number is. patch is "" for a
// game of three numbers with c below 1000. ok is false when game is not of
// these forms.
func ClientGameVersions(game string) (release, patch string, ok bool) { panic("stub") }

// DisplayID is a package id or identity as the user sees it: without the
// domain levimc.internal ("levimc.internal/mcpack/<uuid>" is
// "mcpack/<uuid>"). Only for showing: what is recorded, compared or looked
// up keeps the full id.
func DisplayID(id string) string { panic("stub") }

// Document is a package file (prot/lip.toml.5.scd), or the one
// prot/lip-compatibility.7.scd, "tooth.json" derives from a tooth.json for an
// environment.
type Document struct {
	Format int
	// ID is the package id, a Go module path.
	ID string
	// Version is the version of the package: a strict SemVer 2.0.0 version
	// without a leading "v" (a semver.Version once parsed by the caller).
	Version string
	// Info is information for people, unused by the engine; nil when absent.
	Info *Info
	// Variants are the entries of each variant ("" for the default variant),
	// in document order.
	Variants []VariantEntries
	// Raw is the package file as read (for lip.toml) or the derived one; a
	// *doc.Object (ordered JSON object) when set.
	Raw any
}

// SelectEntry is PackageFile.SelectEntry: the entry of a variant whose
// side and platform are those of the environment (prot/lip-package.7.scd,
// "Resolution" step 2), or nil.
func (d *Document) SelectEntry(variant, side, platform string) *Entry { panic("stub") }

// VariantEntries are the entries of one variant.
type VariantEntries struct {
	Name    string
	Entries []Entry
}

// Info is the "info" of a package file.
type Info struct {
	Name        string
	Description string
	Tags        []string
	// Logo is an https URL of the logo image.
	Logo string
}

// Entry is an entry of a variant (lip.schema.toml, the items of "variants").
type Entry struct {
	// Side is "server" or "client".
	Side string
	// Platform is a .NET runtime identifier.
	Platform string
	// Deps are the "deps", in document order, without the virtual
	// dependencies.
	Deps []Dep
	// Modpack is whether "deps" has the virtual dependency "@modpack"
	// (lip.toml(5), "Keys").
	Modpack bool
	// Game is the version range of the game dependency of the entry, the
	// key MinecraftID (or BDSID) in "deps" (not part of Deps), or "" when it
	// has none. It is never downloaded: the game version of the workspace
	// satisfies it.
	Game   string
	Assets []Asset
	// Preserve and Purge are the "preserve" and "purge" globs.
	Preserve []string
	Purge    []string
	Hooks    Hooks
	// Raw is the entry as written, which the state file records; a
	// *doc.Object when set.
	Raw any
}

// Dep is a dependency: a source key ("<id>" or "<id>#<variant>", possibly
// with "@<ref>") and a version range.
type Dep struct {
	Key   string
	Range string
}

// AssetType is the "type" of an asset.
type AssetType string

const (
	// AssetSelf is the archive of the package file itself.
	AssetSelf AssetType = "self"

	// AssetZip is a ZIP archive downloaded from its URLs.
	AssetZip AssetType = "zip"

	// AssetMcmod is a ZIP archive downloaded from its URLs, with a LeviLamina
	// manifest.json at its root, written whole into mods/<its name>/.
	AssetMcmod AssetType = "mcmod"

	// AssetMcpack is a ZIP archive downloaded from its URLs holding one
	// Bedrock pack, written into the pack directories its modules name.
	AssetMcpack AssetType = "mcpack"

	// AssetMcaddon is a ZIP archive downloaded from its URLs holding Bedrock
	// packs, as .mcpack files or as directories.
	AssetMcaddon AssetType = "mcaddon"

	// AssetMcworld is a ZIP archive downloaded from its URLs holding a
	// Bedrock world, written into the worlds directory unless a world of its
	// name is there.
	AssetMcworld AssetType = "mcworld"
)

// ContentType is the asset type of a content package id
// ("levimc.internal/mcpack/<uuid>" is "mcpack"), or "" for any other id.
func ContentType(id string) AssetType { panic("stub") }

// Asset is an asset of an entry (EntryAsset).
type Asset struct {
	Type AssetType
	// URLs are HTTPS URLs of the same file, tried in order.
	URLs []string
	// Src is, for an asset of type "mcmod", "mcpack", "mcaddon" or
	// "mcworld" that has no URLs, the path of a file in the archive of the
	// package itself whose content is the asset (lip.toml(5), "Keys").
	Src   string
	Place []Placement
}

// Placement is a member of the "place" of an asset (EntryPlacement).
type Placement struct {
	Src  string
	Dest string
}

// Hooks are the "hooks" of an entry.
type Hooks struct {
	PreInstall    []string
	PostInstall   []string
	PreUninstall  []string
	PostUninstall []string
}

// LockFile is the state file (prot/state.json.5.scd).
type LockFile struct {
	Format int
	// Side is "server" or "client".
	Side string
	// Platform is a .NET runtime identifier.
	Platform string
	// Game is the game of the workspace as the game provider of the host
	// installed it last (prot/state.json.5.scd, game); nil when none is
	// recorded.
	Game *LockedGame
	// Packages are in installation order.
	Packages []LockedPackage
}

// LockedGame is the game of a workspace in the state file. It is not a
// package.
type LockedGame struct {
	// Build is the build of the game, such as "1.21.130.3".
	Build string
	// BuildHint is "", "windows" or "linux": the build of the server ("" is
	// "windows" in a workspace of the server); "" in an instance.
	BuildHint string
}

// LockedPackage is an installed package in the state file.
type LockedPackage struct {
	// Manifest is its package file as prot/lip-package.7.scd, "Resolution"
	// read it (for a package read from a tooth.json, the derived one); a
	// *doc.Object when set. Its "id" is the package id and its "version" the
	// version.
	Manifest any
	// Variant is the variant of its source.
	Variant string
	// Explicit is whether a request named it (as opposed to a dependency).
	Explicit bool
	// Ref is the source of the request or the key of the dependency it was
	// resolved for; a local path as the file: URI of its absolute path.
	Ref string
	// Commit is, for a package from a remote repository, the commit its
	// archive was at (lowercase hex); "" when absent.
	Commit string
	// Files are the owned files, workspace-relative, '/'-separated and in the
	// mods/ form.
	Files []string
	// Overrides are the files of other installed packages that this package
	// overrode, backed up under .lip/overrides/; nil when it overrode none.
	Overrides []FileOverride
	// Worlds are the world directories (workspace-relative, '/'-separated)
	// that its "mcworld" assets went to (the state file's "worlds", left out
	// when empty). A world is not owned: uninstalling the package keeps it;
	// they only say which worlds came from it.
	Worlds []string
	// HooksConfirmed is the hooks hash (HooksHash) of the package whose hook
	// commands the user let run (the state file's "hooks_confirmed", as lip
	// writes it); "" when none.
	HooksConfirmed string
}

// FileOverride is one file of another installed package that a package
// overrode (the state file's "overrides").
type FileOverride struct {
	// Path is the workspace-relative, '/'-separated path of the file.
	Path string
	// Owner is the identity of the package that owned the file before.
	Owner string
	// Backup is the SHA-256 (64 lowercase hex digits) of the saved copy in
	// .lip/overrides/<Backup>.
	Backup string
	// Executable is whether the saved copy had mode 0755 off Windows.
	Executable bool
}
