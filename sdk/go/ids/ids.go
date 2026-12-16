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
package ids

import "strings"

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
func (k DependencyKind) String() string {
	switch k {
	case KindFake:
		return "fake"
	case KindVirtual:
		return "virtual"
	}
	return "normal"
}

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
func IsFake(key string) bool { return strings.HasPrefix(key, "@") }

// IsShort reports whether a key of "deps" (or a package argument) is a short
// key: neither fake nor empty, and its id (before "#" and "@") has no "/"
// and no ":".
func IsShort(key string) bool {
	if key == "" || IsFake(key) {
		return false
	}
	id := key
	if k := strings.IndexAny(id, "#@"); k >= 0 {
		id = id[:k]
	}
	return id != "" && !strings.ContainsAny(id, "/:")
}

// ExpandShort is a short key (IsShort) written in full: ShortPrefix and the
// key, as written ("bds#linux" is "github.com/LiteLDev/bds#linux"). Any
// other key is returned as it is.
func ExpandShort(key string) string {
	if !IsShort(key) {
		return key
	}
	return ShortPrefix + key
}

// ClassifyDependency classifies a key of "deps" (prot/lip-package.7.scd,
// "Dependency kinds"), in this order: a fake key (IsFake); a short key,
// expanded (ExpandShort) and then classified again; a virtual key, whose
// id, without its variant, is MinecraftID or BDSID, compared ASCII
// case-insensitively; and a normal key, any other. A virtual key is never
// resolved from a repository, whatever its variant; one whose variant is
// not valid is rejected (VirtualDependencyProblem).
func ClassifyDependency(key string) Dependency {
	d := Dependency{Key: key, Expanded: key}
	if IsFake(key) {
		d.Kind = KindFake
		return d
	}
	if IsShort(key) {
		d.Short = true
		d.Expanded = ExpandShort(key)
	}
	id, variant, _ := strings.Cut(d.Expanded, "#")
	switch {
	case equalFold(id, MinecraftID):
		d.Kind, d.ID = KindVirtual, MinecraftID
	case equalFold(id, BDSID):
		d.Kind, d.ID, d.Alias, d.BuildHint = KindVirtual, MinecraftID, true, variant
	default:
		d.Kind, d.ID, d.Variant = KindNormal, id, variant
	}
	return d
}

// IsGame reports whether a key of "deps", or a source, depends on the game:
// it is virtual (ClassifyDependency), whatever its variant and ref.
func IsGame(key string) bool {
	key = strings.TrimSpace(key)
	if i := strings.IndexByte(key, '@'); i > 0 {
		key = key[:i]
	}
	return ClassifyDependency(key).Kind == KindVirtual
}

// FakeDependencyProblem is why a member of "deps" with a fake key is not
// valid, or "" when it is valid: the key must be ModpackKey and its value
// ModpackRange.
func FakeDependencyProblem(key, value string) string {
	if key != ModpackKey {
		return "'" + key + "' is not a fake dependency: the only one is '" + ModpackKey + "'"
	}
	if value != ModpackRange {
		return "the value of '" + ModpackKey + "' must be \"" + ModpackRange + "\", not '" + value + "'"
	}
	return ""
}

// VirtualDependencyProblem is why a virtual key (ClassifyDependency) is not
// valid, or "" when it is valid: MinecraftID takes no variant, and the build
// hint of its alias BDSID is BuildHintWindows, BuildHintLinux or none.
func VirtualDependencyProblem(key string) string {
	d := ClassifyDependency(key)
	if d.Kind != KindVirtual {
		return ""
	}
	if !d.Alias {
		if _, variant, ok := strings.Cut(d.Expanded, "#"); ok {
			return "'" + key + "' names the variant '" + variant + "' of the game, which has none"
		}
		return ""
	}
	switch d.BuildHint {
	case "", BuildHintWindows, BuildHintLinux:
		return ""
	}
	return "'" + key + "' names the build '" + d.BuildHint + "' of the server: the builds are '" +
		BuildHintWindows + "' and '" + BuildHintLinux + "'"
}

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
func (s VersionSource) String() string {
	switch s {
	case SourceCatalog:
		return "catalog"
	case SourceGame:
		return "game"
	}
	return "git"
}

// VersionSourceOf is where the versions of a package id are listed: the game
// for MinecraftID and BDSID; the catalogue for any other id below
// ShortPrefix (an id of github.com/LiteLDev, compared ASCII
// case-insensitively); the git version tags of its repository for any other
// id. A short id is expanded first.
func VersionSourceOf(id string) VersionSource {
	id = strings.TrimSpace(id)
	if i := strings.IndexAny(id, "#@"); i >= 0 {
		id = id[:i]
	}
	id = ExpandShort(id)
	switch {
	case equalFold(id, MinecraftID), equalFold(id, BDSID):
		return SourceGame
	case len(id) > len(ShortPrefix) && equalFold(id[:len(ShortPrefix)], ShortPrefix) &&
		!strings.Contains(id[len(ShortPrefix):], "/"):
		return SourceCatalog
	}
	return SourceGit
}

func equalFold(a, b string) bool {
	if len(a) != len(b) {
		return false
	}
	for i := 0; i < len(a); i++ {
		x, y := a[i], b[i]
		if 'A' <= x && x <= 'Z' {
			x += 'a' - 'A'
		}
		if 'A' <= y && y <= 'Z' {
			y += 'a' - 'A'
		}
		if x != y {
			return false
		}
	}
	return true
}
