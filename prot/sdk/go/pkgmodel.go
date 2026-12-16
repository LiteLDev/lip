// The public API of the Go SDK of lip: this file is normative. It declares
// every exported identifier of this package that the SDK promises, with its
// exact signature; an identifier of the package that is not declared here is
// not part of the API. What the declarations do is defined by the other pages
// of prot/, which the doc comments name.
//
// This is an interface stub, not code: every function and method body is
// { panic("stub") }, struct types list only their exported fields, and this
// file is not part of any Go build (prot/ has no go.mod).

// Package pkgmodel holds the asset types and the helpers of package ids that
// the other packages share. The model of the package file and of the state
// file is declared by package packagefile (prot/sdk/go/packagefile.go).
package pkgmodel // import "github.com/LiteLDev/lip/sdk/go/pkgmodel"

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
