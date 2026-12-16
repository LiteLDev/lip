// The public API of the Go SDK of lip: this file is normative. It declares
// every exported identifier of this package that the SDK promises, with its
// exact signature; an identifier of the package that is not declared here is
// not part of the API. What the declarations do is defined by the other pages
// of prot/, which the doc comments name.
//
// This is an interface stub, not code: every function and method body is
// { panic("stub") }, struct types list only their exported fields, and this
// file is not part of any Go build (prot/ has no go.mod).

// Package ids holds what the SDK knows of package ids beyond their syntax
// (which package ref checks): the kinds of the keys of "deps"
// (prot/lip-package.7.scd, "Dependency kinds"), the short keys of
// github.com/LiteLDev packages, the virtual dependency on the game and its
// legacy alias, the fake dependency @modpack, and where the versions of a
// package are listed (lip-sdk(3): the catalogue of levimc.org for the
// packages of github.com/LiteLDev).
//
// Package specs ("<id>[#<variant>][@<ref>]") are package ref
// (ref.ParsePackageSpec), and levimc:// links package deeplink; together
// with this package they are the module ids of lip-sdk(3).
package ids // import "github.com/LiteLDev/lip/sdk/go/ids"

// ModpackKey is the fake dependency, which marks the entry of a modpack and
// is never resolved, and ModpackRange its only value (lip.toml(5), "Keys").
const (
	ModpackKey   = "@modpack"
	ModpackRange = "*"
)

// MinecraftID is the virtual dependency on the game of the workspace's side:
// the canonical name of the game, compared ASCII case-insensitively. It
// names no repository and no archive: the game that the host reports for
// the workspace (host GameProvider) satisfies it.
const MinecraftID = "github.com/LiteLDev/minecraft"

// BDSID is the legacy alias of MinecraftID: a dependency on it, compared
// ASCII case-insensitively, is read as one on MinecraftID whose build hint is
// its variant ("windows", "linux" or ""). Writers write MinecraftID.
const BDSID = "github.com/LiteLDev/bds"

// ShortPrefix is what a short key stands for: a key without "/" ("bds",
// "LeviLamina#client") is ShortPrefix followed by the key.
const ShortPrefix = "github.com/LiteLDev/"

// Build hints of the legacy alias BDSID: the variant of a key BDSID#<hint>,
// the server build that the host installs.
const (
	BuildHintWindows = "windows"
	BuildHintLinux   = "linux"
)

// DependencyKind is the kind of a key of "deps".
type DependencyKind int

const (
	// KindNormal is a package, resolved from its source.
	KindNormal DependencyKind = iota
	// KindFake is the fake dependency ModpackKey: never resolved.
	KindFake
	// KindVirtual is the game (MinecraftID, or its alias BDSID): never
	// resolved from a repository; the host's game satisfies it.
	KindVirtual
)

// String is the name of the kind as the protocol writes it: "normal",
// "fake" or "virtual".
func (k DependencyKind) String() string { panic("stub") }

// Dependency is a key of "deps" classified (ClassifyDependency).
type Dependency struct {
	// Kind is the kind of the key.
	Kind DependencyKind
	// Key is the key as written.
	Key string
	// Short is whether the key is a short key, one without "/", which
	// Expanded writes in full.
	Short bool
	// Expanded is the key with a short key expanded (ExpandShort), the
	// variant kept; the key itself otherwise.
	Expanded string
	// ID is the package id that the key depends on: MinecraftID for a
	// virtual key, whether it is written as minecraft or as bds; the id of
	// Expanded, without its variant, for a normal key; "" for a fake key.
	ID string
	// Variant is the variant of a normal key ("" for the default); "" for
	// the other kinds.
	Variant string
	// Alias is whether a virtual key is written as the legacy alias BDSID.
	Alias bool
	// BuildHint is the build hint of a virtual key: the variant of a BDSID
	// key (BuildHintWindows, BuildHintLinux), "" without one or for
	// MinecraftID; "" for the other kinds.
	BuildHint string
}

// IsFake reports whether a key of "deps" is fake: it starts with "@" and
// names no package. The only valid one is ModpackKey
// (FakeDependencyProblem).
func IsFake(key string) bool { panic("stub") }

// IsShort reports whether a key of "deps" (or a package argument) is a short
// key: neither fake nor empty, and its id (before "#" and "@") has no "/"
// and no ":".
func IsShort(key string) bool { panic("stub") }

// ExpandShort is a short key (IsShort) written in full: ShortPrefix and the
// key, as written ("bds#linux" is "github.com/LiteLDev/bds#linux"). Any
// other key is returned as it is.
func ExpandShort(key string) string { panic("stub") }

// ClassifyDependency classifies a key of "deps" (prot/lip-package.7.scd,
// "Dependency kinds"), in this order: a fake key (IsFake); a short key,
// expanded (ExpandShort) and then classified again; a virtual key, whose
// id, without its variant, is MinecraftID or BDSID, compared ASCII
// case-insensitively; and a normal key, any other. A virtual key is never
// resolved from a repository, whatever its variant; one whose variant is
// not valid is rejected (VirtualDependencyProblem).
func ClassifyDependency(key string) Dependency { panic("stub") }

// IsGame reports whether a key of "deps", or a source, depends on the game:
// it is virtual (ClassifyDependency), whatever its variant and ref.
func IsGame(key string) bool { panic("stub") }

// FakeDependencyProblem is why a member of "deps" with a fake key is not
// valid, or "" when it is valid: the key must be ModpackKey and its value
// ModpackRange.
func FakeDependencyProblem(key, value string) string { panic("stub") }

// VirtualDependencyProblem is why a virtual key (ClassifyDependency) is not
// valid, or "" when it is valid: MinecraftID takes no variant, and the build
// hint of its alias BDSID is BuildHintWindows, BuildHintLinux or none.
func VirtualDependencyProblem(key string) string { panic("stub") }

// VersionSource is where the versions of a package id are listed.
type VersionSource int

const (
	// SourceGit: the version tags of its repository (prot/lip-package.7.scd,
	// "Remote repositories").
	SourceGit VersionSource = iota
	// SourceCatalog: the versions of its file of the catalogue of
	// levimc.org, and only those (catalog.Client.PackageVersions); its
	// repository is never read to learn them.
	SourceCatalog
	// SourceGame: the versions of the game (catalog.Client.GameVersions);
	// neither the catalogue nor a repository is read.
	SourceGame
)

// String is "git", "catalog" or "game".
func (s VersionSource) String() string { panic("stub") }

// VersionSourceOf is where the versions of a package id are listed: the game
// for MinecraftID and BDSID; the catalogue for any other id below
// ShortPrefix (an id of github.com/LiteLDev, compared ASCII
// case-insensitively); the git version tags of its repository for any other
// id. A short id is expanded first.
func VersionSourceOf(id string) VersionSource { panic("stub") }
